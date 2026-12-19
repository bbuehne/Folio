using Folio.Core.Paths;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// Tab de-duplication's path identity with each case rule (folio-ltg.4): a case-sensitive platform opens two files that differ
/// only in case in two tabs; Windows (the platform rule here) keeps one tab for both spellings.
/// </summary>
public sealed class TabPathIdentityTests
{
    private static string Root => OperatingSystem.IsWindows() ? @"C:\Work" : "/work";

    [Fact]
    public void CaseSensitive_PathsThatDifferOnlyInCase_AreTwoDocuments()
    {
        string a = Path.Combine(Root, "Notes.md");
        string b = Path.Combine(Root, "notes.md");

        Assert.False(WindowViewModel.PathsEqual(a, b, PathCase.Sensitive));
        Assert.True(WindowViewModel.PathsEqual(a, Path.Combine(Root, "sub", "..", "Notes.md"), PathCase.Sensitive));
        Assert.True(WindowViewModel.PathsEqual(a, b, PathCase.Insensitive));
    }

    [Fact]
    public void PlatformRule_OnWindows_IsOneDocumentForBothSpellings()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows folds case.");
        Assert.True(WindowViewModel.PathsEqual(@"C:\Work\Notes.md", @"c:\work\NOTES.MD"));
    }
}
