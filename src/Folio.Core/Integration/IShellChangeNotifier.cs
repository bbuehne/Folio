namespace Folio.Core.Integration;

/// <summary>
/// Tells Windows that Folio changed something it caches (ADR 0720, 0722). The real implementation lives in the shell
/// (<c>SHChangeNotify(SHCNE_ASSOCCHANGED)</c> and a <c>WM_SETTINGCHANGE "Environment"</c> broadcast); tests use a recorder,
/// so no test ever broadcasts to the desktop.
/// </summary>
public interface IShellChangeNotifier
{
    /// <summary>File associations or context-menu verbs changed.</summary>
    void AssociationsChanged();

    /// <summary>The user's environment (PATH) changed.</summary>
    void EnvironmentChanged();
}
