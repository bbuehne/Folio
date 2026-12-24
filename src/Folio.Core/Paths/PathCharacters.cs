namespace Folio.Core.Paths;

/// <summary>Which characters a path from outside (the command line, a link, a document's folder) must not have.</summary>
internal static class PathCharacters
{
    /// <summary>Wildcards, quotes, angle brackets and pipes. Windows allows them in no name; on a Mac they are ordinary characters of a name
    /// ("Why?.md").</summary>
    private static readonly char[] RefusedByWindows = ['"', '<', '>', '|', '*', '?'];

    /// <summary>True when <paramref name="path"/> has a control character, or on Windows a character that no file name can have there. A colon
    /// is left to the caller, because a Windows path has one after its drive letter.</summary>
    public static bool HasRefused(string path) => HasRefused(path, OperatingSystem.IsWindows());

    /// <summary>The same with the rule given.</summary>
    internal static bool HasRefused(string path, bool windows) =>
        path.Any(char.IsControl) || (windows && path.IndexOfAny(RefusedByWindows) >= 0);
}
