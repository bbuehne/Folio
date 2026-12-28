using Folio.Core.Documents;
using Folio.Core.OpenRequests;
using Folio.Core.Settings;
using Folio.ViewModels.Connections;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Shell;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>
/// A connector asks to open a project file (ADR 0881): the switch, the question once for each folder, No and its quiet time, what is
/// opened and how, and that no window is ever activated.
/// </summary>
public sealed class OpenRequestPromptTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly SettingsHarness _settings = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeAttention _attention = new();
    private readonly FakeDisk _disk = new();
    private readonly OpenRequestPromptViewModel _prompt;
    private bool _isFolioForeground;

    public OpenRequestPromptTests()
    {
        _t.App.AttachSettings(_settings.Store, new FakeSettingsPresenter(), _time);
        _prompt = _t.App.AttachOpenRequests(_disk, _attention, () => _isFolioForeground, _time);
        Window = _t.App.NewWindow();
        _settings.Store.Update(s => s with { Connections = s.Connections with { OpenRequests = true } });
        _t.WindowManager.Activated.Clear();
    }

    private WindowViewModel Window { get; }

    private string Project => _t.Temp.Path;

    private IReadOnlyList<string> AllowedFolders => _settings.Store.Current.Connections.OpenRequestFolders;

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
    }

    [Fact]
    public void OffByDefault_AndRefusedWhileOff()
    {
        Assert.False(new FolioSettings().Connections.OpenRequests);
        _settings.Store.Update(s => s with { Connections = s.Connections with { OpenRequests = false } });
        Assert.Equal(OpenFileRefusal.Off, _prompt.Admit(Request("a.md")));
    }

    [Fact]
    public void WithoutAWindow_TheAnswerIsNotRunning()
    {
        using var t = new TestApp();
        using var settings = new SettingsHarness("""{"connections":{"openRequests":true}}""");
        t.App.AttachSettings(settings.Store, new FakeSettingsPresenter(), _time);
        OpenRequestPromptViewModel prompt = t.App.AttachOpenRequests(_disk, null, () => false, _time);
        Assert.Equal(OpenFileRefusal.NotRunning, prompt.Admit(Request("a.md")));
        t.App.NewWindow();
        Assert.Null(prompt.Admit(Request("a.md")));
    }

    [Fact]
    public async Task TheQuestion_NamesProgramFolderAndFile_AndItsOpeningButtonsWaitAMoment()
    {
        Directory.CreateDirectory(_t.Temp.File("docs"));
        _t.Temp.Write("docs/a.md", "a\n");
        await AskAsync("docs/a.md");

        Assert.Equal("A program asks to open a file", _prompt.Heading);
        Assert.Equal("It calls itself \"Minuit\".", _prompt.ClientText);
        Assert.Equal(Project, _prompt.Folder);
        Assert.Equal("docs/a.md", _prompt.File);
        Assert.Contains("docs/a.md", _prompt.AnnouncementText, StringComparison.Ordinal);
        Assert.Equal(1, _attention.Flashes);
        Assert.True(_prompt.NoCommand.CanExecute(null));
        Assert.False(_prompt.OpenFileCommand.CanExecute(null));
        Assert.False(_prompt.AllowFolderCommand.CanExecute(null));

        _time.Advance(OpenRequestPromptViewModel.ButtonDelay);
        Assert.True(_prompt.OpenFileCommand.CanExecute(null));
        Assert.True(_prompt.AllowFolderCommand.CanExecute(null));
        Assert.Empty(Window.Tabs);
        Assert.Equal(OpenFileRefusal.Busy, _prompt.Admit(Request("b.md"))); // one question at a time
        _prompt.NoCommand.Execute(null);
        await _prompt.Handling;
    }

    [Fact]
    public async Task OpenOnlyThisFile_OpensIt_AndAsksAgainNextTime()
    {
        string path = _t.Temp.Write("a.md", "one\ntwo\nthree\n");
        await AskAsync("a.md", line: 3);
        await AnswerAsync(_prompt.OpenFileCommand);

        DocumentTabViewModel tab = Assert.Single(Window.Tabs);
        Assert.Equal(path, tab.FilePath, ignoreCase: true);
        Assert.Same(tab, Window.ActiveTab);
        Assert.Equal(3, tab.PendingRevealLine);
        Assert.False(_prompt.IsShown);
        Assert.Empty(AllowedFolders);
        Assert.Empty(_t.WindowManager.Activated);

        _time.Advance(TimeSpan.FromSeconds(1));
        await AskAsync("a.md");
        _prompt.NoCommand.Execute(null);
        await _prompt.Handling;
    }

    [Fact]
    public async Task AllowForThisFolder_IsRemembered_AndLaterFilesOpenWithoutAQuestion()
    {
        _t.Temp.Write("a.md", "a\n");
        string second = _t.Temp.Write("b.md", "b\n");
        await AskAsync("a.md");
        await AnswerAsync(_prompt.AllowFolderCommand);
        Assert.Equal([Project], AllowedFolders);

        _time.Advance(TimeSpan.FromSeconds(1));
        await RunAsync("b.md");
        Assert.False(_prompt.IsShown);
        Assert.Equal(second, Window.ActiveTab?.FilePath, ignoreCase: true);
        Assert.Empty(_t.WindowManager.Activated);
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task No_OpensNothing_AndIsFollowedByAQuietTime()
    {
        _t.Temp.Write("a.md", "a\n");
        await AskAsync("a.md");
        _prompt.NoCommand.Execute(null);
        await _prompt.Handling;

        Assert.Empty(Window.Tabs);
        Assert.Empty(AllowedFolders);
        Assert.False(_prompt.IsShown);
        _time.Advance(TimeSpan.FromSeconds(29));
        Assert.Equal(OpenFileRefusal.Busy, _prompt.Admit(Request("a.md")));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(_prompt.Admit(Request("a.md")));
    }

    [Fact]
    public async Task NoAnswer_CountsAsNo()
    {
        _t.Temp.Write("a.md", "a\n");
        await AskAsync("a.md");
        _time.Advance(OpenRequestPromptViewModel.AnswerTimeout);
        await _prompt.Handling;
        Assert.False(_prompt.IsShown);
        Assert.Empty(Window.Tabs);
        Assert.Equal(OpenFileRefusal.Busy, _prompt.Admit(Request("a.md")));
    }

    [Fact]
    public async Task SwitchingTheFeatureOff_TakesTheQuestionBack()
    {
        _t.Temp.Write("a.md", "a\n");
        await AskAsync("a.md");
        _settings.Store.Update(s => s with { Connections = s.Connections with { OpenRequests = false } });
        await _prompt.Handling;
        Assert.False(_prompt.IsShown);
        Assert.Empty(Window.Tabs);
    }

    [Theory]
    [InlineData("missing.md")]
    [InlineData(".env")]
    public async Task AFileThatDoesNotOpenThisWay_GivesANotice_AndNoQuestion(string name)
    {
        if (name == ".env")
        {
            _t.Temp.Write(name, "KEY=1\n");
        }

        await RunAsync(name);
        Assert.False(_prompt.HasQuestion);
        Assert.Equal("\"Minuit\" asked for a file that Folio does not open this way.", _prompt.Notice);
        Assert.Empty(Window.Tabs);
        Assert.Empty(_t.Dialogs.Errors);

        _prompt.CloseNoticeCommand.Execute(null);
        Assert.False(_prompt.IsShown);
    }

    [Fact]
    public async Task ABinaryFile_GivesANotice_AndNoDialog()
    {
        Allow();
        File.WriteAllBytes(_t.Temp.File("tool.exe"), [0x4D, 0x5A, 0, 0, 0, 0, 1, 0, 0, 0]);
        await RunAsync("tool.exe");
        Assert.True(_prompt.HasNotice);
        Assert.Empty(Window.Tabs);
        Assert.Empty(_t.Dialogs.Errors);
    }

    [Fact]
    public async Task AFileThatChangedPlacesWhileTheQuestionWasOpen_IsNotOpened()
    {
        _t.Temp.Write("a.md", "a\n");
        await AskAsync("a.md");
        _disk.IsGone = true;
        await AnswerAsync(_prompt.AllowFolderCommand);
        Assert.Empty(Window.Tabs);
        Assert.Empty(AllowedFolders);
        Assert.True(_prompt.HasNotice);
    }

    [Fact]
    public async Task AnHtmlDocument_OpensWithItsScriptsOff_ButAnOpenOneKeepsItsState()
    {
        Allow();
        _t.Temp.Write("new.html", "<p>new</p>");
        string open = _t.Temp.Write("open.html", "<p>open</p>");
        DocumentTabViewModel already = (await Window.OpenDocumentAsync(open, TestToken.Ct)).Tab!;

        await RunAsync("new.html");
        Assert.False(Window.ActiveTab!.HtmlScriptsOverride);

        _time.Advance(TimeSpan.FromSeconds(1));
        await RunAsync("open.html");
        Assert.Same(already, Window.ActiveTab);
        Assert.Null(already.HtmlScriptsOverride);
    }

    [Fact]
    public async Task ALatexDocument_OpensAsSource_SoThatItIsNotCompiled()
    {
        Allow();
        _settings.Store.Update(s => s with { View = s.View with { DefaultMode = DefaultViewMode.Split } });
        _t.Temp.Write("asked.tex", "\\documentclass{article}\n");
        string mine = _t.Temp.Write("mine.tex", "\\documentclass{article}\n");

        await RunAsync("asked.tex", line: 1);
        Assert.Equal(ViewMode.Raw, Window.ActiveTab!.ViewMode);

        // The person's own opening follows the setting.
        Assert.Equal(ViewMode.Split, (await Window.OpenDocumentAsync(mine, TestToken.Ct)).Tab!.ViewMode);
    }

    [Fact]
    public async Task WhileThePersonWorksInFolio_TheirTabStaysInFront()
    {
        Allow();
        _t.Temp.Write("a.md", "a\n");
        DocumentTabViewModel mine = Window.NewDocument();
        _isFolioForeground = true;

        await RunAsync("a.md");
        Assert.Equal(2, Window.Tabs.Count);
        Assert.Same(mine, Window.ActiveTab);
        Assert.Equal("\"Minuit\" opened a.md in a tab.", _prompt.Notice);
    }

    [Fact]
    public async Task AFileWithUnsavedChanges_IsShown_ButItsCaretIsNotMoved()
    {
        Allow();
        string path = _t.Temp.Write("a.md", "one\ntwo\n");
        DocumentTabViewModel tab = (await Window.OpenDocumentAsync(path, TestToken.Ct)).Tab!;
        tab.ApplyEdits([new TextEdit(1, 1, 1, 1, "changed ")]);
        Assert.True(tab.IsDirty);
        Window.NewDocument();

        await RunAsync("a.md", line: 2);
        Assert.Same(tab, Window.ActiveTab);
        Assert.Null(tab.PendingRevealLine);
        Assert.Equal("changed one\ntwo\n", tab.Document.Text);
    }

    [Fact]
    public async Task TheDelayOfTheButtons_Runs_AsSoonAsTheQuestionIsReported()
    {
        _t.Temp.Write("a.md", "a\n");
        bool canOpen = false;
        _prompt.PropertyChanged += (_, _) =>
        {
            if (_prompt.HasQuestion && !canOpen)
            {
                _time.Advance(OpenRequestPromptViewModel.ButtonDelay);
                canOpen = _prompt.OpenFileCommand.CanExecute(null);
            }
        };

        await AskAsync("a.md");
        Assert.True(canOpen);
        await AnswerAsync(_prompt.NoCommand);
    }

    private ProjectFileRequest Request(string path, int? line = null) => OpenFileRequestFormat.TryCreate("Minuit", Project, path, line)!;

    private void Allow() =>
        _settings.Store.Update(s => s with { Connections = s.Connections with { OpenRequestFolders = StringListSetting.From([Project]) } });

    private async Task RunAsync(string path, int? line = null)
    {
        ProjectFileRequest request = Request(path, line);
        Assert.Null(_prompt.Admit(request));
        _prompt.Handle(request);
        await _prompt.Handling.WaitAsync(TimeSpan.FromSeconds(10), TestToken.Ct);
    }

    private async Task AskAsync(string path, int? line = null)
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _prompt.PropertyChanged += (_, _) =>
        {
            if (_prompt.HasQuestion)
            {
                asked.TrySetResult();
            }
        };
        ProjectFileRequest request = Request(path, line);
        Assert.Null(_prompt.Admit(request));
        _prompt.Handle(request);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestToken.Ct);
    }

    private async Task AnswerAsync(System.Windows.Input.ICommand answer)
    {
        _time.Advance(OpenRequestPromptViewModel.ButtonDelay);
        Assert.True(answer.CanExecute(null));
        answer.Execute(null);
        await _prompt.Handling.WaitAsync(TimeSpan.FromSeconds(10), TestToken.Ct);
    }

    // The test's folder as a project, wherever the temp folder lies (its path may hold a short name, which the real disk class refuses).
    private sealed class FakeDisk : IProjectDisk
    {
        public bool IsGone { get; set; }

        public string? UserProfile => null;

        public bool IsLocalDrive(string root) => true;

        public FolderEntry? Find(string folder, string name)
        {
            string path = Path.Join(folder, name);
            return name == ".git" ? new FolderEntry(name, true, null)
                : IsGone ? null
                : Directory.Exists(path) ? new FolderEntry(name, true, null)
                : File.Exists(path) ? new FolderEntry(name, false, null)
                : null;
        }
    }

    private sealed class FakeAttention : ITaskbarAttention
    {
        public int Flashes { get; private set; }

        public void Flash() => Flashes++;

        public void Stop()
        {
        }
    }
}
