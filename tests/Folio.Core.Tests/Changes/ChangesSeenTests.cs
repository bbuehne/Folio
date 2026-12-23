using Folio.Core.Changes;
using Xunit;

namespace Folio.Core.Tests.Changes;

/// <summary>
/// The number of newer versions seen on disk (ADR 0872), which the bar of a tab on hold shows as "at least N": it never counts more
/// than the machine saw, and it starts again when the buffer matches the file or the user answered. A hold runs the machine in
/// Monitored and ends by going to Live.
/// </summary>
public sealed class ChangesSeenTests
{
    [Fact]
    public void Each_new_content_counts_once_and_the_same_content_again_does_not()
    {
        var h = new MachineHarness("v0\n", WatchMode.Monitored);
        Assert.Equal(0, h.Machine.ChangesSeen);
        h.Changed("v1\n");
        h.Changed("v1\n"); // reported twice
        Assert.Equal(1, h.Machine.ChangesSeen);
        h.Changed("v2\n");
        h.Changed("v3\n");
        Assert.Equal(3, h.Machine.ChangesSeen);
        Assert.Empty(h.Reloaded);
    }

    [Fact]
    public void A_file_that_returns_to_the_shown_text_leaves_nothing_waiting()
    {
        var h = new MachineHarness("v0\n", WatchMode.Monitored);
        h.Changed("v1\n");
        h.Changed("v0\n");
        Assert.Equal(0, h.Machine.ChangesSeen);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void Going_to_Live_loads_only_the_newest_version_and_clears_the_count()
    {
        var h = new MachineHarness("v0\n", WatchMode.Monitored);
        h.Changed("v1\n");
        h.Changed("v2\n");
        h.Run(h.Machine.SetWatchMode(WatchMode.Live, h.State));
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Equal(["v2\n"], h.Reloaded);
        Assert.Equal(0, h.Machine.ChangesSeen);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void Going_to_Live_with_unsaved_text_loads_nothing_and_keeps_the_notice()
    {
        var h = new MachineHarness("v0\n", WatchMode.Monitored);
        h.Type("mine\n");
        h.Changed("v1\n");
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
        h.Run(h.Machine.SetWatchMode(WatchMode.Live, h.State));
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Empty(h.Reloaded);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);
        Assert.Equal(1, h.Machine.ChangesSeen);
    }

    [Fact]
    public void A_version_that_arrives_while_a_reload_runs_is_still_counted_after_it()
    {
        var h = new MachineHarness("v0\n", WatchMode.Monitored) { AutoApply = false };
        h.Changed("v1\n");
        h.Changed("v2\n");
        IReadOnlyList<DocumentChangeEffect> asked = h.Machine.Reload();
        ReloadRequested reload = Assert.Single(asked.OfType<ReloadRequested>());
        h.Changed("v3\n");
        Assert.Equal(3, h.Machine.ChangesSeen);
        h.Complete(reload);
        Assert.Equal(1, h.Machine.ChangesSeen);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
    }

    [Fact]
    public void Keep_mine_answers_what_was_seen_and_a_later_write_counts_from_one()
    {
        var h = new MachineHarness("v0\n", WatchMode.Monitored);
        h.Type("mine\n");
        h.Changed("v1\n");
        h.Changed("v2\n");
        h.Run(h.Machine.KeepMine());
        Assert.Equal(0, h.Machine.ChangesSeen);
        Assert.True(h.Machine.RequiresOverwriteConfirmation);
        h.Changed("v3\n");
        Assert.Equal(1, h.Machine.ChangesSeen);
    }

    [Fact]
    public void Live_never_leaves_a_count_after_a_burst()
    {
        var h = new MachineHarness("v0\n");
        for (int i = 1; i <= 50; i++)
        {
            h.Changed($"v{i}\n");
            h.RunMs(10);
        }

        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Equal("v50\n", h.Buffer.Text);
        Assert.Equal(0, h.Machine.ChangesSeen);
    }
}
