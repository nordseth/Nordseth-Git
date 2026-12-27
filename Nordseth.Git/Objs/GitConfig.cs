using System.Text;

namespace Nordseth.Git;

public class GitConfig
{
    public required IDictionary<KeyValuePair<string, string?>, IList<(string, string)>> Sections { get; set; }

    public IEnumerable<string>? this[string section, string? subSection, string key]
    {
        get
        {
            if (Sections.TryGetValue(new KeyValuePair<string, string?>(section,subSection), out var values))
            {
                return values.Where(v => v.Item1.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(v => v.Item2);
            }

            return null;
        }
    }

    private static string EscapeQuoted(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

    public override string ToString()
    {
        var writer = new StringBuilder();
        foreach (var s in Sections)
        {
            if (s.Key.Value != null)
            {
                writer.AppendLine($"[{s.Key.Key} \"{EscapeQuoted(s.Key.Value)}\"]");
            }
            else
            {
                writer.AppendLine($"[{s.Key.Key}]");
            }

            foreach (var v in s.Value)
            {
                var value = EscapeQuoted(v.Item2).Replace("\n", "\\n").Replace("\t", "\\t").Replace("\b", "\\b");
                writer.AppendLine($"\t{v.Item1} = \"{value}\"");
            }
        }

        return writer.ToString();
    }
}
