using Folio.Core.Documents;

namespace Folio.Core.Changes;

/// <summary>Timing of the per-document change state machine (ADR 0343, 0346).</summary>
public sealed record DocumentChangeOptions
{
    /// <summary>
    /// The shortest time between two automatic reloads of one document: at most four per second (SPEC 5.4: "at most a few
    /// per second"). Content that arrives sooner waits; only the newest waiting content is reloaded.
    /// </summary>
    public TimeSpan MinReloadInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long after the monitor reports a deletion the state machine waits before it shows the "deleted" notice. A file that
    /// comes back within this window is treated as modified (SPEC 5.4 "within a few seconds"). The monitor itself already
    /// waits <c>DeleteConfirmDelay</c> (300 ms) before it reports a deletion, so the window from the delete is about 3.3 s.
    /// </summary>
    public TimeSpan DeleteGracePeriod { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>How many times in a row an automatic reload that could not be applied (page busy, failed) is retried before the "changed on disk" notice is shown instead.</summary>
    public int MaxReloadRetries { get; init; } = 5;

    /// <summary>Throws for a value no machine can work with.</summary>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MinReloadInterval, TimeSpan.Zero, nameof(MinReloadInterval));
        ArgumentOutOfRangeException.ThrowIfLessThan(DeleteGracePeriod, TimeSpan.Zero, nameof(DeleteGracePeriod));
        ArgumentOutOfRangeException.ThrowIfNegative(MaxReloadRetries, nameof(MaxReloadRetries));
    }
}

/// <summary>What the external-change notice (the banner, folio-e33.5) is about (SPEC 5.4).</summary>
public enum ExternalChangeKind
{
    /// <summary>The file changed and the buffer has no unsaved edits, but it was not reloaded automatically (the setting is off, or the new content cannot be edited). Offers Reload and Show changes.</summary>
    ChangedOnDisk = 1,

    /// <summary>The file changed while the buffer has unsaved edits (or the user kept their version before). Never reloaded automatically. Offers Show diff, Reload (asks first) and Keep mine.</summary>
    Diverged,

    /// <summary>
    /// The file changed, but its lines are the same as the buffer's: only line endings or the encoding differ, which the line
    /// diff cannot show ("No differences"). <see cref="ExternalChangeNotice.Detail"/> says what differs. Offers Reload and Keep mine.
    /// </summary>
    LineEndingsOnly,

    /// <summary>The file was deleted or renamed away and did not come back within the grace period. Offers Keep open as unsaved and Close.</summary>
    Deleted,

    /// <summary>The file exists but cannot be read, or no longer reads as text (binary, too large). Offers Dismiss.</summary>
    Unreadable,
}

/// <summary>The actions a notice offers. The banner shows a button per flag.</summary>
[Flags]
public enum ExternalChangeActions
{
    None = 0,

    /// <summary>Load the content on disk. With unsaved edits the view model asks first (it discards them).</summary>
    Reload = 1,

    /// <summary>Open the diff view: disk (left) against the buffer (right), with per-hunk accept (ADR 0350).</summary>
    ShowChanges = 2,

    /// <summary>Keep the buffer; it is marked diverged, so the next save asks before it overwrites the file.</summary>
    KeepMine = 4,

    /// <summary>Keep the deleted file's tab open with its text as unsaved changes.</summary>
    KeepOpenAsUnsaved = 8,

    /// <summary>Close the tab (asks first when it has unsaved edits).</summary>
    Close = 16,

    /// <summary>Hide the notice.</summary>
    Dismiss = 32,
}

/// <summary>A notice for the user about the file on disk (SPEC 5.4). Immutable; a new one replaces the old.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Actions">What the user can do.</param>
/// <param name="Disk">The content on disk the notice is about (null for <see cref="ExternalChangeKind.Deleted"/> and an unreadable file).</param>
/// <param name="Detail">An extra sentence for the banner (what differs, why it cannot be read), or null.</param>
/// <param name="RenamedTo">For <see cref="ExternalChangeKind.Deleted"/>: where the file was renamed to, when the monitor saw it.</param>
/// <param name="ObservedAt">When the change was observed.</param>
public sealed record ExternalChangeNotice(
    ExternalChangeKind Kind,
    ExternalChangeActions Actions,
    DiskContent? Disk,
    string? Detail,
    string? RenamedTo,
    DateTimeOffset ObservedAt)
{
    /// <summary>True when <paramref name="action"/> is offered.</summary>
    public bool Allows(ExternalChangeActions action) => (Actions & action) == action && action != ExternalChangeActions.None;

    /// <summary>True when both notices say the same thing (the time is not compared).</summary>
    public bool SameAs(ExternalChangeNotice? other) =>
        other is not null
        && Kind == other.Kind
        && Actions == other.Actions
        && ReferenceEquals(Disk, other.Disk)
        && string.Equals(Detail, other.Detail, StringComparison.Ordinal)
        && string.Equals(RenamedTo, other.RenamedTo, StringComparison.Ordinal);
}

/// <summary>The buffer as the state machine needs to see it: the current snapshot and whether it has unsaved edits.</summary>
/// <param name="Document">The tab's current snapshot.</param>
/// <param name="IsDirty">True when it differs from what was last loaded or saved (ADR 0063).</param>
public readonly record struct BufferState(TextDocument Document, bool IsDirty);

/// <summary>How an automatic or explicit reload ended (<see cref="DocumentChangeStateMachine.OnReloadCompleted"/>).</summary>
public enum ReloadOutcome
{
    /// <summary>The buffer now holds the content on disk.</summary>
    Applied = 0,

    /// <summary>
    /// Not applied because the buffer had unsaved edits by the time it would have been applied (a keystroke raced the reload).
    /// The user's text is kept and the document becomes diverged (ADR 0347).
    /// </summary>
    BufferDirty,

    /// <summary>Not applied because something else was in progress (a save, a page reload, another host edit); retried shortly.</summary>
    Busy,

    /// <summary>Not applied because of an error; retried a few times, then a notice is shown.</summary>
    Failed,
}

/// <summary>Something the host must do after the state machine handled an input.</summary>
public abstract record DocumentChangeEffect;

/// <summary>
/// Reload the buffer with <paramref name="Content"/> (always text), then report the result with
/// <see cref="DocumentChangeStateMachine.OnReloadCompleted"/>. An automatic reload (<paramref name="IsExplicit"/> false) must
/// never discard user input: if the buffer is dirty when it would be applied, report <see cref="ReloadOutcome.BufferDirty"/>.
/// An explicit one (the user chose Reload and confirmed discarding edits) replaces the buffer.
/// </summary>
public sealed record ReloadRequested(DiskContent Content, bool IsExplicit) : DocumentChangeEffect;

/// <summary>
/// The content on disk equals the buffer (an agent wrote what the buffer already had, or the user typed what is on disk):
/// take <paramref name="Content"/>'s disk state as the buffer's baseline, so the buffer is clean, with no notice.
/// </summary>
public sealed record DiskAdopted(DiskContent Content) : DocumentChangeEffect;

/// <summary>The notice changed (null: no notice).</summary>
public sealed record NoticeChanged(ExternalChangeNotice? Notice) : DocumentChangeEffect;
