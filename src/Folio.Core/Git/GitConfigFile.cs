using System.Text;

namespace Folio.Core.Git;

/// <summary>
/// The few plain values Folio needs from one Git configuration file (https://git-scm.com/docs/git-config, "Syntax"). It reads that one
/// file: <c>include</c> and <c>includeIf</c> are not followed, and a value is only ever compared or used as a local path, never run.
/// </summary>
internal sealed class GitConfigFile
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    private GitConfigFile()
    {
    }

    /// <summary>The last value of <c>section.key</c> (sections with a subsection are not kept), or null.</summary>
    public string? this[string sectionAndKey] => _values.GetValueOrDefault(sectionAndKey);

    /// <summary>Every key of <paramref name="section"/>, without the section.</summary>
    public IEnumerable<string> Keys(string section) =>
        _values.Keys.Where(k => k.StartsWith(section + ".", StringComparison.OrdinalIgnoreCase)).Select(k => k[(section.Length + 1)..]);

    /// <summary>Git's reading of a boolean: a key without a value is true.</summary>
    public bool IsTrue(string sectionAndKey) =>
        _values.TryGetValue(sectionAndKey, out string? value)
        && (value.ToLowerInvariant() is "true" or "yes" or "on" || (int.TryParse(value, out int number) && number != 0));

    /// <summary>Never throws for any content.</summary>
    public static GitConfigFile Parse(string text)
    {
        var file = new GitConfigFile();
        string? section = null;
        var reader = new StringReader(text.TrimStart('\uFEFF'));
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.StartsWith('['))
            {
                int end = SectionEnd(line);
                string name = end < 0 ? string.Empty : line[1..end].Trim();
                section = name.Length == 0 || name.Contains('"', StringComparison.Ordinal) || name.Contains('.', StringComparison.Ordinal) ? null : name;
                line = end < 0 ? string.Empty : line[(end + 1)..].Trim();
            }

            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }

            int equals = line.IndexOf('=', StringComparison.Ordinal);
            string key = (equals < 0 ? StripComment(line) : line[..equals]).Trim();
            string value = equals < 0 ? "true" : Value(line[(equals + 1)..], reader);
            if (section is not null && key.Length > 0)
            {
                file._values[section + "." + key] = value;
            }
        }

        return file;
    }

    private static int SectionEnd(string line)
    {
        bool quoted = false;
        for (int i = 1; i < line.Length; i++)
        {
            switch (line[i])
            {
                case '\\' when quoted:
                    i++;
                    break;
                case '"':
                    quoted = !quoted;
                    break;
                case ']' when !quoted:
                    return i;
            }
        }

        return -1;
    }

    private static string StripComment(string line)
    {
        int comment = line.AsSpan().IndexOfAny('#', ';');
        return comment < 0 ? line : line[..comment];
    }

    // Quotes, escapes, comments and a backslash at the end of the line, which goes on in the next one.
    private static string Value(string first, StringReader reader)
    {
        var value = new StringBuilder();
        int kept = 0; // spaces at the end that were not quoted are dropped
        bool quoted = false;
        string line = first.TrimStart();
        for (int i = 0; ; i++)
        {
            if (i >= line.Length)
            {
                break;
            }

            char c = line[i];
            if (c == '\\')
            {
                if (i + 1 >= line.Length)
                {
                    if (reader.ReadLine() is not { } next)
                    {
                        break;
                    }

                    line = next;
                    i = -1;
                    continue;
                }

                value.Append(line[++i] switch { 'n' => '\n', 't' => '\t', 'b' => '\b', var other => other });
                kept = value.Length;
            }
            else if (c == '"')
            {
                quoted = !quoted;
                kept = value.Length;
            }
            else if (!quoted && c is '#' or ';')
            {
                break;
            }
            else
            {
                value.Append(c);
                if (quoted || !char.IsWhiteSpace(c))
                {
                    kept = value.Length;
                }
            }
        }

        return value.ToString(0, kept);
    }
}
