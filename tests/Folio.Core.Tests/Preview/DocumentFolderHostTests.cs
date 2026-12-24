using System.Text.RegularExpressions;
using Folio.Core.Preview;
using Xunit;
using static Folio.Core.Tests.TestPath;

namespace Folio.Core.Tests.Preview;

public sealed class DocumentFolderHostTests
{
    [Fact]
    public void Host_has_the_shape_the_page_accepts()
    {
        string? host = DocumentFolderHost.HostFor(Here(@"C:\notes\project"));
        Assert.NotNull(host);
        Assert.Matches(new Regex("^doc-[0-9a-f]{16}\\.folio\\.invalid$"), host);
        // The page's RESOURCE_BASE (src/render/urlPolicy.ts).
        Assert.Matches(new Regex("^https://doc-[0-9a-f]{16}\\.folio\\.invalid/$"), DocumentFolderHost.ResourceBaseFor(Here(@"C:\notes\project")));
    }

    [Fact]
    public void Same_folder_gives_the_same_host_whatever_the_spelling()
    {
        string a = DocumentFolderHost.HostFor(Here(@"C:\notes\project"))!;
        Assert.Equal(a, DocumentFolderHost.HostFor(Here(@"c:\NOTES\Project\")));
        Assert.Equal(a, DocumentFolderHost.HostFor(Here(@"C:\notes\other\..\project")));
        Assert.Equal(a, DocumentFolderHost.HostFor(Here("C:/notes/project")));
        Assert.NotEqual(a, DocumentFolderHost.HostFor(Here(@"C:\notes\project2")));
        Assert.NotEqual(a, DocumentFolderHost.HostFor(Here(@"C:\notes")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative\\folder")]
    [InlineData("C:relative")]
    [InlineData("\\rooted-without-drive")]
    [InlineData("C:\\a*b")]
    [InlineData("C:\\a?b")]
    [InlineData("C:\\a\0b")]
    [InlineData(@"\\?\C:\notes")]
    [InlineData(@"\\.\PhysicalDrive0")]
    public void Unservable_folders_get_no_host(string? folder)
    {
        Assert.Null(DocumentFolderHost.HostFor(folder));
        Assert.Null(DocumentFolderHost.ResourceBaseFor(folder));
    }

    [Fact]
    public void A_folder_on_a_Mac_may_have_a_question_mark_or_an_asterisk_in_its_name()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows refuses these characters in a name.");
        Assert.Equal("/Users/ada/What? *", DocumentFolderHost.Normalize("/Users/ada/What? */"));
        Assert.NotNull(DocumentFolderHost.HostFor("/Users/ada/What? *"));
    }

    [Fact]
    public void A_folder_longer_than_max_path_gets_no_host()
    {
        Assert.Null(DocumentFolderHost.HostFor(Here(@"C:\") + new string('a', 300)));
    }

    [Fact]
    public void Normalize_keeps_a_drive_root_and_unc_shares()
    {
        Assert.Equal(Here(@"C:\"), DocumentFolderHost.Normalize(Here(@"C:\")));
        Assert.Equal(Here(@"\\server\share\docs"), DocumentFolderHost.Normalize(Here(@"\\server\share\docs\")));
        Assert.NotNull(DocumentFolderHost.HostFor(Here(@"\\server\share\docs")));
    }
}
