using System.Text;

namespace Nordseth.Git.Test;

[TestClass]
public class GitConfigTests
{
    private static GitConfig Read(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return new GitConfig { Sections = new GitConfigReader().Read(stream) };
    }

    [TestMethod]
    public void KeysAreCaseInsensitiveAndRepeatedValuesKeepTheirOrder()
    {
        var config = Read("""
            [Remote "Origin"]
                URL = first
            [remote "Origin"]
                Url = second
            [remote "origin"]
                url = third
            """);

        Assert.AreSequenceEqual(["first", "second"], config["REMOTE", "Origin", "url"]?.ToList());
        Assert.AreSequenceEqual(["third"], config["remote", "origin", "URL"]?.ToList());
    }

    [TestMethod]
    public void LegacySubsectionIsLowercasedAndCanContainDots()
    {
        var config = Read("""
            [Remote.Origin.Backup]
                url = first
            [remote "origin.backup"]
                url = second
            """);

        Assert.AreSequenceEqual(["first", "second"], config["remote", "origin.backup", "url"]?.ToList());
    }

    [TestMethod]
    public void QuotedSubsectionPreservesCommentMarkersAndEscapedCharacters()
    {
        var config = Read("""
            [branch "a#b;c\"d\\e"] ; comment
                remote = origin
            """);

        Assert.AreEqual("origin", config["branch", "a#b;c\"d\\e", "remote"]?.Single());
    }

    [TestMethod]
    public void SectionAndValueCanShareALine()
    {
        var config = Read("""[branch "a]b"] remote = "origin#1" ; comment""");

        Assert.AreEqual("origin#1", config["branch", "a]b", "remote"]?.Single());
    }

    [TestMethod]
    public void ToStringEscapesDecodedSubsectionsAndValues()
    {
        var config = Read("""
            [test "a\"b\\c"]
                key = "C:\\temp\\\"quoted\"\n\t\b"
            """);

        var roundTrip = Read(config.ToString());
        Assert.AreEqual("C:\\temp\\\"quoted\"\n\t\b", roundTrip["test", "a\"b\\c", "key"]?.Single());
    }

    [TestMethod]
    [DataRow("key = \"unfinished")]
    [DataRow("key = bad\\q")]
    [DataRow("[test \"unfinished]")]
    public void InvalidQuotesAndEscapesAreRejected(string line)
    {
        Assert.Throws<FormatException>(() => Read($"[test]\n{line}\n"));
    }

    [TestMethod]
    [DataRow("\"https://host/repo#frag\" ; comment", "https://host/repo#frag")]
    [DataRow("prefix\"#inside;\"suffix#outside", "prefix#inside;suffix")]
    [DataRow("  \"  spaced  \"   ; ignored", "  spaced  ")]
    [DataRow("a  b\tc  # ignored", "a  b\tc")]
    // Git trims only spaces and horizontal tabs at the edges of unquoted values.
    [DataRow("\t value \t", "value")]
    [DataRow("\fvalue\f", "\fvalue\f")]
    [DataRow("\vvalue\v", "\vvalue\v")]
    [DataRow("\t \fvalue\v \t; comment", "\fvalue\v")]
    [DataRow("\"\fvalue\f\"", "\fvalue\f")]
    [DataRow("\"\vvalue\v\"", "\vvalue\v")]
    [DataRow("\"a\\\"#b;\\\\c\\n\\t\\b\"", "a\"#b;\\c\n\t\b")]
    [DataRow("one \\\n  two", "one   two")]
    [DataRow("\"one\\\r\n#two;three\"", "one#two;three")]
    [DataRow("path\\\\", "path\\")]
    [DataRow("value # ignored\\", "value")]
    [DataRow(" ; empty", "")]
    public void ReadValue(string input, string expected)
    {
        var config = Read($"[test]\nkey = {input}\nflag\n");

        Assert.AreEqual(expected, config["test", null, "key"]?.Single());
        Assert.AreEqual("true", config["test", null, "flag"]?.Single());
    }
}
