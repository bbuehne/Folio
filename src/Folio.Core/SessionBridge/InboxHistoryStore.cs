using System.Globalization;
using System.Text.Json;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.SessionBridge;

/// <summary>One answer the person gave in the Inbox (ADR 0844): which session and item it was for, and what was sent.</summary>
/// <param name="AnsweredAt">When the answer was handed to the session's bridge (UTC).</param>
/// <param name="Session">The session's id.</param>
/// <param name="SessionName">The session's name, as it gave it.</param>
/// <param name="Cwd">The session's folder, as text.</param>
/// <param name="ItemId">The item's id within its session.</param>
/// <param name="Kind">Question, task or note.</param>
/// <param name="Title">The item's title, as the session wrote it.</param>
/// <param name="Text">What the person typed, or null.</param>
/// <param name="Choices">The options the person chose (labels), possibly empty.</param>
public sealed record InboxHistoryEntry(
    DateTimeOffset AnsweredAt,
    string Session,
    string SessionName,
    string Cwd,
    string ItemId,
    InboxItemKind Kind,
    string Title,
    string? Text,
    IReadOnlyList<string> Choices);

/// <summary>
/// The Inbox's answer history (ADR 0844, owner answer q7 of the session bridge concept): every answer the person sent, kept
/// <see cref="RetentionDays"/> days in Folio's data folder (<see cref="AppPaths.InboxHistoryFile"/>) and removed by
/// <see cref="ClearAsync"/>.
/// <para><b>Format (OS-neutral, shared with the iOS companion, ADR 0842):</b> one UTF-8 JSON object,
/// <c>{"format":"folio.inboxHistory","version":1,"entries":[...]}</c>, oldest entry first. An entry is
/// <c>{"answeredAt": ISO 8601 UTC, "session", "sessionName", "cwd", "item", "kind": "question"|"task"|"note", "title",
/// "text"?: string, "choices": [string]}</c>. No paths are resolved and nothing in it is ever opened.</para>
/// <para>The file is rewritten atomically on every change (<see cref="AtomicFile"/>). Entries older than the retention and
/// beyond <see cref="MaxEntries"/> (oldest first) are dropped when the file is read or written. A file that cannot be read as
/// this format is moved aside to <c>inbox-history.json.unreadable</c> and the history starts empty (it is Folio's own record,
/// never a user file). Calls are serialised; file work runs off the caller's thread.</para>
/// </summary>
public sealed class InboxHistoryStore
{
    /// <summary>How long an answer is kept (owner answer q7).</summary>
    public const int RetentionDays = 30;

    /// <summary>The most answers kept; the oldest go first.</summary>
    public const int MaxEntries = 1000;

    /// <summary>The <c>format</c> field of the file.</summary>
    public const string FormatName = "folio.inboxHistory";

    /// <summary>The <c>version</c> this build reads and writes.</summary>
    public const int FormatVersion = 1;

    private const long MaxFileBytes = 64L * 1024 * 1024;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeProvider _time;
    private List<InboxHistoryEntry>? _entries;

    /// <param name="filePath">The history file; its folder is created when needed.</param>
    /// <param name="time">The clock for the retention (tests pass a fake one).</param>
    public InboxHistoryStore(string filePath, TimeProvider? time = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        FilePath = filePath;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The store of <paramref name="paths"/> (<see cref="AppPaths.InboxHistoryFile"/>).</summary>
    public static InboxHistoryStore For(AppPaths paths, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new InboxHistoryStore(paths.InboxHistoryFile, time);
    }

    /// <summary>The history file.</summary>
    public string FilePath { get; }

    /// <summary>The kept answers, oldest first, without the expired ones (which are removed from the file too).</summary>
    /// <exception cref="IOException">The file could not be read or rewritten.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the file was denied.</exception>
    public async Task<IReadOnlyList<InboxHistoryEntry>> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(
                () =>
                {
                    List<InboxHistoryEntry> entries = Entries();
                    if (Trim(entries))
                    {
                        Write(entries);
                    }

                    return (IReadOnlyList<InboxHistoryEntry>)[.. entries];
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Adds an answer and rewrites the file (expired and surplus entries dropped).</summary>
    /// <exception cref="IOException">The file could not be written; the answer is not kept.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the file was denied.</exception>
    public async Task AppendAsync(InboxHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await Task.Run(
                () =>
                {
                    List<InboxHistoryEntry> entries = [.. Entries(), entry];
                    Trim(entries);
                    Write(entries);
                    _entries = entries;
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            _entries = null; // read the file again next time: it is the record
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Removes every kept answer (deletes the file).</summary>
    /// <exception cref="IOException">The file could not be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the file was denied.</exception>
    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await Task.Run(
                () =>
                {
                    File.Delete(FilePath);
                    _entries = [];
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Serialises <paramref name="entries"/> in the file format (oldest first, as given).</summary>
    public static byte[] Serialize(IEnumerable<InboxHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
        {
            json.WriteStartObject();
            json.WriteString("format", FormatName);
            json.WriteNumber("version", FormatVersion);
            json.WriteStartArray("entries");
            foreach (InboxHistoryEntry e in entries)
            {
                json.WriteStartObject();
                json.WriteString("answeredAt", e.AnsweredAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
                json.WriteString("session", e.Session);
                json.WriteString("sessionName", e.SessionName);
                json.WriteString("cwd", e.Cwd);
                json.WriteString("item", e.ItemId);
                json.WriteString("kind", KindName(e.Kind));
                json.WriteString("title", e.Title);
                if (e.Text is not null)
                {
                    json.WriteString("text", e.Text);
                }

                json.WriteStartArray("choices");
                foreach (string choice in e.Choices)
                {
                    json.WriteStringValue(choice);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>Reads the file format; null when <paramref name="utf8"/> is not a history file this build reads. Entries with
    /// a missing, wrongly typed or damaged field are skipped.</summary>
    public static IReadOnlyList<InboxHistoryEntry>? Parse(ReadOnlySpan<byte> utf8)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow });
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out JsonElement format) || format.ValueKind != JsonValueKind.String || format.GetString() != FormatName
                || !root.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out int v) || v != FormatVersion
                || !root.TryGetProperty("entries", out JsonElement entries) || entries.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            List<InboxHistoryEntry> result = [];
            foreach (JsonElement e in entries.EnumerateArray())
            {
                try
                {
                    if (ParseEntry(e) is { } entry)
                    {
                        result.Add(entry);
                    }
                }
                catch (Exception ex) when (TolerantJson.IsMalformed(ex))
                {
                    // Text that is not Unicode: this entry is skipped, the others are kept.
                }
            }

            return result;
        }
        catch (Exception ex) when (TolerantJson.IsMalformed(ex))
        {
            return null;
        }
    }

    private static InboxHistoryEntry? ParseEntry(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object
            || Str(e, "answeredAt") is not { } at
            || !DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset answeredAt)
            || Str(e, "session") is not { } session
            || Str(e, "sessionName") is not { } name
            || Str(e, "cwd") is not { } cwd
            || Str(e, "item") is not { } item
            || Str(e, "kind") is not { } kindName || KindOf(kindName) is not { } kind
            || Str(e, "title") is not { } title
            || !e.TryGetProperty("choices", out JsonElement choices) || choices.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? text = null;
        if (e.TryGetProperty("text", out JsonElement textElement))
        {
            if (textElement.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            text = textElement.GetString();
        }

        List<string> chosen = [];
        foreach (JsonElement c in choices.EnumerateArray())
        {
            if (c.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            chosen.Add(c.GetString()!);
        }

        return new InboxHistoryEntry(answeredAt, session, name, cwd, item, kind, title, text, chosen);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string KindName(InboxItemKind kind) => kind switch
    {
        InboxItemKind.Task => "task",
        InboxItemKind.Note => "note",
        _ => "question",
    };

    private static InboxItemKind? KindOf(string name) => name switch
    {
        "question" => InboxItemKind.Question,
        "task" => InboxItemKind.Task,
        "note" => InboxItemKind.Note,
        _ => null,
    };

    // The entries as the file holds them (cached after the first read in this process).
    private List<InboxHistoryEntry> Entries()
    {
        if (_entries is not null)
        {
            return [.. _entries];
        }

        List<InboxHistoryEntry> read = ReadFile();
        _entries = read;
        return [.. read];
    }

    private List<InboxHistoryEntry> ReadFile()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        // One byte more than the cap shows that the cap is exceeded (SharedFile: read with sharing, closed at once, ADR 0832).
        byte[] bytes = SharedFile.ReadUpToRetrying(FilePath, MaxFileBytes + 1);
        if (bytes.Length <= MaxFileBytes && Parse(bytes) is { } parsed)
        {
            return [.. parsed];
        }

        // Not a history file this build reads (damaged, too large, or a newer version): keep it aside, start empty.
        File.Move(FilePath, FilePath + ".unreadable", overwrite: true);
        return [];
    }

    // Drops expired entries and the oldest beyond the cap. True when something was dropped.
    private bool Trim(List<InboxHistoryEntry> entries)
    {
        DateTimeOffset cutoff = _time.GetUtcNow() - TimeSpan.FromDays(RetentionDays);
        int removed = entries.RemoveAll(e => e.AnsweredAt < cutoff);
        if (entries.Count > MaxEntries)
        {
            removed += entries.Count - MaxEntries;
            entries.RemoveRange(0, entries.Count - MaxEntries);
        }

        return removed > 0;
    }

    private void Write(List<InboxHistoryEntry> entries)
    {
        if (entries.Count == 0)
        {
            File.Delete(FilePath);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            AtomicFile.WriteAllBytes(FilePath, Serialize(entries));
        }

        _entries = entries;
    }
}
