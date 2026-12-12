namespace Folio.Snap;

/// <summary>
/// Fails a Snap run when the Windows user name appears in a path Snap handed to Folio (folio-a3w): the data directories, the
/// input files and folders, the seeded work folders. Folio prints such paths in the About page, tab tooltips, notices and the
/// workspace tree, so a path with the name in it means a screenshot would too. Case-insensitive; the check is on the whole path,
/// so a folder that merely contains the name also fails.
/// </summary>
internal sealed class PathGuard(string userName)
{
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A guard for the current Windows user.</summary>
    public static PathGuard ForCurrentUser() => new(Environment.UserName);

    /// <summary>Records a path (or several) that Folio is given.</summary>
    public void Register(params IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            _paths.Add(path);
        }
    }

    /// <summary>The first path that contains the user name; null when there is none (or no user name to look for).</summary>
    public static string? Find(string userName, IEnumerable<string> paths) =>
        string.IsNullOrWhiteSpace(userName)
            ? null
            : paths.FirstOrDefault(p => p.Contains(userName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Throws if any registered path contains the user name.</summary>
    /// <exception cref="SnapException">A path shows the Windows user name.</exception>
    public void Verify(string where)
    {
        if (Find(userName, _paths) is { } offending)
        {
            throw new SnapException($"{where}: the path '{offending}' given to Folio contains the Windows user name, so the screenshot would show it.");
        }
    }
}
