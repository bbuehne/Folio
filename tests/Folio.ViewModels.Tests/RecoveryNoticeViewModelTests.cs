using Folio.Core.Diagnostics;
using Folio.ViewModels.Session;
using Xunit;

namespace Folio.ViewModels.Tests;

/// <summary>The notice after a crash or an editor restart (ADR 0800).</summary>
public sealed class RecoveryNoticeViewModelTests
{
    private const string Logs = @"C:\data\local\Logs";

    private readonly List<string> _revealed = [];

    private RecoveryNoticeViewModel Create(bool revealWorks = true) => new(path =>
    {
        _revealed.Add(path);
        return revealWorks;
    }, Logs);

    [Fact]
    public void Starts_hidden()
    {
        RecoveryNoticeViewModel model = Create();
        Assert.False(model.IsNoticeVisible);
        Assert.Equal(RecoveryNoticeKind.Hidden, model.Kind);
        Assert.False(model.ShowDetailsCommand.CanExecute(null));
    }

    [Fact]
    public void After_an_unclean_exit_with_unsaved_changes_it_says_they_were_restored_and_offers_the_crash_report()
    {
        RecoveryNoticeViewModel model = Create();
        var changed = new List<string?>();
        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.ShowUncleanExit(new UncleanExit(DateTimeOffset.Now, 12, "1.0.0", @"C:\data\local\Crash\crash-1.txt", @"C:\data\local\Logs\folio-p12-0.log"), 2);

        Assert.True(model.IsNoticeVisible);
        Assert.Equal("Folio closed unexpectedly. Your unsaved changes were restored.", model.Message);
        Assert.Contains("2 tabs have their unsaved changes back", model.Detail, StringComparison.Ordinal);
        Assert.Contains("not saved to the files until you save", model.Detail, StringComparison.Ordinal);
        Assert.Equal("Show _crash report", model.DetailsLabel);
        Assert.Contains(nameof(RecoveryNoticeViewModel.IsNoticeVisible), changed);

        model.ShowDetailsCommand.Execute(null);
        Assert.Equal([@"C:\data\local\Crash\crash-1.txt"], _revealed);
        Assert.Null(model.RevealError);
    }

    [Fact]
    public void After_a_hard_kill_without_a_report_it_offers_that_run_s_log_or_else_the_log_folder()
    {
        RecoveryNoticeViewModel model = Create();
        model.ShowUncleanExit(new UncleanExit(null, 12, null, null, @"C:\data\local\Logs\folio-p12-0.log"), 1);
        Assert.Equal("Show _log", model.DetailsLabel);
        Assert.Equal(@"C:\data\local\Logs\folio-p12-0.log", model.DetailsPath);
        Assert.Contains("1 tab has its unsaved changes back", model.Detail, StringComparison.Ordinal);

        model.ShowUncleanExit(new UncleanExit(null, null, null, null, null), 0);
        Assert.Equal(Logs, model.DetailsPath);
        Assert.Equal("Folio closed unexpectedly last time.", model.Message);
        Assert.Contains("no unsaved changes", model.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void An_editor_restart_is_shown_but_never_replaces_an_undismissed_crash_notice()
    {
        RecoveryNoticeViewModel model = Create();
        model.ShowEditorRestarted(null);
        Assert.Equal(RecoveryNoticeKind.EditorRestarted, model.Kind);
        Assert.Contains("restarted", model.Message, StringComparison.Ordinal);
        Assert.Contains("Your text was not affected", model.Detail, StringComparison.Ordinal);
        Assert.Equal(Logs, model.DetailsPath);

        model.ShowUncleanExit(new UncleanExit(null, null, null, null, null), 3);
        model.ShowEditorRestarted(@"C:\data\local\Logs\now.log");
        Assert.Equal(RecoveryNoticeKind.UncleanExit, model.Kind);

        model.DismissCommand.Execute(null);
        Assert.False(model.IsNoticeVisible);
        model.ShowEditorRestarted(@"C:\data\local\Logs\now.log");
        Assert.Equal(RecoveryNoticeKind.EditorRestarted, model.Kind);
        Assert.Equal(@"C:\data\local\Logs\now.log", model.DetailsPath);
    }

    [Fact]
    public void A_failed_reveal_says_where_the_file_is()
    {
        RecoveryNoticeViewModel model = Create(revealWorks: false);
        model.ShowUncleanExit(new UncleanExit(null, null, null, @"C:\c\crash.txt", null), 1);
        model.ShowDetailsCommand.Execute(null);
        Assert.Contains(@"C:\c\crash.txt", model.RevealError, StringComparison.Ordinal);
    }
}
