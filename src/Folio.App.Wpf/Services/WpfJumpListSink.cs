using System.Windows;
using System.Windows.Shell;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Applies jump list entries to the Windows taskbar with WPF's <see cref="JumpList"/> (part of the framework; no extra
/// package). Each entry is a <see cref="JumpTask"/> that starts <c>Folio.exe</c> with the entry's arguments, so a click
/// is an ordinary second launch and reaches the running instance through the single-instance pipe (ADR 0041, 0184). A
/// task rather than a <c>JumpPath</c>, because a path only shows when Folio is registered for that file type.
/// </summary>
internal sealed class WpfJumpListSink : IJumpListSink
{
    private readonly Application _application;
    private readonly string _exePath;
    private IReadOnlyList<JumpListEntry> _current = [];

    public WpfJumpListSink(Application application, string exePath)
    {
        _application = application;
        _exePath = exePath;
    }

    public event EventHandler<IReadOnlyList<JumpListEntry>>? EntriesRemovedByUser;

    public void Apply(IReadOnlyList<JumpListEntry> entries)
    {
        // Windows' own Recent and Frequent groups would list files by the shell's rules, not Folio's list.
        var list = new JumpList { ShowRecentCategory = false, ShowFrequentCategory = false };
        foreach (JumpTask task in CreateTasks(entries, _exePath))
        {
            list.JumpItems.Add(task);
        }

        list.JumpItemsRemovedByUser += OnJumpItemsRemovedByUser;
        _current = entries;
        JumpList.SetJumpList(_application, list); // also applies it to the shell
    }

    /// <summary>The <see cref="JumpTask"/> for each entry; split out so tests can check them without touching the shell.</summary>
    internal static IReadOnlyList<JumpTask> CreateTasks(IReadOnlyList<JumpListEntry> entries, string exePath) =>
    [
        .. entries.Select(entry => new JumpTask
        {
            Title = entry.Title,
            Description = entry.Description,
            ApplicationPath = exePath,
            Arguments = entry.Arguments,
            IconResourcePath = exePath,
            IconResourceIndex = 0,
            CustomCategory = entry.Category,
        }),
    ];

    private void OnJumpItemsRemovedByUser(object? sender, JumpItemsRemovedEventArgs e)
    {
        // The shell hands back items it knew; match them to ours by the arguments, which are unique per path.
        JumpListEntry[] removed =
        [
            .. e.RemovedItems.OfType<JumpTask>()
                .Select(t => _current.FirstOrDefault(entry => string.Equals(entry.Arguments, t.Arguments, StringComparison.Ordinal)))
                .OfType<JumpListEntry>(),
        ];
        if (removed.Length > 0)
        {
            EntriesRemovedByUser?.Invoke(this, removed);
        }
    }
}
