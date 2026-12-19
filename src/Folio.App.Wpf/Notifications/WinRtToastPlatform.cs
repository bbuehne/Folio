using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Folio.App.Wpf.Notifications;

/// <summary>
/// Windows toasts for one app id through the WinRT <c>Windows.UI.Notifications</c> API (folio-ltg.10, ADR 0844), activated with
/// <c>RoGetActivationFactory</c>/<c>RoActivateInstance</c> and called through the interfaces' vtables, like
/// <see cref="Services.WindowsTextScale"/>: the app keeps its plain <c>net10.0-windows</c> target (no Windows SDK projection, no
/// Windows-versioned target framework, no new package). Interface ids and method order are those of the Windows SDK 10.0.26100.0
/// headers <c>windows.ui.notifications.h</c> and <c>windows.data.xml.dom.h</c>.
/// <para>
/// Registration is not done here: the app id is the one Velopack's installer puts on Folio's Start menu shortcut and sets for the
/// process (<c>velopack.FolioApp</c>, ADR 0844 as built). Nothing is written to the registry. A click reaches Folio through the
/// toast's <c>Activated</c> event while this process runs (the shortcut has no COM activator, so a toast clicked after Folio
/// closed could not reach it; <see cref="RemoveAll"/> takes Folio's toasts back when it closes).
/// </para>
/// </summary>
internal sealed unsafe partial class WinRtToastPlatform : IToastPlatform
{
    private const string ManagerClass = "Windows.UI.Notifications.ToastNotificationManager";
    private const string NotificationClass = "Windows.UI.Notifications.ToastNotification";
    private const string XmlDocumentClass = "Windows.Data.Xml.Dom.XmlDocument";
    private const int ENoInterface = unchecked((int)0x80004002);

    // windows.ui.notifications.h / windows.data.xml.dom.h, Windows SDK 10.0.26100.0. The vtable slots below count IUnknown (3) and
    // IInspectable (3) first, so a WinRT interface's first own method is slot 6.
    internal static readonly Guid IidManagerStatics = new("50ac103f-d235-4598-bbef-98fe4d1a3ad4");   // 7 CreateToastNotifierWithId
    internal static readonly Guid IidManagerStatics2 = new("7ab93c52-0e48-4750-ba9d-1a4113981847");  // 6 get_History
    internal static readonly Guid IidNotifier = new("75927b93-03f3-41ec-91d3-6e5bac1b38e7");          // 6 Show, 8 get_Setting
    internal static readonly Guid IidNotificationFactory = new("04124b20-82c6-4229-b109-fd9ed4662b53"); // 6 CreateToastNotification
    internal static readonly Guid IidNotification = new("997e2675-059e-4e60-8b06-1760917c8b80");    // 11 add_Activated, 12 remove_Activated
    internal static readonly Guid IidNotification2 = new("9dfb9fd1-143a-490e-90bf-b9fba7132de7");   // 6 put_Tag, 7 get_Tag, 8 put_Group, 9 get_Group
    internal static readonly Guid IidHistory = new("5caddc63-01d3-4c97-986f-0533483fee14");         // 8 RemoveGroupedTagWithId, 12 ClearWithId
    internal static readonly Guid IidActivatedEventArgs = new("e3bf92f3-c197-436f-8265-0625824f8dac"); // 6 get_Arguments
    internal static readonly Guid IidXmlDocument = new("f7f3a506-1e87-42d6-bcfb-b8c809fa5494");
    internal static readonly Guid IidXmlDocumentIO = new("6cd0e74e-ee65-4489-9ebf-ca43e87ba637");  // 6 LoadXml

    private static readonly StrategyBasedComWrappers Wrappers = new();

    private readonly string _appId;
    private readonly Dictionary<string, Shown> _shown = new(StringComparer.Ordinal);
    private nint _notifier;
    private bool _disposed;

    /// <param name="appId">The AppUserModelID a Start menu shortcut carries (Velopack's).</param>
    public WinRtToastPlatform(string appId)
    {
        ArgumentException.ThrowIfNullOrEmpty(appId);
        _appId = appId;
    }

    public ToastSetting ReadSetting()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        nint notifier = Notifier();
        int value;
        Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(notifier, 8))(notifier, &value), "IToastNotifier.get_Setting");
        return Enum.IsDefined((ToastSetting)value) ? (ToastSetting)value : ToastSetting.Unknown;
    }

    public void Show(string xml, string tag, string group, Action<string> activated)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentException.ThrowIfNullOrEmpty(tag);
        ArgumentException.ThrowIfNullOrEmpty(group);
        ArgumentNullException.ThrowIfNull(activated);
        ObjectDisposedException.ThrowIf(_disposed, this);
        nint notifier = Notifier();
        Shown shown = Create(xml, tag, group, activated);
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(notifier, 6))(notifier, shown.Notification), "IToastNotifier.Show");
        }
        catch
        {
            Forget(shown);
            throw;
        }

        string key = Key(tag, group);
        if (_shown.Remove(key, out Shown? previous))
        {
            Forget(previous); // the same item shown again replaces its toast (same tag and group)
        }

        _shown[key] = shown;
    }

    public void Remove(string tag, string group)
    {
        ArgumentException.ThrowIfNullOrEmpty(tag);
        ArgumentException.ThrowIfNullOrEmpty(group);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_shown.Remove(Key(tag, group), out Shown? shown))
        {
            Forget(shown);
        }

        nint history = History();
        try
        {
            using var tagString = new HString(tag);
            using var groupString = new HString(group);
            using var appId = new HString(_appId);
            Check(
                ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int>)Slot(history, 8))(history, tagString.Handle, groupString.Handle, appId.Handle),
                "IToastNotificationHistory.RemoveGroupedTagWithId");
        }
        finally
        {
            Marshal.Release(history);
        }
    }

    public void RemoveAll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ForgetAll();
        nint history = History();
        try
        {
            using var appId = new HString(_appId);
            Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(history, 12))(history, appId.Handle), "IToastNotificationHistory.ClearWithId");
        }
        finally
        {
            Marshal.Release(history);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ForgetAll();
        if (_notifier != 0)
        {
            Marshal.Release(_notifier);
            _notifier = 0;
        }
    }

    /// <summary>
    /// Builds a toast object from <paramref name="xml"/> with its tag, group and click handler, without showing it. Separate from
    /// <see cref="Show"/> so a test can check the WinRT calls up to the point where a toast would appear, and show nothing.
    /// </summary>
    internal static Shown Create(string xml, string tag, string group, Action<string> activated)
    {
        nint document = 0;
        nint notification = 0;
        nint notification2 = 0;
        nint handler = 0;
        try
        {
            document = LoadXml(xml);
            nint factory = Factory(NotificationClass, IidNotificationFactory, "ToastNotification factory");
            try
            {
                nint created;
                Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(factory, 6))(factory, document, &created), "CreateToastNotification");
                notification = created;
            }
            finally
            {
                Marshal.Release(factory);
            }

            notification2 = QueryInterface(notification, IidNotification2, "IToastNotification2");
            using (var tagString = new HString(tag))
            {
                Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(notification2, 6))(notification2, tagString.Handle), "IToastNotification2.put_Tag");
            }

            using (var groupString = new HString(group))
            {
                Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(notification2, 8))(notification2, groupString.Handle), "IToastNotification2.put_Group");
            }

            handler = CreateHandler(activated);
            long token;
            Check(((delegate* unmanaged[Stdcall]<nint, nint, long*, int>)Slot(notification, 11))(notification, handler, &token), "IToastNotification.add_Activated");
            var shown = new Shown(notification, token, handler);
            notification = 0; // owned by the record now
            handler = 0;
            return shown;
        }
        finally
        {
            ReleaseIfSet(notification2);
            ReleaseIfSet(notification);
            ReleaseIfSet(handler);
            ReleaseIfSet(document);
        }
    }

    /// <summary>Reads back a toast's tag (a test checks the WinRT calls without showing anything).</summary>
    internal static string ReadTag(Shown shown)
    {
        nint notification2 = QueryInterface(shown.Notification, IidNotification2, "IToastNotification2");
        try
        {
            nint value;
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(notification2, 7))(notification2, &value), "IToastNotification2.get_Tag");
            return TakeString(value);
        }
        finally
        {
            Marshal.Release(notification2);
        }
    }

    /// <summary>Calls the click handler the way Windows would, with a <c>ToastActivatedEventArgs</c>-shaped object or none (tests).</summary>
    internal static int InvokeHandler(Shown shown, nint args) =>
        ((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)Slot(shown.Handler, 3))(shown.Handler, shown.Notification, args);

    /// <summary>Unregisters the click handler and releases the toast object.</summary>
    internal static void Forget(Shown shown)
    {
        // A failed unregistration is harmless: the toast object goes with its last reference.
        _ = ((delegate* unmanaged[Stdcall]<nint, long, int>)Slot(shown.Notification, 12))(shown.Notification, shown.Token);
        Marshal.Release(shown.Notification);
        Marshal.Release(shown.Handler);
    }

    private void ForgetAll()
    {
        foreach (Shown shown in _shown.Values)
        {
            Forget(shown);
        }

        _shown.Clear();
    }

    private nint Notifier()
    {
        if (_notifier != 0)
        {
            return _notifier;
        }

        nint statics = Factory(ManagerClass, IidManagerStatics, "ToastNotificationManager statics");
        try
        {
            using var appId = new HString(_appId);
            nint notifier;
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(statics, 7))(statics, appId.Handle, &notifier), "CreateToastNotifierWithId");
            _notifier = notifier;
            return notifier;
        }
        finally
        {
            Marshal.Release(statics);
        }
    }

    private static nint History()
    {
        nint statics2 = Factory(ManagerClass, IidManagerStatics2, "ToastNotificationManager statics 2");
        try
        {
            nint history;
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(statics2, 6))(statics2, &history), "ToastNotificationManager.get_History");
            return history;
        }
        finally
        {
            Marshal.Release(statics2);
        }
    }

    private static nint LoadXml(string xml)
    {
        nint inspectable = 0;
        nint io = 0;
        try
        {
            using (var className = new HString(XmlDocumentClass))
            {
                Check(RoActivateInstance(className.Handle, out inspectable), "RoActivateInstance(XmlDocument)");
            }

            io = QueryInterface(inspectable, IidXmlDocumentIO, "IXmlDocumentIO");
            using (var text = new HString(xml))
            {
                Check(((delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(io, 6))(io, text.Handle), "IXmlDocumentIO.LoadXml");
            }

            return QueryInterface(inspectable, IidXmlDocument, "IXmlDocument");
        }
        finally
        {
            ReleaseIfSet(io);
            ReleaseIfSet(inspectable);
        }
    }

    private static nint CreateHandler(Action<string> activated)
    {
        var handler = new ToastActivatedHandler(activated);
        nint unknown = Wrappers.GetOrCreateComInterfaceForObject(handler, CreateComInterfaceFlags.None);
        try
        {
            return QueryInterface(unknown, ToastActivatedHandler.Iid, "the Activated handler");
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    /// <summary>The launch argument of a click: <c>IToastActivatedEventArgs.Arguments</c>, or empty when <paramref name="args"/>
    /// is not one.</summary>
    internal static string ReadArguments(nint args)
    {
        if (args == 0)
        {
            return string.Empty;
        }

        Guid iid = IidActivatedEventArgs;
        if (Marshal.QueryInterface(args, in iid, out nint activatedArgs) < 0 || activatedArgs == 0)
        {
            return string.Empty;
        }

        try
        {
            nint value;
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(activatedArgs, 6))(activatedArgs, &value), "IToastActivatedEventArgs.get_Arguments");
            return TakeString(value);
        }
        finally
        {
            Marshal.Release(activatedArgs);
        }
    }

    private static nint Factory(string className, Guid iid, string what)
    {
        using var name = new HString(className);
        Check(RoGetActivationFactory(name.Handle, in iid, out nint factory), what);
        return factory != 0 ? factory : throw new ToastPlatformException(what, ENoInterface);
    }

    private static nint QueryInterface(nint instance, Guid iid, string what)
    {
        int hr = Marshal.QueryInterface(instance, in iid, out nint result);
        if (hr < 0 || result == 0)
        {
            throw new ToastPlatformException(what, hr < 0 ? hr : ENoInterface);
        }

        return result;
    }

    /// <summary>The string of an HSTRING the caller owns, which is deleted.</summary>
    private static string TakeString(nint hstring)
    {
        if (hstring == 0)
        {
            return string.Empty;
        }

        try
        {
            char* buffer = WindowsGetStringRawBuffer(hstring, out uint length);
            return buffer is null ? string.Empty : new string(buffer, 0, checked((int)length));
        }
        finally
        {
            _ = WindowsDeleteString(hstring);
        }
    }

    private static nint Slot(nint instance, int index) => (*(nint**)instance)[index];

    private static void Check(int hresult, string step)
    {
        if (hresult < 0)
        {
            throw new ToastPlatformException(step, hresult);
        }
    }

    private static void ReleaseIfSet(nint instance)
    {
        if (instance != 0)
        {
            Marshal.Release(instance);
        }
    }

    private static string Key(string tag, string group) => group + "\n" + tag;

    /// <summary>A toast object Folio holds (one reference), its click registration and the handler (one reference).</summary>
    internal sealed record Shown(nint Notification, long Token, nint Handler);

    /// <summary>An HSTRING that is deleted on dispose.</summary>
    private readonly struct HString : IDisposable
    {
        public HString(string value)
        {
            int hr = WindowsCreateString(value, (uint)value.Length, out nint handle);
            if (hr < 0)
            {
                throw new ToastPlatformException("WindowsCreateString", hr);
            }

            Handle = handle;
        }

        public nint Handle { get; }

        public void Dispose()
        {
            if (Handle != 0)
            {
                _ = WindowsDeleteString(Handle);
            }
        }
    }

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string sourceString, uint length, out nint hstring);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    private static partial char* WindowsGetStringRawBuffer(nint hstring, out uint length);

    [LibraryImport("combase.dll")]
    private static partial int RoActivateInstance(nint activatableClassId, out nint instance);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint activatableClassId, in Guid iid, out nint factory);
}

/// <summary><c>TypedEventHandler&lt;ToastNotification, IInspectable&gt;</c> (windows.ui.notifications.h): a WinRT delegate is an
/// IUnknown with one method, <c>Invoke</c>.</summary>
[GeneratedComInterface]
[Guid("ab54de2d-97d9-5528-b6ad-105afe156530")]
internal partial interface IToastActivatedEventHandler
{
    [PreserveSig]
    int Invoke(nint sender, nint args);
}

/// <summary><c>IAgileObject</c> (objidlbase.h): marks the handler as callable from any thread, so Windows calls it directly instead
/// of marshalling the click into the UI thread's apartment (the handler only hands the text on).</summary>
[GeneratedComInterface]
[Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90")]
internal partial interface IAgileObject
{
}

/// <summary>The toast's click handler: reads the launch argument and hands it on. Never throws across COM.</summary>
[GeneratedComClass]
internal sealed partial class ToastActivatedHandler(Action<string> activated) : IToastActivatedEventHandler, IAgileObject
{
    /// <summary>The handler interface's IID.</summary>
    public static readonly Guid Iid = new("ab54de2d-97d9-5528-b6ad-105afe156530");

    public int Invoke(nint sender, nint args)
    {
        try
        {
            activated(WinRtToastPlatform.ReadArguments(args));
        }
        catch (Exception)
        {
            // Nothing may be thrown into Windows' notification code; the presenter logs what it can.
        }

        return 0;
    }
}
