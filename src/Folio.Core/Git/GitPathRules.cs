using Folio.Core.Workspace;

namespace Folio.Core.Git;

/// <summary>What the attributes of a file say about how Git stores it: other bytes than the file has, for these three.</summary>
/// <param name="Filter">The name of a filter program. Folio only reads the name; it never runs the program.</param>
/// <param name="IsConverted">The file is stored in another encoding, or with a keyword filled in.</param>
internal readonly record struct GitStorageRules(string? Filter, bool IsConverted);

/// <summary>
/// Reads which files Git ignores and how it stores them, from <c>.gitignore</c> and <c>.gitattributes</c> files, for one pass over a
/// repository (nothing is kept longer, so a changed file counts at once).
/// </summary>
internal sealed class GitPathRules
{
    private static readonly WorkspaceFileEnumerator Files = new(PhysicalWorkspaceFileSystem.Instance);

    private readonly GitRepository _repository;
    private readonly IgnoreRules _base;
    private readonly Dictionary<string, (IgnoreRules Rules, bool IsIgnored)> _ignore = new(Paths.PathIdentity.Comparer);
    private readonly Dictionary<string, List<AttributeLine>> _attributes = new(Paths.PathIdentity.Comparer);

    /// <param name="repository">The repository.</param>
    /// <param name="userExcludes">The user's own file of ignored names, for all repositories; null for none.</param>
    public GitPathRules(GitRepository repository, string? userExcludes)
    {
        _repository = repository;
        IgnoreRules rules = userExcludes is null ? IgnoreRules.Empty : Files.PushIfPresent(IgnoreRules.Empty, userExcludes, string.Empty);
        _base = PushPlain(rules, Path.Join(repository.CommonDirectory, "info", "exclude"), string.Empty);
    }

    public string FullPath(string relative) => relative.Length == 0 ? _repository.WorkTree : Path.Join(_repository.WorkTree, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The rules for what is in a folder, and whether the folder itself is ignored (then everything in it is).</summary>
    public (IgnoreRules Rules, bool IsIgnored) In(string folder)
    {
        if (_ignore.TryGetValue(folder, out (IgnoreRules Rules, bool IsIgnored) known))
        {
            return known;
        }

        (IgnoreRules Rules, bool IsIgnored) parent = folder.Length == 0 ? (_base, false) : In(GitIndex.FolderOf(folder));
        bool ignored = parent.IsIgnored || (folder.Length > 0 && parent.Rules.IsIgnored(folder, isDirectory: true));
        known = ignored ? (parent.Rules, true) : (PushPlain(parent.Rules, Path.Join(FullPath(folder), ".gitignore"), folder), false);
        _ignore[folder] = known;
        return known;
    }

    public bool IsIgnored(string file)
    {
        (IgnoreRules rules, bool ignored) = In(GitIndex.FolderOf(file));
        return ignored || rules.IsIgnored(file, isDirectory: false);
    }

    /// <summary>https://git-scm.com/docs/gitattributes: info/attributes, then the file's folder and those above it; the last match per attribute.</summary>
    public GitStorageRules StorageOf(string file)
    {
        file = Paths.PathIdentity.Composed(file);
        List<AttributeLine> info = Attributes("\0info", Path.Join(_repository.CommonDirectory, "info", "attributes"));
        var levels = new List<(string Folder, List<AttributeLine> Lines)>();
        for (string folder = GitIndex.FolderOf(file); ; folder = GitIndex.FolderOf(folder))
        {
            levels.Insert(0, (folder, Attributes(folder, Path.Join(FullPath(folder), ".gitattributes"))));
            if (folder.Length == 0)
            {
                break;
            }
        }

        levels.Add((string.Empty, info));
        var macros = levels[0].Lines.Concat(info).Where(l => l.Macro is not null).ToLookup(l => l.Macro!, l => l.Values, StringComparer.Ordinal);
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        string name = file[(file.LastIndexOf('/') + 1)..];
        foreach ((string folder, List<AttributeLine> lines) in levels)
        {
            string fromFolder = folder.Length == 0 ? file : file[(folder.Length + 1)..];
            foreach (AttributeLine line in lines.Where(l => l.Pattern?.IsMatch(l.IsAnchored ? fromFolder : name) == true))
            {
                Apply(line.Values, macros, values, depth: 0);
            }
        }

        return new GitStorageRules(
            values.GetValueOrDefault("filter"),
            values.GetValueOrDefault("working-tree-encoding") is not null || values.GetValueOrDefault("ident") is not null);
    }

    // A value of null stands for "not set", "" for set without a value.
    private static void Apply(IEnumerable<string> settings, ILookup<string, string[]> macros, Dictionary<string, string?> values, int depth)
    {
        foreach (string setting in settings)
        {
            if (setting[0] is '-' or '!')
            {
                values[setting[1..]] = null;
                continue;
            }

            int equals = setting.IndexOf('=', StringComparison.Ordinal);
            string key = equals < 0 ? setting : setting[..equals];
            values[key] = equals < 0 ? string.Empty : setting[(equals + 1)..];
            if (equals < 0 && depth < 5 && macros.Contains(key))
            {
                Apply(macros[key].Last(), macros, values, depth + 1);
            }
        }
    }

    private List<AttributeLine> Attributes(string key, string path)
    {
        if (_attributes.TryGetValue(key, out List<AttributeLine>? known))
        {
            return known;
        }

        var lines = new List<AttributeLine>();
        foreach (string raw in (ReadPlain(path) ?? string.Empty).Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string pattern;
            string rest;
            int quote = line[0] == '"' ? line.IndexOf('"', 1) : -1;
            if (quote > 0)
            {
                pattern = line[1..quote].Replace("\\\\", "\\", StringComparison.Ordinal);
                rest = line[(quote + 1)..];
            }
            else
            {
                int space = line.AsSpan().IndexOfAny(' ', '\t');
                pattern = space < 0 ? line : line[..space];
                rest = space < 0 ? string.Empty : line[space..];
            }

            string[] values = [.. rest.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Where(v => v is not ("-" or "!"))];
            const string Macro = "[attr]";
            if (pattern.StartsWith(Macro, StringComparison.Ordinal))
            {
                lines.Add(new AttributeLine(pattern[Macro.Length..], null, false, values));
            }
            else if (pattern.Length > 0 && pattern[0] != '!' && !pattern.EndsWith('/'))
            {
                bool anchored = pattern.Contains('/', StringComparison.Ordinal);
                lines.Add(new AttributeLine(null, GlobPattern.Compile(pattern.TrimStart('/')), anchored, values));
            }
        }

        _attributes[key] = lines;
        return lines;
    }

    // Git does not follow a link for these files either; one could lead to a server.
    private static IgnoreRules PushPlain(IgnoreRules rules, string path, string folder) =>
        IsPlainFile(path) ? Files.PushIfPresent(rules, path, folder) : rules;

    private static string? ReadPlain(string path) => IsPlainFile(path) ? GitRepository.ReadText(path, 1024 * 1024) : null;

    private static bool IsPlainFile(string path)
    {
        var info = new FileInfo(path);
        return info.Exists && !GitRepository.IsLink(info) && !GitReader.IsElsewhere(info.Attributes);
    }

    private sealed record AttributeLine(string? Macro, GlobPattern? Pattern, bool IsAnchored, string[] Values);
}
