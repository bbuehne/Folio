using Xunit;

namespace Folio.Setup.Tests;

/// <summary>The confirm screen says everything owner decision q15 lists, in plain words.</summary>
public sealed class ConfirmScreenTests
{
    private static readonly ConfirmScreen Screen = ConfirmScreen.For("1.2.3-beta.1", @"C:\Users\pat\AppData\Local\FolioApp");

    [Fact]
    public void It_names_the_version_in_the_title_and_the_question()
    {
        Assert.Equal("Folio 1.2.3-beta.1 Setup", Screen.WindowTitle);
        Assert.Equal("Install Folio 1.2.3-beta.1?", Screen.MainInstruction);
        Assert.Equal("Install", Screen.InstallButton);
    }

    [Theory]
    [InlineData("for you only")]
    [InlineData("do not need administrator rights")]
    [InlineData(@"C:\Users\pat\AppData\Local\FolioApp")]
    [InlineData("Start menu")]
    [InlineData("Microsoft Edge WebView2 Runtime, if it is missing")]
    [InlineData("Nothing else changes now")]
    [InlineData("When Folio first starts, you choose")]
    [InlineData("folio command to PATH")]
    [InlineData("Markdown and HTML files")]
    [InlineData("GitHub Releases")]
    [InlineData("You can turn this off")]
    [InlineData("Windows Settings > Apps")]
    public void It_says_what_will_happen(string phrase) => Assert.Contains(phrase, Screen.Content, StringComparison.Ordinal);

    [Fact]
    public void Sentences_stay_short()
    {
        // ISO 24495 style: no sentence longer than 25 words.
        string[] sentences = Screen.Content.Split(['.', '\n', ':'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.All(sentences, s => Assert.True(s.Split(' ').Length <= 25, $"Too long: {s}"));
    }

    [Fact]
    public void The_install_folder_is_FolioApp_in_local_app_data_unless_overridden()
    {
        Assert.Equal(@"C:\L\FolioApp", ConfirmScreen.InstallFolder(new SetupOptions(), @"C:\L"));
        Assert.Equal(@"D:\Apps\Folio", ConfirmScreen.InstallFolder(new SetupOptions { InstallTo = @"D:\Apps\Folio" }, @"C:\L"));
    }

    [Fact]
    public void The_text_form_is_ascii_for_consoles()
    {
        string text = Screen.ToText();
        Assert.DoesNotContain('\u2022', text);
        Assert.Contains("[Install] [Cancel]", text, StringComparison.Ordinal);
        Assert.Contains('\u2022', Screen.Content); // the dialog itself uses real bullets
    }
}
