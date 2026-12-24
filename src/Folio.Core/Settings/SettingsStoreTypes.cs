namespace Folio.Core.Settings;

/// <summary>Why settings changed.</summary>
public enum SettingsChangeSource
{
    /// <summary>A call to <see cref="SettingsStore.Update"/> (typically the settings UI).</summary>
    Update,

    /// <summary>The file was edited outside Folio and re-read.</summary>
    ExternalEdit,
}

/// <summary>Raised when the effective settings differ from before. <see cref="ChangedKeys"/> are dotted JSON paths such as <c>editor.fontSize</c>.</summary>
public sealed class SettingsChangedEventArgs(
    FolioSettings oldSettings,
    FolioSettings newSettings,
    SettingsChangeSource source,
    IReadOnlyList<string> changedKeys) : EventArgs
{
    public FolioSettings OldSettings { get; } = oldSettings;

    public FolioSettings NewSettings { get; } = newSettings;

    public SettingsChangeSource Source { get; } = source;

    public IReadOnlyList<string> ChangedKeys { get; } = changedKeys;
}

/// <summary>Raised when the set of diagnostics changes (a file became invalid, or was fixed).</summary>
public sealed class SettingsDiagnosticsChangedEventArgs(IReadOnlyList<SettingsDiagnostic> diagnostics) : EventArgs
{
    public IReadOnlyList<SettingsDiagnostic> Diagnostics { get; } = diagnostics;
}

/// <summary>Outcome of <see cref="SettingsStore.Update"/>. Failures are reported here, not thrown.</summary>
public sealed record SettingsUpdateResult(bool Success, bool Written, string? Error)
{
    internal static SettingsUpdateResult Ok(bool written) => new(true, written, null);

    internal static SettingsUpdateResult Fail(string error) => new(false, false, error);
}

/// <summary>Counters for tests and diagnostics.</summary>
public sealed record SettingsStoreStatistics(int FileReads, int UnchangedSkips);

/// <summary>Tuning and test seams for <see cref="SettingsStore"/>.</summary>
public sealed class SettingsStoreOptions
{
    /// <summary>
    /// Quiet period after the last file-system notification before the file is re-read, so a burst of
    /// events from one save (rename-over, delete then create, write then attribute change) is one reload.
    /// Default 150 ms.
    /// </summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(150);

    /// <summary>How many times an unreadable file (locked by a writer) is retried, one debounce apart, before a diagnostic is raised. Default 8.</summary>
    public int ReadRetries { get; init; } = 8;

    /// <summary>Migration steps; null uses the built-in chain. Tests inject synthetic chains.</summary>
    public IReadOnlyList<SettingsMigration>? Migrations { get; init; }

    /// <summary>
    /// Called when a <c>Changed</c> or <c>DiagnosticsChanged</c> subscriber throws on the watcher thread.
    /// When null the exception is rethrown on that thread (it is not swallowed).
    /// </summary>
    public Action<Exception>? SubscriberFailed { get; init; }

    /// <summary>Waits between attempts to read a file another program holds; <see cref="Thread.Sleep(TimeSpan)"/> when null (tests).</summary>
    internal Action<TimeSpan>? TransientPause { get; init; }
}
