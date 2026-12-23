namespace Folio.ViewModels.Commands;

/// <summary>
/// Whose keyboard habits the shortcuts follow (ADR 0871). The shell says which when it creates the app, so both tables can be tested on
/// any computer. The stored names are the same on both: <c>Ctrl</c> is the Command key of a Mac, <c>Alt</c> its Option key, and
/// <c>Win</c> its Control key.
/// </summary>
public enum ShortcutPlatform
{
    /// <summary>Ctrl, Alt and Shift; Windows keeps the Windows key.</summary>
    Windows = 0,

    /// <summary>Command, Option, Shift and Control.</summary>
    Mac,
}
