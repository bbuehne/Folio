using System.Text.RegularExpressions;
using Xunit;

namespace Folio.UiTests;

/// <summary>
/// Verifies the build contract from ARCHITECTURE 1.1: the web build output ends up in a <c>web/</c>
/// folder beside Folio.exe. This lives in the UI test project because it already has a build-order
/// reference to the WPF app (so the app, and therefore web/, is built first) and knows how to find
/// the app output; it does not launch the app.
/// </summary>
public partial class WebOutputTests
{
    [GeneratedRegex("""<script[^>]+src="(?<src>[^"]+\.js)"[^>]*>""")]
    private static partial Regex ScriptSrc();

    [Fact]
    public void App_output_contains_web_editor_html_and_the_scripts_it_references()
    {
        string appDir = Path.GetDirectoryName(FolioApp.LocateExe())!;
        string webDir = Path.Combine(appDir, "web");
        string editorHtml = Path.Combine(webDir, "editor.html");

        Assert.True(File.Exists(editorHtml), $"Expected '{editorHtml}' beside Folio.exe.");

        string[] scripts = ScriptSrc().Matches(File.ReadAllText(editorHtml))
            .Select(m => m.Groups["src"].Value)
            .ToArray();

        Assert.NotEmpty(scripts);
        Assert.Contains(scripts, s => s.StartsWith("./assets/", StringComparison.Ordinal));

        foreach (string src in scripts)
        {
            string path = Path.GetFullPath(Path.Combine(webDir, src));
            Assert.True(File.Exists(path), $"editor.html references '{src}' but '{path}' does not exist.");
        }
    }
}
