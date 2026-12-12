using System.Xml.Linq;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Every item of every menu in the shell's XAML (the main menu and the folder tree's context menu) has an access key,
/// unique among its siblings, so a menu can be worked with Alt and letters alone (folio-8gx.2, ADR 0815). A duplicate
/// key only moves between the two items and needs Enter; the UIA audit found two in the File menu and one in the tree's
/// context menu. The FlaUI audit checks the running main menu; this also covers the context menu, which the UI tests
/// cannot open without real input.
/// </summary>
public sealed class MenuAccessKeyTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    [Fact]
    public void Every_menu_item_in_the_shell_has_an_access_key_of_its_own()
    {
        string xamlFolder = Path.Combine(RepoRoot(), "src", "Folio.App.Wpf");
        var problems = new List<string>();
        int menus = 0;
        foreach (string file in Directory.EnumerateFiles(xamlFolder, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            XDocument doc = XDocument.Load(file);
            IEnumerable<XElement> parents = doc.Descendants().Where(e => e.Elements(Wpf + "MenuItem").Any());
            foreach (XElement parent in parents)
            {
                menus++;
                string where = $"{Path.GetFileName(file)} '{parent.Attribute("Header")?.Value ?? parent.Name.LocalName}'";
                var seen = new Dictionary<char, string>();
                foreach (XElement item in parent.Elements(Wpf + "MenuItem"))
                {
                    string header = item.Attribute("Header")?.Value ?? string.Empty;
                    if (header.Length == 0)
                    {
                        continue; // built in code (Open Recent's file list): a TextBlock header, reached with the arrow keys
                    }

                    char? key = AccessKey(header);
                    if (key is null)
                    {
                        problems.Add($"{where}: '{header}' has no access key");
                    }
                    else if (!seen.TryAdd(key.Value, header))
                    {
                        problems.Add($"{where}: '{header}' and '{seen[key.Value]}' share the access key {key}");
                    }
                }
            }
        }

        Assert.True(menus >= 5, $"Expected the main menu, its submenus and the tree's context menu; found {menus} menus.");
        Assert.Empty(problems);
    }

    [Fact]
    public void Recent_files_are_numbered_with_the_number_as_access_key_and_their_underscores_are_literal()
    {
        Assert.Equal(@"_1 C:\my__notes\a.md", MainWindow.RecentHeader(0, @"C:\my_notes\a.md"));
        Assert.Equal('1', AccessKey(MainWindow.RecentHeader(0, @"C:\my_notes\a.md")));
        Assert.Equal('9', AccessKey(MainWindow.RecentHeader(8, @"C:\b.md")));
        Assert.Equal(@"C:\x__y.md", MainWindow.RecentHeader(9, @"C:\x_y.md"));
        Assert.Null(AccessKey(MainWindow.RecentHeader(9, @"C:\x_y.md")));
    }

    [Theory]
    [InlineData("_File", 'F')]
    [InlineData("Close Fol_der", 'D')]
    [InlineData("Save __All", null)]
    [InlineData("No key", null)]
    public void The_access_key_is_the_letter_after_the_first_single_underscore(string header, char? expected) =>
        Assert.Equal(expected, AccessKey(header));

    /// <summary>The letter after the first single underscore ("__" is a literal underscore), upper case; null if none.</summary>
    private static char? AccessKey(string header)
    {
        for (int i = 0; i < header.Length - 1; i++)
        {
            if (header[i] != '_')
            {
                continue;
            }

            if (header[i + 1] == '_')
            {
                i++;
                continue;
            }

            return char.ToUpperInvariant(header[i + 1]);
        }

        return null;
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? d = new(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (File.Exists(Path.Combine(d.FullName, "Folio.slnx"))) return d.FullName;
        }

        throw new InvalidOperationException("Folio.slnx not found above the test assembly.");
    }
}
