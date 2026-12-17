using Folio.Core.Documents;
using Folio.Core.History;
using Folio.Core.Logging;
using Folio.Core.Settings;
using Folio.Core.Watching;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.History;

/// <summary>
/// Where open tabs feed local history (ADR 0833, capture addendum): the version read at open, every external change the monitor
/// reports for an open tab, and every Folio save, each from bytes Folio already has, never by another read of the user's file.
/// Every method only queues on the <see cref="HistoryRecorder"/> (thread-safe, no I/O) and never throws: history is never a
/// reason an open, a save or a reload fails. Also keeps the recorder's options in step with the <c>history.*</c> settings.
/// </summary>
public sealed class HistoryCapture : IDisposable
{
    private readonly SettingsStore? _settings;
    private readonly ILogger _log;
    private long _withoutBytes;
    private bool _disposed;

    /// <summary>Starts following <paramref name="settings"/> (null: the recorder keeps its options).</summary>
    public HistoryCapture(HistoryRecorder recorder, SettingsStore? settings = null, ILogger? log = null)
    {
        Recorder = recorder ?? throw new ArgumentNullException(nameof(recorder));
        _settings = settings;
        _log = log ?? NullLogger.Instance;
        if (settings is not null)
        {
            Apply(settings.Current.History);
            settings.Changed += OnSettingsChanged;
        }
    }

    /// <summary>The queue the captures go to.</summary>
    public HistoryRecorder Recorder { get; }

    /// <summary>External changes not kept because the monitor sent no bytes (file above its content limit); the file was not read.</summary>
    public long SkippedWithoutBytes => Interlocked.Read(ref _withoutBytes);

    /// <summary>The version a tab was opened (or reverted, reopened, restored) from: the bytes the load read.</summary>
    public bool Opened(DocumentLoadResult load)
    {
        try
        {
            if (load is not { Status: DocumentLoadStatus.Loaded, Disk: { } disk, Bytes: { } bytes })
            {
                return false;
            }

            return Recorder.Capture(HistoryRecordRequest.WithBytes(disk.Path, HistoryVersionKind.Opened, bytes, disk.Sha256));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: the opened version could not be queued");
            return false;
        }
    }

    /// <summary>A successful save: the exact bytes written (<see cref="SaveResult.Bytes"/>).</summary>
    public bool Saved(SaveResult result)
    {
        try
        {
            if (result?.Bytes is not { } bytes)
            {
                return false;
            }

            return Recorder.Capture(HistoryRecordRequest.WithBytes(result.Disk.Path, HistoryVersionKind.Saved, bytes, result.Disk.Sha256));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: the saved version could not be queued");
            return false;
        }
    }

    /// <summary>
    /// A confirmed change of an open tab's file. Changed and Reappeared are kept as <c>external</c> from the monitor's bytes (hash
    /// checked, previous hash recorded); a file above the monitor's content limit arrives without bytes and is not kept (and not
    /// read). Deleted is kept without content. A rename away is recorded as deleted at the tab's path (the index has no "renamed
    /// from" field and the new path is not an open tab). Unreadable records nothing.
    /// </summary>
    public bool External(FileChange change)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(change);
            switch (change.Kind)
            {
                case FileChangeKind.Changed or FileChangeKind.Reappeared:
                    if (change.Content is not { } content)
                    {
                        return false;
                    }

                    if (content.Bytes is not { } bytes)
                    {
                        Interlocked.Increment(ref _withoutBytes);
                        _log.LogInformation(
                            "History: an external change of {File} ({Bytes} bytes) is above the monitor's content limit; not kept",
                            LogPrivacy.HashPath(change.Path), content.Length);
                        return false;
                    }

                    return Recorder.Capture(HistoryRecordRequest.WithBytes(change.Path, HistoryVersionKind.External, bytes, content.Sha256) with
                    {
                        PreviousHash = change.PreviousSha256,
                        Time = change.ObservedAtUtc,
                    });

                case FileChangeKind.Deleted:
                    return Recorder.Capture(HistoryRecordRequest.DeletedWithoutContent(change.Path) with
                    {
                        PreviousHash = change.PreviousSha256,
                        Time = change.ObservedAtUtc,
                    });

                default:
                    return false;
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: an external change could not be queued");
            return false;
        }
    }

    /// <summary>
    /// Folio moved an open tab's file (the tree's Rename, ADR 0524): a <c>renamed</c> version at the new path naming the content
    /// already stored under <paramref name="sha256"/> (no bytes are read; when that content was never stored the store says so and
    /// it is logged).
    /// </summary>
    public bool Moved(string newPath, string? sha256)
    {
        try
        {
            return sha256 is not null && Recorder.Capture(HistoryRecordRequest.WithStoredHash(newPath, HistoryVersionKind.Renamed, sha256));
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "History: a renamed version could not be queued");
            return false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_settings is not null)
        {
            _settings.Changed -= OnSettingsChanged;
        }
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.History != e.NewSettings.History)
        {
            Apply(e.NewSettings.History);
        }
    }

    private void Apply(HistorySettings settings)
    {
        Recorder.Options = HistoryOptions.FromSettings(settings, Recorder.Options);
        _log.LogInformation(
            "History {State}: {Days} days, {Versions} versions per file, {Bytes} bytes in all",
            settings.Enabled ? "on" : "off", settings.MaxAgeDays, settings.MaxVersionsPerFile, settings.MaxTotalBytes);
    }
}
