using Folio.App.Maui.Views;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Settings;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>The one Settings window (ADR 0891), and what the menu bar does while it is in front. Main thread.</summary>
internal sealed class MacSettings(Application application, MacNotifications notifications, ILogger log) : ISettingsPresenter
{
    /// <summary>What opens something in a document window.</summary>
    private static readonly HashSet<string> ForDocuments = new(StringComparer.Ordinal)
    {
        CommandIds.FileNew, CommandIds.FileNewWindow, CommandIds.FileOpen, CommandIds.FileOpenRecent, CommandIds.WorkspaceOpenFolder, CommandIds.WorkspaceOpenRecentFolder,
        CommandIds.HelpUserGuide, CommandIds.HelpGettingStarted,
    };

    private SettingsWindow? _window;
    private bool _usedLast;

    /// <summary>
    /// The user is in the Settings window, not in a document. It is the window used last, not the one with the keyboard: while another app
    /// is in front no window of Folio has that, and a question of Settings would go to a document window.
    /// </summary>
    public bool IsInFront => _usedLast && _window is not null;

    /// <summary>The window for questions while it is in front, else null.</summary>
    public UIWindow? FrontWindow => IsInFront ? _window?.Handler?.PlatformView as UIWindow : null;

    /// <summary>The user went to a document window.</summary>
    public void NoteDocumentUsed() => _usedLast = false;

    /// <summary>Whether a menu item makes sense while the Settings window is in front.</summary>
    public static bool Takes(string id) => ForDocuments.Contains(id) || id is CommandIds.AppSettings or CommandIds.FileClose or CommandIds.FileCloseWindow
        or CommandIds.SearchFind or CommandIds.TabNext or CommandIds.TabPrevious or CommandIds.EditUndo or CommandIds.EditRedo;

    public void Show(SettingsViewModel viewModel)
    {
        _usedLast = true;
        if (_window is { } open)
        {
            if (ReferenceEquals(open.Model, viewModel))
            {
                application.ActivateWindow(open);
                return;
            }

            open.End();
        }

        var window = new SettingsWindow(viewModel, notifications, log);
        window.BecameKey += (_, _) => _usedLast = true;
        window.Destroying += (_, _) =>
        {
            window.End();
            if (ReferenceEquals(_window, window)) _window = null;
        };
        _window = window;
        application.OpenWindow(window);
    }

    /// <summary>Does what a command means in the Settings window. False when it is not for this window.</summary>
    public bool Run(string id)
    {
        if (_window is not { } window) return false;
        switch (id)
        {
            case CommandIds.AppSettings:
                return true; // it is in front already
            case CommandIds.FileClose or CommandIds.FileCloseWindow:
                application.CloseWindow(window);
                return true;
            case CommandIds.SearchFind:
                window.Search();
                return true;
            case CommandIds.TabNext or CommandIds.TabPrevious:
                window.Model.ShowAdjacentPage(id == CommandIds.TabNext ? 1 : -1);
                return true;
            case CommandIds.EditUndo or CommandIds.EditRedo:
                // The text box in use undoes its own typing.
                UIApplication.SharedApplication.SendAction(new Selector(id == CommandIds.EditUndo ? "undo:" : "redo:"), null, null, null);
                return true;
            default:
                return false;
        }
    }

    /// <summary>The app ends: what is still being typed is written while the settings file can be.</summary>
    public void End()
    {
        _window?.End();
        _window = null;
    }
}
