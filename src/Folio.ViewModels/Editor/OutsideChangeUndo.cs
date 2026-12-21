namespace Folio.ViewModels.Editor;

/// <summary>
/// Whether undo took a document back to text from before another program's change (owner decision q68, ADR 0853). An automatic
/// reload is one step on the editor's undo stack (ADR 0344), so Ctrl+Z past it brings back older text as an ordinary edit, and a
/// save of that would replace the other program's version. This follows the editor's undo positions, not the text, so it also holds
/// when the user goes on typing after the undo.
/// </summary>
/// <remarks>
/// <para>Every state of the editor's model is named by the page version at which it first appeared; <c>doc.changed</c> carries that
/// name as <c>altVersionId</c> when undo or redo returns to it (ADR 0120). A state is <em>before</em> the change when the last
/// outside reload is not among the steps that lead to it: all states older than the reload, and everything typed on top of one.
/// Versions only grow, so the states are kept as the few versions at which the answer changed, not one entry per keystroke.</para>
/// <para>Belongs to the tab, because the answer outlives the editor page: a page that is reopened starts with an empty undo stack
/// but the same text. UI thread only.</para>
/// </remarks>
internal sealed class OutsideChangeUndo
{
    /// <summary>States from version <c>From</c> up to the next entry have the answer <c>Before</c>. Ascending; never empty.</summary>
    private readonly List<(long From, bool Before)> _states = [(long.MinValue, false)];

    /// <summary>True when the document's text is from before another program's change that Folio had already loaded.</summary>
    public bool IsBefore { get; private set; }

    /// <summary>The editor page (re)opened the document: its undo stack is empty, the text and so the answer are unchanged.</summary>
    public void Opened() => Restart(IsBefore);

    /// <summary>A reload of another program's change became state <paramref name="version"/>: every older state is before it.</summary>
    public void Reloaded(long version)
    {
        Restart(before: true);
        _states.Add((version, false));
        IsBefore = false;
    }

    /// <summary>State <paramref name="version"/> was made from the current one (typing, paste, a command, another edit by Folio).</summary>
    public void Edited(long version)
    {
        if (_states[^1].Before != IsBefore)
        {
            _states.Add((version, IsBefore));
        }
    }

    /// <summary>
    /// Undo or redo made page version <paramref name="version"/>, which is state <paramref name="state"/> again. A state the page
    /// could not name (it then sends the new version) may be on either side of a reload; when there was one, asking is the safe answer.
    /// </summary>
    public void Moved(long version, long state)
    {
        if (state >= version)
        {
            IsBefore |= _states.Exists(s => s.Before);
            Edited(version);
            return;
        }

        IsBefore = _states.FindLast(s => s.From <= state).Before;
    }

    /// <summary>The text is what Folio last loaded from or wrote to the file, however it got there: nothing older would be saved.</summary>
    public void MatchesFile() => IsBefore = false;

    /// <summary>The user agreed to replace the other program's version, or the document belongs to another file: forget the reload.</summary>
    public void Forget()
    {
        IsBefore = false;
        Restart(before: false);
    }

    /// <summary>A restored tab: the session says its text was from before an outside change.</summary>
    public void Restore() => Restart(IsBefore = true);

    private void Restart(bool before)
    {
        _states.Clear();
        _states.Add((long.MinValue, before));
    }
}
