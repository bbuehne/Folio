using Folio.Core.Documents;
using Folio.Core.Settings;
using Folio.ViewModels.Autosave;
using Folio.ViewModels.Documents;
using Folio.ViewModels.Settings;
using Xunit;
using static Folio.ViewModels.Tests.SettingsHarness;
using static Folio.ViewModels.Tests.TestToken;

namespace Folio.ViewModels.Tests;

/// <summary>The status bar's autosave reason (folio-72m.30): shown only when autosave is on and the active tab is blocked.</summary>
public sealed class AutosaveStatusTests : IDisposable
{
    private readonly TestApp _t = new();
    private readonly SettingsHarness _settings = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeSettingsPresenter _presenter = new();

    public AutosaveStatusTests()
    {
        _t.App.AttachSettings(_settings.Store, _presenter, _time);
    }

    public void Dispose()
    {
        _t.Dispose();
        _settings.Dispose();
    }

    private void SetAutosave(bool enabled) =>
        _settings.Store.Update(s => s with { Autosave = s.Autosave with { Enabled = enabled } });

    private async Task<(WindowViewModel Window, DocumentTabViewModel Tab, string Path)> OpenAsync(string name = "note.md")
    {
        string path = _t.Temp.Write(name, "start");
        WindowViewModel window = _t.App.MostRecentWindow ?? _t.App.NewWindow();
        OpenDocumentResult result = await window.OpenDocumentAsync(path, Ct);
        return (window, result.Tab!, path);
    }

    [Fact]
    public void Nothing_is_shown_while_autosave_is_off_even_for_an_untitled_tab()
    {
        WindowViewModel window = _t.App.NewWindow();
        window.NewDocument();

        Assert.Null(window.AutosaveStatus.Text);
        Assert.Null(window.AutosaveStatus.Detail);
    }

    [Fact]
    public void An_untitled_tab_says_so_once_autosave_is_turned_on_and_clears_when_it_is_turned_off()
    {
        WindowViewModel window = _t.App.NewWindow();
        window.NewDocument();

        SetAutosave(true);
        Assert.Equal("Autosave off for this tab: untitled", window.AutosaveStatus.Text);
        Assert.Equal(window.AutosaveStatus.Text, window.AutosaveStatus.AccessibleName);
        Assert.False(string.IsNullOrWhiteSpace(window.AutosaveStatus.Detail));

        SetAutosave(false);
        Assert.Null(window.AutosaveStatus.Text);
        Assert.Null(window.AutosaveStatus.AccessibleName);
    }

    [Fact]
    public async Task A_normal_file_tab_shows_nothing()
    {
        SetAutosave(true);
        (WindowViewModel window, _, _) = await OpenAsync();

        Assert.Null(window.AutosaveStatus.Text);
    }

    [Fact]
    public async Task A_file_changed_on_disk_shows_the_reason_and_clears_when_resolved()
    {
        SetAutosave(true);
        (WindowViewModel window, DocumentTabViewModel tab, _) = await OpenAsync();
        var changes = new List<string?>();
        window.AutosaveStatus.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        tab.IsExternallyChanged = true;
        Assert.Equal("Autosave off for this tab: changed on disk", window.AutosaveStatus.Text);
        Assert.Contains(nameof(AutosaveStatusViewModel.Text), changes);

        tab.IsExternallyChanged = false;
        Assert.Null(window.AutosaveStatus.Text);
    }

    [Fact]
    public async Task A_failed_save_shows_the_reason()
    {
        SetAutosave(true);
        (WindowViewModel window, DocumentTabViewModel tab, _) = await OpenAsync();
        tab.SaveWriter = (_, _) => throw new IOException("The disk is full.");

        tab.ApplyEdits([TextEdit.Insert(1, 1, "a")]);
        _time.Advance(TimeSpan.FromMilliseconds(_settings.Store.Current.Autosave.DelayMs));
        await WaitUntilAsync(() => tab.AutosaveBlock == AutosaveBlock.SaveFailed && !tab.IsBusy, "the failed autosave");

        Assert.Equal("Autosave off for this tab: last save failed", window.AutosaveStatus.Text);
    }

    [Fact]
    public async Task A_restored_buffer_without_a_baseline_shows_the_reason()
    {
        SetAutosave(true);
        string path = _t.Temp.Write("restored.md", "on disk");
        DocumentLoadResult load = await DocumentFile.LoadAsync(path, cancellationToken: Ct);
        WindowViewModel window = _t.App.NewWindow();
        var tab = DocumentTabViewModel.CreateRestored(load.Document!, diskBaseline: null, _t.Dialogs, id: null, untitledNumber: null, ViewMode.Raw);
        window.AddTab(tab, 0);
        window.ActiveTab = tab;

        Assert.Equal("Autosave off for this tab: restored text", window.AutosaveStatus.Text);
    }

    [Fact]
    public async Task A_read_only_file_shows_the_reason()
    {
        SetAutosave(true);
        (WindowViewModel window, DocumentTabViewModel tab, string path) = await OpenAsync("locked.md");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            await tab.RefreshFileAttributesAsync();
            Assert.Equal("Autosave off for this tab: read-only", window.AutosaveStatus.Text);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task The_message_follows_the_active_tab()
    {
        SetAutosave(true);
        (WindowViewModel window, DocumentTabViewModel file, _) = await OpenAsync();
        Assert.Null(window.AutosaveStatus.Text);

        DocumentTabViewModel untitled = window.NewDocument();
        Assert.Equal("Autosave off for this tab: untitled", window.AutosaveStatus.Text);

        window.ActiveTab = file;
        Assert.Null(window.AutosaveStatus.Text);

        window.ActiveTab = untitled;
        Assert.True(await window.CloseTabAsync(untitled, Ct));
        Assert.Null(window.AutosaveStatus.Text);
    }
}
