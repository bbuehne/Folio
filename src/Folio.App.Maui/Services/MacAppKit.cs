using System.Runtime.InteropServices;
using AppKit;
using Foundation;
using ObjCRuntime;

namespace Folio.App.Maui.Services;

/// <summary>
/// The few public AppKit parts Mac Catalyst does not offer in UIKit: the Open and Save panels that give a path without copying
/// the file, the red close button, and Quit. AppKit is loaded in every Catalyst app; the calls go through the Objective-C runtime.
/// Main thread only.
/// </summary>
internal static partial class MacAppKit
{
    private const string ObjC = "/usr/lib/libobjc.dylib";
    private const nint ResponseOk = 1;
    private const nint CloseButton = 0;
    private const uint CoreEventClass = 0x61657674; // 'aevt'
    private const uint QuitApplication = 0x71756974; // 'quit'

    public static async Task<IReadOnlyList<string>> PickOpenFilesAsync(string? folder)
    {
        using NSObject kept = Keep(Send(Class.GetHandle("NSOpenPanel"), "openPanel"));
        nint panel = kept.Handle;
        SendBool(panel, "setCanChooseFiles:", true);
        SendBool(panel, "setCanChooseDirectories:", false);
        SendBool(panel, "setAllowsMultipleSelection:", true);
        SetFolder(panel, folder);
        if (await RunAsync(panel).ConfigureAwait(true) != ResponseOk) return [];
        NSUrl?[] urls = NSArray.ArrayFromHandle<NSUrl>(Send(panel, "URLs")) ?? [];
        return [.. urls.Select(u => u?.Path).OfType<string>()];
    }

    public static async Task<string?> PickFolderAsync(string? folder)
    {
        using NSObject kept = Keep(Send(Class.GetHandle("NSOpenPanel"), "openPanel"));
        nint panel = kept.Handle;
        SendBool(panel, "setCanChooseFiles:", false);
        SendBool(panel, "setCanChooseDirectories:", true);
        SendBool(panel, "setAllowsMultipleSelection:", false);
        SendBool(panel, "setCanCreateDirectories:", true);
        SetFolder(panel, folder);
        return await RunAsync(panel).ConfigureAwait(true) == ResponseOk ? UrlOf(Send(panel, "URL"))?.Path : null;
    }

    /// <summary>A Finder window with the item selected.</summary>
    public static void RevealInFinder(string path)
    {
        using NSUrl url = NSUrl.CreateFileUrl(path, Directory.Exists(path), null);
        using NSArray items = NSArray.FromNSObjects(url);
        SendPointer(Send(Class.GetHandle("NSWorkspace"), "sharedWorkspace"), "activateFileViewerSelectingURLs:", items.Handle);
    }

    public static async Task<string?> PickSaveFileAsync(string? title, string name, string? folder)
    {
        using NSObject kept = Keep(Send(Class.GetHandle("NSSavePanel"), "savePanel"));
        nint panel = kept.Handle;
        SetString(panel, "setNameFieldStringValue:", name);
        if (title is not null) SetString(panel, "setMessage:", title);
        SendBool(panel, "setCanCreateDirectories:", true);
        SendBool(panel, "setExtensionHidden:", false);
        SetFolder(panel, folder);
        if (await RunAsync(panel).ConfigureAwait(true) != ResponseOk) return null;
        return UrlOf(Send(panel, "URL"))?.Path;
    }

    /// <summary>
    /// The native window that has <paramref name="toolbar"/>, or 0. UIKit has no public way from a scene to its NSWindow; a toolbar set
    /// through the scene's title bar is the same object in both.
    /// </summary>
    public static nint WindowWith(NSToolbar toolbar)
    {
        NSObject?[] windows = NSArray.ArrayFromHandle<NSObject>(Send(Application(), "windows")) ?? [];
        return windows.FirstOrDefault(w => w?.RespondsToSelector(new Selector("toolbar")) == true && Send(w.Handle, "toolbar") == toolbar.Handle)?.Handle ?? 0;
    }

    /// <summary>The look of the title bars and file panels: dark, light, or null for the system's.</summary>
    public static void SetAppearance(bool? dark)
    {
        nint appearance = 0;
        if (dark is { } wanted)
        {
            using var name = new NSString(wanted ? "NSAppearanceNameDarkAqua" : "NSAppearanceNameAqua");
            appearance = SendPointerReturning(Class.GetHandle("NSAppearance"), Selector.GetHandle("appearanceNamed:"), name.Handle);
        }

        SendPointer(Application(), "setAppearance:", appearance);
    }

    /// <summary>Folio has tabs of its own; the Mac's window tabs beside them (and their menu items) would only confuse.</summary>
    public static void TurnOffWindowTabs() => SendBool(Class.GetHandle("NSWindow"), "setAllowsAutomaticWindowTabbing:", false);

    /// <summary>Sends the red close button of <paramref name="window"/> to <paramref name="target"/> instead of closing the window.</summary>
    public static bool RedirectCloseButton(nint window, NSObject target, Selector action)
    {
        nint button = window == 0 ? 0 : SendInt(window, "standardWindowButton:", CloseButton);
        if (button == 0) return false;
        SendPointer(button, "setTarget:", target.Handle);
        SendPointer(button, "setAction:", action.Handle);
        return true;
    }

    /// <summary>The dot in the close button of a window with unsaved text.</summary>
    public static void SetEdited(nint window, bool edited)
    {
        if (window != 0) SendBool(window, "setDocumentEdited:", edited);
    }

    public static bool IsKey(nint window) => window != 0 && (byte)Send(window, "isKeyWindow") != 0;

    /// <summary>Calls <paramref name="becameKey"/> each time <paramref name="window"/> gets the keyboard, until the observer is removed.</summary>
    public static NSObject ObserveKey(nint window, Action becameKey) => NSNotificationCenter.DefaultCenter.AddObserver(
        new NSString("NSWindowDidBecomeKeyNotification"), _ => becameKey(), ObjCRuntime.Runtime.GetNSObject(window));

    /// <summary>
    /// Ends the app from a turn of the run loop of its own. AppKit waits inside this call until the windows are away, and that work comes
    /// over the main queue: called from a block of that queue it would wait for itself until macOS kills the process.
    /// </summary>
    public static void Terminate() => NSTimer.CreateScheduledTimer(TimeSpan.Zero, _ => SendPointer(Application(), "terminate:", 0));

    /// <summary>
    /// The Dock, a logout and a restart ask for the end with an Apple event. By default the Mac answers it by closing every window and
    /// ends the app after that; with this it only calls <paramref name="action"/> of <paramref name="target"/>, as Quit in the menu does.
    /// </summary>
    public static void TakeQuitRequest(NSObject target, Selector action) => SendEventHandler(
        Send(Class.GetHandle("NSAppleEventManager"), "sharedAppleEventManager"),
        Selector.GetHandle("setEventHandler:andSelector:forEventClass:andEventID:"),
        target.Handle, action.Handle, CoreEventClass, QuitApplication);

    private static nint Application() => Send(Class.GetHandle("NSApplication"), "sharedApplication");

    /// <summary>AppKit lets go of a panel when it closes; it is asked for its answer after that, so Folio keeps it until then.</summary>
    private static NSObject Keep(nint panel) =>
        ObjCRuntime.Runtime.GetNSObject(panel) ?? throw new InvalidOperationException("The Mac did not give a file panel.");

    private static NSUrl? UrlOf(nint handle) => ObjCRuntime.Runtime.GetNSObject<NSUrl>(handle);

    private static void SetFolder(nint panel, string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return;
        using NSUrl url = NSUrl.CreateFileUrl(folder, true, null);
        SendPointer(panel, "setDirectoryURL:", url.Handle);
    }

    private static void SetString(nint target, string selector, string value)
    {
        using var text = new NSString(value);
        SendPointer(target, selector, text.Handle);
    }

    /// <summary>Shows a panel without blocking the main thread; the document behind it keeps being saved and watched.</summary>
    private static unsafe Task<nint> RunAsync(nint panel)
    {
        var answer = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        delegate* unmanaged<nint, nint, void> trampoline = &OnPanelDone;
        using var block = new BlockLiteral(trampoline, (Action<nint>)(r => answer.TrySetResult(r)), typeof(MacAppKit), nameof(OnPanelDone));
        BlockLiteral* pointer = &block;
        SendPointer(panel, "beginWithCompletionHandler:", (nint)pointer);
        return answer.Task;
    }

    [UnmanagedCallersOnly]
    private static void OnPanelDone(nint block, nint response) => BlockLiteral.GetTarget<Action<nint>>(block)?.Invoke(response);

    private static nint Send(nint target, string selector) => Send(target, Selector.GetHandle(selector));

    private static nint SendInt(nint target, string selector, nint value) => SendPointerReturning(target, Selector.GetHandle(selector), value);

    private static void SendPointer(nint target, string selector, nint value) => SendVoid(target, Selector.GetHandle(selector), value);

    private static void SendBool(nint target, string selector, bool value) => SendVoidBool(target, Selector.GetHandle(selector), value ? (byte)1 : (byte)0);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendPointerReturning(nint target, nint selector, nint value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendVoid(nint target, nint selector, nint value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendEventHandler(nint target, nint selector, nint handler, nint handlerSelector, uint eventClass, uint eventId);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendVoidBool(nint target, nint selector, byte value);
}
