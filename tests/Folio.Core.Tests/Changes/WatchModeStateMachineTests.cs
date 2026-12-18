using Folio.Core.Changes;
using Xunit;

namespace Folio.Core.Tests.Changes;

/// <summary>
/// The per-tab watch mode in the change state machine (ADR 0838): Live and Monitored are the two former global behaviours, Static
/// reports nothing, and switching takes effect at once. Uses <see cref="MachineHarness"/> (fake clock, recorded effects).
/// </summary>
public sealed class WatchModeStateMachineTests
{
    [Fact]
    public void The_machine_starts_in_the_mode_it_was_given()
    {
        Assert.Equal(WatchMode.Live, new MachineHarness("a\n").Machine.WatchMode);
        Assert.Equal(WatchMode.Monitored, new MachineHarness("a\n", WatchMode.Monitored).Machine.WatchMode);
        Assert.Equal(WatchMode.Static, new MachineHarness("a\n", WatchMode.Static).Machine.WatchMode);
    }

    [Fact]
    public void An_unknown_mode_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentChangeStateMachine(MachineHarness.Path, null, (WatchMode)7));
        var h = new MachineHarness("a\n");
        Assert.Throws<ArgumentOutOfRangeException>(() => h.Machine.SetWatchMode((WatchMode)7, h.State));
        Assert.Equal(WatchMode.Live, h.Machine.WatchMode);
    }

    [Fact]
    public void Setting_the_same_mode_does_nothing()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        h.Changed("two\n");
        Assert.Empty(h.Machine.SetWatchMode(WatchMode.Monitored, h.State));
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Static_ignores_every_file_event_and_keeps_the_hash_it_was_based_on(bool dirty)
    {
        var h = new MachineHarness("one\n", WatchMode.Static);
        string based = h.Machine.LastSeenSha256!;
        if (dirty)
        {
            h.Type("mine\n");
        }

        h.Changed("two\n");
        h.Reappeared("three\n");
        h.Unreadable("locked");
        h.Deleted();
        h.RunFor(TimeSpan.FromMinutes(1));

        Assert.Empty(h.Effects);
        Assert.Null(h.Machine.Notice);
        Assert.Null(h.Machine.NextDue);
        Assert.Equal(based, h.Machine.LastSeenSha256);
        Assert.False(h.Machine.RequiresOverwriteConfirmation);
        Assert.False(h.Machine.HasNewerVersionOnDisk);
    }

    [Fact]
    public void Live_to_Monitored_stops_a_waiting_automatic_reload_and_shows_the_notice_instead()
    {
        var h = new MachineHarness("v0\n");
        h.Changed("v1\n"); // reloaded at once
        h.Changed("v2\n"); // inside the rate limit: waits
        Assert.Equal(["v1\n"], h.Reloaded);
        Assert.NotNull(h.Machine.NextDue);

        h.Run(h.Machine.SetWatchMode(WatchMode.Monitored, h.State));
        h.RunFor(TimeSpan.FromSeconds(5));

        Assert.Equal(["v1\n"], h.Reloaded); // the waiting reload never ran
        Assert.Equal("v1\n", h.Buffer.Text);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
        Assert.Equal("v2\n", h.Machine.Notice.Disk!.Document!.Text);
        Assert.True(h.Machine.HasNewerVersionOnDisk);

        h.Changed("v3\n"); // a later change shows the notice too
        Assert.Equal(["v1\n"], h.Reloaded);
        Assert.Equal("v3\n", h.Machine.Notice!.Disk!.Document!.Text);
    }

    [Fact]
    public void Live_to_Monitored_while_a_reload_runs_lets_it_finish_and_what_came_meanwhile_becomes_the_notice()
    {
        var h = new MachineHarness("v0\n") { AutoApply = false };
        h.Changed("v1\n");
        ReloadRequested running = Assert.Single(h.Reloads);
        h.Changed("v2\n"); // waits for the running reload

        Assert.Empty(h.Machine.SetWatchMode(WatchMode.Monitored, h.State));
        h.Complete(running);

        Assert.Equal("v1\n", h.Buffer.Text);
        Assert.Single(h.Reloads);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
        Assert.Equal("v2\n", h.Machine.Notice.Disk!.Document!.Text);
    }

    [Fact]
    public void Live_to_Static_turns_a_waiting_change_into_the_notice_and_then_nothing_new_arrives()
    {
        var h = new MachineHarness("v0\n");
        h.Changed("v1\n");
        h.Changed("v2\n"); // waiting under the rate limit

        h.Run(h.Machine.SetWatchMode(WatchMode.Static, h.State));
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
        ExternalChangeNotice notice = h.Machine.Notice;

        h.Changed("v3\n");
        h.RunFor(TimeSpan.FromSeconds(5));
        Assert.Same(notice, h.Machine.Notice); // the open notice stays, nothing replaces it
        Assert.Equal(["v1\n"], h.Reloaded);
        Assert.False(h.Machine.HasNewerVersionOnDisk); // the dot is a Monitored tab's
    }

    [Fact]
    public void Monitored_to_Static_keeps_the_open_notice_until_it_is_answered()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        h.Changed("two\n");
        ExternalChangeNotice notice = h.Machine.Notice!;

        Assert.Empty(h.Machine.SetWatchMode(WatchMode.Static, h.State));
        Assert.Same(notice, h.Machine.Notice);
        Assert.True(h.Machine.RequiresOverwriteConfirmation); // saving still asks

        h.Run(h.Machine.Reload());
        Assert.Equal("two\n", h.Buffer.Text);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void A_deletion_grace_period_running_when_the_tab_becomes_Static_still_ends_in_its_notice()
    {
        var h = new MachineHarness("one\n");
        h.Deleted();
        h.Run(h.Machine.SetWatchMode(WatchMode.Static, h.State));
        h.RunFor(TimeSpan.FromSeconds(5));

        Assert.Equal(ExternalChangeKind.Deleted, h.Machine.Notice!.Kind);
    }

    [Fact]
    public void Static_to_Monitored_then_the_change_made_meanwhile_shows_the_notice()
    {
        var h = new MachineHarness("one\n", WatchMode.Static);
        h.Changed("ignored while static\n");

        Assert.Empty(h.Machine.SetWatchMode(WatchMode.Monitored, h.State));
        h.Changed("two\n"); // what the re-watch reports at once

        Assert.Empty(h.Reloads);
        Assert.Equal(ExternalChangeKind.ChangedOnDisk, h.Machine.Notice!.Kind);
        Assert.True(h.Machine.HasNewerVersionOnDisk);
    }

    [Fact]
    public void Static_to_Live_reloads_a_clean_buffer()
    {
        var h = new MachineHarness("one\n", WatchMode.Static);
        h.Run(h.Machine.SetWatchMode(WatchMode.Live, h.State));
        h.Changed("two\n");

        Assert.Equal(["two\n"], h.Reloaded);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void Static_to_Live_with_unsaved_edits_never_reloads_and_shows_Diverged()
    {
        var h = new MachineHarness("one\n", WatchMode.Static);
        h.Type("mine\n");
        h.Run(h.Machine.SetWatchMode(WatchMode.Live, h.State));
        h.Changed("theirs\n");

        Assert.Empty(h.Reloads);
        Assert.Equal("mine\n", h.Buffer.Text);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
        Assert.False(h.Machine.HasNewerVersionOnDisk); // Live: the banner, not the Monitored dot
    }

    [Fact]
    public void Static_to_Monitored_when_the_file_is_back_to_what_the_tab_shows_adopts_it_quietly()
    {
        var h = new MachineHarness("one\n", WatchMode.Static);
        h.Run(h.Machine.SetWatchMode(WatchMode.Monitored, h.State));
        h.Changed("one\n");

        Assert.Null(h.Machine.Notice);
        Assert.Single(h.Effects.OfType<DiskAdopted>());
    }

    [Fact]
    public void Monitored_to_Live_with_unsaved_edits_keeps_the_Diverged_notice_and_reloads_nothing()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        h.Type("mine\n");
        h.Changed("theirs\n");
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);

        h.Run(h.Machine.SetWatchMode(WatchMode.Live, h.State));

        Assert.Empty(h.Reloads);
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
    }

    // ---- the "newer version on disk" flag (q48) ----

    [Fact]
    public void Newer_version_flag_is_set_by_a_change_in_Monitored_and_cleared_by_Reload()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        Assert.False(h.Machine.HasNewerVersionOnDisk);

        h.Changed("two\n");
        Assert.True(h.Machine.HasNewerVersionOnDisk);

        h.Run(h.Machine.Reload());
        Assert.False(h.Machine.HasNewerVersionOnDisk);
    }

    [Fact]
    public void Newer_version_flag_is_cleared_by_Keep_mine()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        h.Type("mine\n");
        h.Changed("two\n");
        Assert.True(h.Machine.HasNewerVersionOnDisk);

        h.Run(h.Machine.KeepMine());
        Assert.False(h.Machine.HasNewerVersionOnDisk);
        Assert.True(h.Machine.IsDiverged);
    }

    [Fact]
    public void Newer_version_flag_is_cleared_when_the_file_returns_to_what_the_tab_shows()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        h.Changed("two\n");
        Assert.True(h.Machine.HasNewerVersionOnDisk);

        h.Changed("one\n");
        Assert.False(h.Machine.HasNewerVersionOnDisk);
        Assert.Null(h.Machine.Notice);
    }

    [Fact]
    public void Newer_version_flag_follows_the_mode_while_the_notice_stays()
    {
        var h = new MachineHarness("one\n", WatchMode.Monitored);
        h.Type("mine\n");
        h.Changed("two\n");
        Assert.True(h.Machine.HasNewerVersionOnDisk);

        h.Run(h.Machine.SetWatchMode(WatchMode.Static, h.State));
        Assert.False(h.Machine.HasNewerVersionOnDisk);
        Assert.NotNull(h.Machine.Notice);

        h.Run(h.Machine.SetWatchMode(WatchMode.Monitored, h.State));
        Assert.True(h.Machine.HasNewerVersionOnDisk);
    }

    [Fact]
    public void Newer_version_flag_is_never_set_in_Live()
    {
        var h = new MachineHarness("one\n");
        h.Changed("two\n");
        Assert.False(h.Machine.HasNewerVersionOnDisk);
        h.Type("mine\n");
        h.Changed("three\n");
        Assert.Equal(ExternalChangeKind.Diverged, h.Machine.Notice!.Kind);
        Assert.False(h.Machine.HasNewerVersionOnDisk);
    }
}
