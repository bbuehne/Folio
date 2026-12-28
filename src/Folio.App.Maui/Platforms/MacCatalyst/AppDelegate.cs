using Folio.App.Maui.Services;
using Folio.ViewModels.Commands;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui;

/// <summary>The menu bar and the end of the app. Menu items carry the id of the Folio command they run, those of Open Recent also the path.</summary>
[Register("AppDelegate")]
public class AppDelegate : MauiUIApplicationDelegate
{
    private const string CommandAction = "folioCommand:";
    private const string ClearRecentAction = "folioClearRecent:";
    private const string QuitAction = "folioQuit:";
    private const string QuitRequestAction = "folioQuitRequest:reply:";

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        // AppKit sets its own answer to a quit request while it launches; Folio's comes after that.
        NSNotificationCenter.DefaultCenter.AddObserver(new NSString("NSApplicationDidFinishLaunchingNotification"),
            _ => MacAppKit.TakeQuitRequest(this, new Selector(QuitRequestAction)));
        return base.FinishedLaunching(application, launchOptions!);
    }

    public override void BuildMenu(IUIMenuBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        base.BuildMenu(builder);
        // Before the shell has started there are no commands; it asks for the menu again when there are.
        if (builder.System != UIMenuSystem.MainSystem || MacShell.Current?.App is not { } app) return;
        MacMenus.Build(builder, app, new Selector(CommandAction), new Selector(ClearRecentAction), new Selector(QuitAction));
    }

    public override void ValidateCommand(UICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        base.ValidateCommand(command);
        if (command.Action?.Name == ClearRecentAction)
        {
            command.Attributes = MacShell.Current?.App is { RecentFiles.Count: 0, RecentFolders.Count: 0 } ? UIMenuElementAttributes.Disabled : 0;
        }
        else if (command.Action?.Name == CommandAction && MacShell.Current?.Commands is { } commands)
        {
            string id = Target(command).Id ?? string.Empty;
            bool enabled = commands.TryGet(id, out FolioCommand? found) && found!.IsEnabled;
            command.Attributes = enabled ? 0 : UIMenuElementAttributes.Disabled;
            command.State = MacShell.Current?.IsOn(id) == true ? UIMenuElementState.On : UIMenuElementState.Off;
        }
    }

    public override void WillTerminate(UIApplication application)
    {
        MacShell.Current?.OnTerminating();
        base.WillTerminate(application);
    }

    [Export(CommandAction)]
    public void RunCommand(UICommand sender)
    {
        ArgumentNullException.ThrowIfNull(sender);
        (string? id, string? path) = Target(sender);
        MacShell.Current?.RunCommand(id, path);
    }

    [Export(ClearRecentAction)]
    public void ClearRecent(UICommand sender) => MacShell.Current?.ClearRecent();

    /// <summary>The Dock, a logout or a restart wants Folio to end.</summary>
    [Export(QuitRequestAction)]
    public void QuitRequested(NSObject request, NSObject reply) => MacShell.Current?.Quit();

    [Export(QuitAction)]
    public void Quit(NSObject sender) => MacShell.Current?.Quit();

    private static (string? Id, string? Path) Target(UICommand command) => command.PropertyList is NSArray pair
        ? (pair.GetItem<NSString>(0)?.ToString(), pair.GetItem<NSString>(1)?.ToString())
        : (command.PropertyList?.ToString(), null);
}
