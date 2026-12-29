using System.Runtime.InteropServices;
using AppKit;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>One key press: the native window it is for, the key's place, what it types without Command, Option and Control, and what is held.</summary>
internal readonly record struct MacKeyEvent(nint Window, int KeyCode, string? Typed, bool Command, bool Option, bool Shift, bool Control);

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
    private const nint InformationalRequest = 10; // one bounce; a critical one goes on until the user comes
    private const ulong KeyDownMask = 1 << 10;
    private const nint RegularPolicy = 0; // a place in the Dock and a menu bar
    private const nint AccessoryPolicy = 1; // neither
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
    private static nint WindowWith(NSToolbar toolbar)
    {
        NSObject?[] windows = NSArray.ArrayFromHandle<NSObject>(Send(Application(), "windows")) ?? [];
        return windows.FirstOrDefault(w => w?.RespondsToSelector(new Selector("toolbar")) == true && Send(w.Handle, "toolbar") == toolbar.Handle)?.Handle ?? 0;
    }

    /// <summary>
    /// The native window of a scene, or 0. It appears some moments after its scene, and is found by a toolbar that is on it only until then.
    /// </summary>
    public static async Task<nint> FindWindowAsync(UITitlebar titlebar)
    {
        nint window = 0;
        using var mark = new NSToolbar("folio-window") { Visible = false };
        titlebar.Toolbar = mark;
        for (int i = 0; i < 50 && window == 0; i++)
        {
            window = WindowWith(mark);
            if (window == 0) await Task.Delay(100).ConfigureAwait(true);
        }

        titlebar.Toolbar = null;
        return window;
    }

    /// <summary>
    /// Shows <paramref name="press"/> every key press in Folio's windows before the menu bar and the controls get it, until the watch is
    /// ended with <see cref="StopWatchingKeys"/>. True means the press is dealt with and goes no further. An exception goes to
    /// <paramref name="failed"/> and the press goes on: thrown into the system's call, it would end Folio.
    /// </summary>
    public static unsafe NSObject? WatchKeys(Func<MacKeyEvent, bool> press, Action<Exception> failed)
    {
        Func<MacKeyEvent, bool> guarded = key =>
        {
            try
            {
                return press(key);
            }
            catch (Exception ex)
            {
                failed(ex);
                return false;
            }
        };
        delegate* unmanaged<nint, nint, nint> trampoline = &OnKeyDown;
        using var block = new BlockLiteral(trampoline, guarded, typeof(MacAppKit), nameof(OnKeyDown));
        BlockLiteral* pointer = &block;
        return ObjCRuntime.Runtime.GetNSObject(SendMonitor(
            Class.GetHandle("NSEvent"), Selector.GetHandle("addLocalMonitorForEventsMatchingMask:handler:"), KeyDownMask, (nint)pointer));
    }

    public static void StopWatchingKeys(NSObject watch)
    {
        SendPointer(Class.GetHandle("NSEvent"), "removeMonitor:", watch.Handle);
        watch.Dispose();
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

    /// <summary>The user is in Folio: one of its windows, or its menu bar, is in front.</summary>
    public static bool IsActive => (byte)Send(Application(), "isActive") != 0;

    /// <summary>
    /// Keeps the window in use in front while Folio starts; to be called before UIKit starts. When only the Finder is there, macOS makes a
    /// program that starts the active one, even if it was asked not to. It leaves out a program without a place in the Dock, so Folio
    /// is one until its launch is over. <paramref name="failed"/> is called if macOS does not give the place back.
    /// </summary>
    public static void StartBehind(Action failed)
    {
        NSNotificationCenter center = NSNotificationCenter.DefaultCenter;
        center.AddObserver(new NSString("NSApplicationWillFinishLaunchingNotification"), _ =>
        {
            // Active this early, somebody has opened Folio while it started. The change of kind would take the front from it again.
            if (IsActive || !SetPolicy(AccessoryPolicy)) return;
            // The first turn of the run loop after the launch is late enough: Folio then stays behind (tried on macOS 27.2.1, ADR 0902).
            center.AddObserver(new NSString("NSApplicationDidFinishLaunchingNotification"), _ => NSTimer.CreateScheduledTimer(TimeSpan.Zero, _ =>
            {
                if (!SetPolicy(RegularPolicy)) failed();
            }));
        });
    }

    private static bool SetPolicy(nint policy) => (byte)SendInt(Application(), "setActivationPolicy:", policy) != 0;

    /// <summary>The number on the icon in the Dock; none when empty.</summary>
    public static void SetDockBadge(string text)
    {
        using NSString? label = text.Length > 0 ? new NSString(text) : null;
        SendPointer(Send(Application(), "dockTile"), "setBadgeLabel:", label?.Handle ?? 0);
    }

    /// <summary>Does nothing while Folio is active. The answer is for <see cref="StopBounce"/>.</summary>
    public static nint BounceDockIcon() => SendInt(Application(), "requestUserAttention:", InformationalRequest);

    public static void StopBounce(nint request) => SendPointer(Application(), "cancelUserAttentionRequest:", request);

    /// <summary>Calls <paramref name="becameKey"/> each time <paramref name="window"/> gets the keyboard, until the observer is removed.</summary>
    public static NSObject ObserveKey(nint window, Action becameKey) => NSNotificationCenter.DefaultCenter.AddObserver(
        new NSString("NSWindowDidBecomeKeyNotification"), _ => becameKey(), ObjCRuntime.Runtime.GetNSObject(window));

    /// <summary>The same for when the keyboard goes to another window or app.</summary>
    public static NSObject ObserveKeyLoss(nint window, Action lostKey) => NSNotificationCenter.DefaultCenter.AddObserver(
        new NSString("NSWindowDidResignKeyNotification"), _ => lostKey(), ObjCRuntime.Runtime.GetNSObject(window));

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

    [UnmanagedCallersOnly]
    private static nint OnKeyDown(nint block, nint keyEvent)
    {
        nint flags = Send(keyEvent, "modifierFlags");
        var press = new MacKeyEvent(
            Send(keyEvent, "window"),
            (ushort)Send(keyEvent, "keyCode"),
            NSString.FromHandle(Send(keyEvent, "charactersIgnoringModifiers")),
            Command: (flags & (1 << 20)) != 0,
            Option: (flags & (1 << 19)) != 0,
            Shift: (flags & (1 << 17)) != 0,
            Control: (flags & (1 << 18)) != 0);
        return BlockLiteral.GetTarget<Func<MacKeyEvent, bool>>(block)?.Invoke(press) == true ? 0 : keyEvent;
    }

    private static nint Send(nint target, string selector) => Send(target, Selector.GetHandle(selector));

    private static nint SendInt(nint target, string selector, nint value) => SendPointerReturning(target, Selector.GetHandle(selector), value);

    private static void SendPointer(nint target, string selector, nint value) => SendVoid(target, Selector.GetHandle(selector), value);

    private static void SendBool(nint target, string selector, bool value) => SendVoidBool(target, Selector.GetHandle(selector), value ? (byte)1 : (byte)0);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint target, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendPointerReturning(nint target, nint selector, nint value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendMonitor(nint target, nint selector, ulong mask, nint block);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendVoid(nint target, nint selector, nint value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendEventHandler(nint target, nint selector, nint handler, nint handlerSelector, uint eventClass, uint eventId);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendVoidBool(nint target, nint selector, byte value);
}
