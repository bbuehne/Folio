using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>The Keyboard page (<c>keyboard.shortcuts</c>, ADR 0866).</summary>
public sealed partial class SettingsViewModel
{
    private const string ShortcutsKey = "keyboard.shortcuts";

    /// <summary>The list of commands with their shortcuts; null in a window without the app's commands (some tests).</summary>
    public ShortcutEditorViewModel? Shortcuts { get; private set; }

    private void InitializeShortcuts()
    {
        if (_services.Commands is { } commands)
        {
            Shortcuts = new ShortcutEditorViewModel(
                commands.Commands, () => _shown.Keyboard.Shortcuts, CommitShortcuts, _dialogs, () => !_disposed && IsEditable, _services.CharacterTypedBy, commands.Platform, _services.OffersCommand);
        }
    }

    /// <summary>Changes the overrides as they are in the file now; the key goes when none is left. False when the store refused (<see cref="SaveError"/>).</summary>
    private bool CommitShortcuts(Func<ShortcutOverrides, ShortcutOverrides> change)
    {
        SettingsUpdateResult result = change(_store.Current.Keyboard.Shortcuts).Count == 0
            ? _store.ResetToDefault([ShortcutsKey])
            : _store.Update(s => s with { Keyboard = s.Keyboard with { Shortcuts = change(s.Keyboard.Shortcuts) } });
        SaveError = result.Success ? null : result.Error;
        Reload();
        return result.Success;
    }
}
