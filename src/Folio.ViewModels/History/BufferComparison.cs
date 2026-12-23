using System.Globalization;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.History;
using Folio.ViewModels.Editor;

namespace Folio.ViewModels.History;

/// <summary>What <see cref="BufferComparison.OpenAsync"/> did.</summary>
internal enum BufferComparisonStatus
{
    /// <summary>A comparison is shown; <see cref="BufferComparisonResult.Note"/> says why when it is the read-only one.</summary>
    Shown = 0,

    /// <summary>The version is not text, so nothing is shown.</summary>
    NotText,

    /// <summary>There is no editor page, or it refused.</summary>
    NotShown,

    /// <summary>The caller no longer wanted it when the version had been read.</summary>
    Superseded,

    /// <summary>The caller asked for a comparison only if lines differ, and none does; the note says what else does, if anything.</summary>
    SameLines,
}

/// <param name="Status">What happened.</param>
/// <param name="Note">Why changes cannot be put back in the comparison shown; empty when they can, or the view says it itself.</param>
internal sealed record BufferComparisonResult(BufferComparisonStatus Status, string Note = "");

/// <summary>
/// An older version from local history against a tab's text (ADR 0868), for the History panel, Activity and Show What Changed. The
/// diff is the editable one, whose changes can be put back one by one, only when nothing can go wrong with the text: the tab can be
/// edited and the version's text is certain. Otherwise it is the read-only comparison of ADR 0833, and the result says why.
/// </summary>
/// <remarks>Characters the tab's encoding cannot hold are allowed: a save refuses them by name and writes nothing
/// (<see cref="DocumentEncodingException"/>), as for text the user pastes.</remarks>
internal static class BufferComparison
{
    /// <summary>Opens the comparison in the tab's page. UI thread; reading the bytes runs on the thread pool.</summary>
    /// <param name="tab">The tab whose buffer is the right side.</param>
    /// <param name="bytes">The version's stored bytes.</param>
    /// <param name="label">The caption of the left side.</param>
    /// <param name="isWanted">Asked after every wait: false when the user has moved on.</param>
    /// <param name="onlyIfLinesDiffer">Shows nothing when only line endings or the encoding differ (<see cref="BufferComparisonStatus.SameLines"/>).</param>
    public static async Task<BufferComparisonResult> OpenAsync(
        DocumentTabViewModel tab, byte[] bytes, string label, Func<bool> isWanted, bool onlyIfLinesDiffer = false)
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(isWanted);
        DocumentEncoding encoding;
        VersionReading reading;
        do
        {
            encoding = tab.Document.Encoding;
            reading = await Task.Run(() => VersionReading.Of(bytes, encoding)).ConfigureAwait(true);
            if (!isWanted())
            {
                return new BufferComparisonResult(BufferComparisonStatus.Superseded);
            }
        }
        while (!encoding.Equals(tab.Document.Encoding));

        if (reading.Detected is not { } version)
        {
            return new BufferComparisonResult(BufferComparisonStatus.NotText);
        }

        TextDocument current = tab.Document;
        bool sameLines = HistoryPanelViewModel.SameLines(version.Text, current.Text);
        if (sameLines && onlyIfLinesDiffer)
        {
            return new BufferComparisonResult(
                BufferComparisonStatus.SameLines,
                (!string.Equals(version.Text, current.Text, StringComparison.Ordinal) ? " Only line endings differ." : string.Empty)
                + (!version.Encoding.Equals(current.Encoding) ? $" The encoding differs: {version.Encoding.DisplayName} there." : string.Empty));
        }

        bool onlyEncoding = sameLines
            && (!string.Equals(version.Text, current.Text, StringComparison.Ordinal) || !version.Encoding.Equals(current.Encoding));
        string note = ReadOnlyReason(tab, reading);
        tab.HistoryPanel.LastDiffOnlyEncoding = onlyEncoding;
        bool shown;
        if (tab.PageLink is not { } page)
        {
            shown = false;
        }
        else if (note.Length == 0 && !onlyEncoding)
        {
            shown = await page.OpenComparisonAsync(version.Text, label, CancellationToken.None).ConfigureAwait(true);
        }
        else
        {
            // The same lines: the editable diff would show nothing, while the read-only one says that only line endings or the encoding differ.
            var older = new HistoryVersion { Text = version.Text, Label = label, LanguageId = tab.Format.LanguageId };
            var newer = new HistoryVersion { Text = current.Text, Label = tab.IsDirty ? "Current, not saved" : "Current", LanguageId = tab.Format.LanguageId };
            shown = await page.OpenVersionDiffAsync(older, newer, onlyEncoding, CancellationToken.None).ConfigureAwait(true) is not null;
        }

        return shown
            ? new BufferComparisonResult(BufferComparisonStatus.Shown, onlyEncoding ? string.Empty : note)
            : new BufferComparisonResult(BufferComparisonStatus.NotShown);
    }

    /// <summary>Why the text of <paramref name="reading"/> must not be put into the tab, or empty when it may.</summary>
    private static string ReadOnlyReason(DocumentTabViewModel tab, VersionReading reading) => reading switch
    {
        _ when tab.IsReadOnly => "Read-only: this tab cannot be edited, so changes cannot be put back.",
        { IsDetectedLossy: true } => "Read-only: some of the older version cannot be read as text, so its changes cannot be put back.",
        { Kind: VersionReadingKind.NotValidInTab } =>
            $"Read-only: the older version is not {tab.Document.Encoding.DisplayName} like this tab, so its changes cannot be put back.",
        { Kind: VersionReadingKind.Ambiguous } => "Read-only: Folio is not sure of the older version's encoding, so its changes cannot be put back.",
        _ => string.Empty,
    };
}

/// <summary>Whether the version before a file's newest outside write was found (<see cref="OutsideWrite.FindAsync"/>).</summary>
internal enum OutsideWriteStatus
{
    Found = 0,

    /// <summary>The file's history could not be read; <see cref="OutsideWrite.Error"/> says why.</summary>
    Unreadable,

    /// <summary>History has no write by another program for this file.</summary>
    NoWrite,

    /// <summary>The write is known, the text before it is not kept (or is not text).</summary>
    BeforeNotKept,
}

/// <summary>
/// The newest write by another program in a file's local history and the version before it: what Activity's Show changes and the
/// command Show What Changed compare the tab's text with (ADR 0835, 0868).
/// </summary>
internal sealed record OutsideWrite(OutsideWriteStatus Status, DateTimeOffset Time, byte[] Before, string? Error)
{
    /// <summary>The time of the write as shown to the user, with its date when that is not today (as the History panel's captions).</summary>
    public string TimeText { get; private init; } = string.Empty;

    /// <summary>The caption of the version before the write.</summary>
    public string BeforeLabel => "Before the outside write at " + TimeText;

    /// <summary>Looks the write up. UI thread; the store reads on its own.</summary>
    public static async Task<OutsideWrite> FindAsync(HistoryCapture capture, string path)
    {
        ArgumentNullException.ThrowIfNull(capture);
        HistoryListResult list = await capture.Store.ListAsync(path).ConfigureAwait(true);
        if (!list.Succeeded)
        {
            return new OutsideWrite(OutsideWriteStatus.Unreadable, default, [], list.Error);
        }

        for (int i = 0; i < list.Entries.Count; i++)
        {
            if (list.Entries[i].Kind == HistoryVersionKind.External)
            {
                byte[]? before = await ReadBeforeAsync(capture, list.Entries, i).ConfigureAwait(true);
                return new OutsideWrite(before is null ? OutsideWriteStatus.BeforeNotKept : OutsideWriteStatus.Found, list.Entries[i].Time, before ?? [], null)
                {
                    TimeText = Describe(list.Entries[i].Time, capture.Recorder.Clock.GetUtcNow()),
                };
            }
        }

        return new OutsideWrite(OutsideWriteStatus.NoWrite, default, [], null);
    }

    private static string Describe(DateTimeOffset time, DateTimeOffset now)
    {
        DateTimeOffset local = time.ToLocalTime();
        return local.ToString(local.Date == now.ToLocalTime().Date ? "HH:mm:ss" : "d MMM HH:mm:ss", CultureInfo.CurrentCulture);
    }

    /// <summary>The bytes before the write at <paramref name="index"/>: its previous hash, else the next older version with content.</summary>
    private static async Task<byte[]?> ReadBeforeAsync(HistoryCapture capture, IReadOnlyList<HistoryEntry> entries, int index)
    {
        var candidates = new List<string>();
        if (entries[index].PreviousHash is { } previous)
        {
            candidates.Add(previous);
        }

        for (int i = index + 1; i < entries.Count; i++)
        {
            if (entries[i].Hash is { } hash && !candidates.Contains(hash, StringComparer.Ordinal))
            {
                candidates.Add(hash);
                break;
            }
        }

        foreach (string hash in candidates)
        {
            HistoryReadResult read = await capture.Store.ReadAsync(hash).ConfigureAwait(true);
            if (read is { Status: HistoryReadStatus.Ok, Bytes: { } bytes }
                && await Task.Run(() => DocumentCodec.Decode(bytes)).ConfigureAwait(true) is { Status: DocumentLoadStatus.Loaded, Document: not null })
            {
                return bytes;
            }
        }

        return null;
    }
}
