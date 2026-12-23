using System.Text.RegularExpressions;

namespace Folio.Core.Tests;

/// <summary>
/// Sample paths for tests that are about lists, rules and text, not about how Windows writes a path (folio-kgc.11). They are written as
/// Windows paths; elsewhere the same place in the form of that system stands for them. Tests about drive letters, shares, streams and
/// device names stay Windows tests and say so when they are skipped.
/// </summary>
internal static partial class TestPath
{
    public const string WindowsForms = "Drive letters, shares and device paths are Windows path forms.";

    /// <summary>
    /// <paramref name="path"/> itself on Windows. Elsewhere <c>C:\docs\a.md</c> is <c>/docs/a.md</c>, another drive <c>E:\a.md</c> is
    /// <c>/Volumes/E/a.md</c>, a share <c>\\srv\share\a.md</c> is <c>/Volumes/srv/share/a.md</c>, and <c>docs\a.md</c> is <c>docs/a.md</c>. The path may follow an option (<c>--data-dir=E:\a</c>).
    /// </summary>
    public static string Here(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return path;
        }

        string text = path.Replace('\\', '/');
        return text.StartsWith("//", StringComparison.Ordinal)
            ? "/Volumes/" + text[2..]
            : Drive().Replace(text, m => char.ToUpperInvariant(m.ValueSpan[0]) == 'C' ? "/" : $"/Volumes/{m.Value[0]}/", 1);
    }

    /// <summary><see cref="Here"/> for every string in <paramref name="json"/> that is a whole path on a drive (<c>"C:\\docs\\a.md"</c>).</summary>
    public static string HereInJson(string json) => OperatingSystem.IsWindows()
        ? json
        : DriveInJson().Replace(json, m => Here(m.Value.Replace(@"\\", @"\", StringComparison.Ordinal)));

    [GeneratedRegex("(?<![A-Za-z/])[A-Za-z]:/", RegexOptions.CultureInvariant)]
    private static partial Regex Drive();

    // Escapes other than the separator stay as they are.
    [GeneratedRegex("""(?<=")[A-Za-z]:(?:\\\\|\\u[0-9A-Fa-f]{4}|[^"\\])*(?=")""", RegexOptions.CultureInvariant)]
    private static partial Regex DriveInJson();
}
