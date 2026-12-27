using System.Text;

namespace Nordseth.Git;

public class GitConfigReader
{
    // https://git-scm.com/docs/git-config#_syntax
    public IDictionary<KeyValuePair<string, string?>, IList<(string, string)>> Read(Stream stream)
    {
        var data = new Dictionary<KeyValuePair<string, string?>, IList<(string, string)>>(new SectionComparer());
        var section = new KeyValuePair<string, string?>(string.Empty, null);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } rawLine)
        {
            var line = rawLine.TrimStart();
            if (line.StartsWith('['))
            {
                section = ReadSection(line, out int consumed);
                line = line[consumed..].TrimStart();
            }

            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            if (!data.TryGetValue(section, out var values))
            {
                values = new List<(string, string)>();
                data.Add(section, values);
            }

            // A key without an equals sign is an implicit true.
            int separator = line.IndexOfAny(['=', '#', ';']);
            var key = (separator < 0 ? line : line[..separator]).TrimEnd();
            var value = separator >= 0 && line[separator] == '='
                ? ReadValue(line, separator + 1, reader)
                : "true";
            values.Add((key, value));
        }

        return data;
    }

    private static KeyValuePair<string, string?> ReadSection(string line, out int consumed)
    {
        int end = line.IndexOfAny([' ', '\t', ']'], 1);
        if (end < 0)
        {
            throw new FormatException("Unterminated Git config section.");
        }

        var name = line[1..end];
        if (line[end] == ']')
        {
            consumed = end + 1;
            // Only the deprecated [section.subsection] form folds the subsection to lowercase.
            int dot = name.IndexOf('.');
            return dot < 0 ? new(name, null) : new(name[..dot], name[(dot + 1)..].ToLowerInvariant());
        }

        int start = end;
        while (start < line.Length && char.IsWhiteSpace(line[start]))
        {
            start++;
        }
        if (start == line.Length || line[start] != '"')
        {
            throw new FormatException("Expected a quoted Git config subsection.");
        }

        var subsection = new StringBuilder();
        for (int i = start + 1; i < line.Length; i++)
        {
            if (line[i] == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == ']')
                {
                    consumed = i + 2;
                    return new(name, subsection.ToString());
                }
                break;
            }

            // In subsection names a backslash just quotes the next character.
            if (line[i] == '\\' && ++i == line.Length)
            {
                break;
            }
            subsection.Append(line[i]);
        }

        throw new FormatException("Invalid Git config subsection.");
    }

    private static string ReadValue(string line, int position, TextReader reader)
    {
        var value = new StringBuilder();
        bool quoted = false;
        int contentLength = 0;
        while (position < line.Length)
        {
            char c = line[position++];
            if (!quoted && c is '#' or ';')
            {
                break;
            }

            // Keep internal whitespace, but only commit it when more content follows.
            if (!quoted && c is ' ' or '\t')
            {
                if (value.Length > 0)
                {
                    value.Append(c);
                }
                continue;
            }

            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (c == '\\')
            {
                if (position == line.Length)
                {
                    // A continuation consumes the newline, preserving the quote state.
                    line = reader.ReadLine() ?? string.Empty;
                    position = 0;
                }
                else
                {
                    value.Append(line[position++] switch
                    {
                        'n' => '\n',
                        't' => '\t',
                        'b' => '\b',
                        '"' => '"',
                        '\\' => '\\',
                        _ => throw new FormatException("Invalid escape in Git config value.")
                    });
                }
            }
            else
            {
                value.Append(c);
            }

            contentLength = value.Length;
        }

        if (quoted)
        {
            throw new FormatException("Unterminated quote in Git config value.");
        }
        return value.ToString(0, contentLength);
    }

    private class SectionComparer : IEqualityComparer<KeyValuePair<string, string?>>
    {
        public bool Equals(KeyValuePair<string, string?> x, KeyValuePair<string, string?> y)
        {
            return string.Equals(x.Key, y.Key, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Value, y.Value);
        }

        public int GetHashCode(KeyValuePair<string, string?> obj)
        {
            return HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key),
                obj.Value);
        }
    }
}
