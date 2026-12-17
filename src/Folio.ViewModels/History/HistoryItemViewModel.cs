using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.History;

namespace Folio.ViewModels.History;

/// <summary>
/// One row of the History panel (ADR 0833): a version of the tab's file with when it happened (relative, and the exact time as a
/// tooltip), why ("Changed outside Folio" for an agent's write, "Saved by you" for a Folio save), its size and how much it grew
/// or shrank against the version before it.
/// </summary>
public sealed class HistoryItemViewModel : ObservableObject
{
    private static readonly CultureInfo Culture = CultureInfo.CurrentCulture;
    private string _timeText = string.Empty;
    private string _sizeChangeText = string.Empty;
    private string _name = string.Empty;

    internal HistoryItemViewModel(HistoryEntry entry)
    {
        Entry = entry ?? throw new ArgumentNullException(nameof(entry));
        LocalTime = entry.Time.ToLocalTime();
    }

    /// <summary>The index line this row shows.</summary>
    public HistoryEntry Entry { get; }

    /// <summary>When it happened, in local time.</summary>
    public DateTimeOffset LocalTime { get; }

    /// <summary>"Opened", "Changed outside Folio", "Saved by you", "Restored", "Deleted" or "Renamed".</summary>
    public string KindText => KindName(Entry.Kind);

    /// <summary>"agent", "you", ... for the caption of a version in the page (<c>14:02 · agent</c>).</summary>
    public string Who => Entry.Kind switch
    {
        HistoryVersionKind.External => "agent",
        HistoryVersionKind.Saved => "you",
        HistoryVersionKind.Restored => "restored",
        HistoryVersionKind.Deleted => "deleted",
        HistoryVersionKind.Renamed => "renamed",
        _ => "opened",
    };

    /// <summary>A glyph (Segoe Fluent Icons) for the kind.</summary>
    public string Glyph => Entry.Kind switch
    {
        HistoryVersionKind.External => "", // robot-like "bot": another program
        HistoryVersionKind.Saved => "", // save
        HistoryVersionKind.Restored => "", // history / restore
        HistoryVersionKind.Deleted => "", // delete
        HistoryVersionKind.Renamed => "", // rename
        _ => "", // open file
    };

    /// <summary>True for a version made by another program (the monitor saw it).</summary>
    public bool IsExternal => Entry.Kind == HistoryVersionKind.External;

    /// <summary>True when the version has content to show, compare or restore (a deletion may have none).</summary>
    public bool HasContent => Entry.Hash is not null;

    /// <summary>"just now", "5 min ago", "3 h ago", "yesterday 14:02", "12 Dec 14:02".</summary>
    public string TimeText
    {
        get => _timeText;
        private set => SetProperty(ref _timeText, value);
    }

    /// <summary>The exact local time, for the tooltip ("Tuesday, 15 December 2026 14:02:09").</summary>
    public string AbsoluteTimeText => LocalTime.ToString("dddd, d MMMM yyyy HH:mm:ss", Culture);

    /// <summary>The size of the version ("1.2 KB"), empty for a deletion without content.</summary>
    public string SizeText => HasContent ? FormatBytes(Entry.Length) : string.Empty;

    /// <summary>"+120 B", "-1.1 KB", "no size change", "first version" or empty.</summary>
    public string SizeChangeText
    {
        get => _sizeChangeText;
        private set => SetProperty(ref _sizeChangeText, value);
    }

    /// <summary>The caption the page shows for this version: "14:02:09 · agent" (today) or "12 Dec 14:02:09 · agent".</summary>
    public string Label { get; private set; } = string.Empty;

    /// <summary>What a screen reader says for the row.</summary>
    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value);
    }

    /// <summary>The display name of a kind.</summary>
    public static string KindName(HistoryVersionKind kind) => kind switch
    {
        HistoryVersionKind.External => "Changed outside Folio",
        HistoryVersionKind.Saved => "Saved by you",
        HistoryVersionKind.Restored => "Restored",
        HistoryVersionKind.Deleted => "Deleted",
        HistoryVersionKind.Renamed => "Renamed",
        _ => "Opened",
    };

    /// <summary>Bytes as "512 B", "1.2 KB", "3.4 MB" (1024-based, as Explorer shows them).</summary>
    public static string FormatBytes(long bytes)
    {
        double value = Math.Abs(bytes);
        string sign = bytes < 0 ? "-" : string.Empty;
        if (value < 1024)
        {
            return sign + value.ToString("0", Culture) + " B";
        }

        string[] units = ["KB", "MB", "GB", "TB"];
        int unit = -1;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return sign + value.ToString(value < 10 ? "0.#" : "0", Culture) + " " + units[unit];
    }

    /// <summary>Recomputes the texts that depend on the clock and on the version before this one (oldest has none).</summary>
    internal void Update(DateTimeOffset now, HistoryEntry? previousWithContent)
    {
        TimeText = Relative(now);
        DateTimeOffset localNow = now.ToLocalTime();
        // Seconds in the caption: an agent often writes twice in a minute, and two sides of a diff must not read the same.
        string clock = LocalTime.ToString("HH:mm:ss", Culture);
        Label = (LocalTime.Date == localNow.Date ? clock : LocalTime.ToString("d MMM", Culture) + " " + clock) + " · " + Who;
        SizeChangeText = !HasContent
            ? string.Empty
            : previousWithContent is null
                ? "first version"
                : Entry.Length == previousWithContent.Length
                    ? "same size"
                    : (Entry.Length > previousWithContent.Length ? "+" : string.Empty) + FormatBytes(Entry.Length - previousWithContent.Length);
        Name = string.Join(", ", new[] { KindText, TimeText, SizeText, SizeChangeText }.Where(s => s.Length > 0));
    }

    private string Relative(DateTimeOffset now)
    {
        TimeSpan age = now - Entry.Time;
        DateTimeOffset localNow = now.ToLocalTime();
        if (age < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return ((int)age.TotalMinutes).ToString(Culture) + " min ago";
        }

        if (LocalTime.Date == localNow.Date)
        {
            return ((int)age.TotalHours).ToString(Culture) + " h ago";
        }

        string clock = LocalTime.ToString("HH:mm", Culture);
        if (LocalTime.Date == localNow.Date.AddDays(-1))
        {
            return "yesterday " + clock;
        }

        return LocalTime.ToString(LocalTime.Year == localNow.Year ? "d MMM" : "d MMM yyyy", Culture) + " " + clock;
    }
}
