namespace Folio.Core.Settings;

public enum SettingsDiagnosticSeverity
{
    /// <summary>Informational, nothing is wrong (for example a file written by a newer Folio).</summary>
    Info,

    /// <summary>One key was unusable and its default is in effect; the rest of the file applies.</summary>
    Warning,

    /// <summary>The whole file could not be used; the last good settings stay in effect and the file is never overwritten.</summary>
    Error,
}

public enum SettingsDiagnosticCode
{
    /// <summary>The file is not valid JSON (after allowing comments and trailing commas), is empty, or its root is not an object.</summary>
    InvalidJson,

    /// <summary>A key has the wrong type or an out-of-range value; its default applies.</summary>
    InvalidValue,

    /// <summary>The file exists but could not be read (for example locked by another program).</summary>
    UnreadableFile,

    /// <summary>The file declares a <c>schemaVersion</c> newer than this build knows; it was read best-effort.</summary>
    NewerSchema,

    /// <summary>A migration from an older schema failed or no migration step exists.</summary>
    MigrationFailed,
}

/// <summary>
/// A problem found while loading settings. Reported through <c>SettingsStore.Diagnostics</c>,
/// never thrown. <see cref="Key"/> is a dotted path such as <c>editor.fontSize</c>, or null for whole-file problems.
/// </summary>
public sealed record SettingsDiagnostic(
    SettingsDiagnosticSeverity Severity,
    SettingsDiagnosticCode Code,
    string? Key,
    string Message);
