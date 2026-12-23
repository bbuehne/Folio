using System.Security;

namespace Folio.Core.Git;

/// <summary>The one user setting of Git that changes what Folio shows: the file of names ignored in every repository.</summary>
public static class GitUserSettings
{
    /// <summary>
    /// That file by the rules of https://git-scm.com/docs/gitignore: <c>core.excludesFile</c> of the user's configuration, else
    /// <c>git/ignore</c> in the configuration folder. Null when it does not exist or is not on this computer. The system-wide configuration
    /// and included files are not read.
    /// </summary>
    public static string? FindExcludesFile() => FindExcludesFile(
        Environment.GetEnvironmentVariable, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    internal static string? FindExcludesFile(Func<string, string?> environment, string profile)
    {
        try
        {
            string home = environment("HOME") is { Length: > 0 } given && Path.IsPathFullyQualified(given) ? given : profile;
            string folder = Path.Join(environment("XDG_CONFIG_HOME") is { Length: > 0 } configured ? configured : Path.Join(home, ".config"), "git");
            string[] files = environment("GIT_CONFIG_GLOBAL") is { Length: > 0 } only ? [only] : [Path.Join(home, ".gitconfig"), Path.Join(folder, "config")];
            string? excludes = files
                .Where(GitRepository.IsOnThisComputer)
                .Select(f => GitConfigFile.Parse(GitRepository.ReadText(f, 1024 * 1024) ?? string.Empty)["core.excludesFile"])
                .FirstOrDefault(v => v is not null);
            string path = excludes switch
            {
                null => Path.Join(folder, "ignore"),
                _ when excludes.StartsWith("~/", StringComparison.Ordinal) => Path.Join(home, excludes[2..]),
                _ => excludes,
            };
            return GitRepository.IsOnThisComputer(path) && File.Exists(path) ? Path.GetFullPath(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException or GitFormatException)
        {
            return null;
        }
    }
}
