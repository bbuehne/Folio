namespace Folio.App.Wpf.Notifications;

/// <summary>Windows' <c>NotificationSetting</c> for Folio's app id (windows.ui.notifications.h), or <see cref="Unknown"/>.</summary>
internal enum ToastSetting
{
    Unknown = -1,
    Enabled = 0,
    DisabledForApplication = 1,
    DisabledForUser = 2,
    DisabledByGroupPolicy = 3,
    DisabledByManifest = 4,
}

/// <summary>
/// Windows' toast calls for one app id, behind an interface so the presenter is tested with a fake and tests never show a real
/// toast (folio-ltg.10). The real one is <see cref="WinRtToastPlatform"/>. Methods are called on the UI thread; the activation
/// callback runs on whatever thread Windows uses. Failures throw <see cref="ToastPlatformException"/>.
/// </summary>
internal interface IToastPlatform : IDisposable
{
    /// <summary>Whether Windows shows toasts for the app id now.</summary>
    ToastSetting ReadSetting();

    /// <summary>Shows a toast built from <paramref name="xml"/>, tagged for <see cref="Remove"/>; <paramref name="activated"/>
    /// gets the toast's launch argument when the person clicks it (while this process runs).</summary>
    void Show(string xml, string tag, string group, Action<string> activated);

    /// <summary>Takes back the toast with <paramref name="tag"/> in <paramref name="group"/> (from the screen and the notification
    /// centre) and forgets its click handler. Nothing happens when it is gone already.</summary>
    void Remove(string tag, string group);

    /// <summary>Takes back every toast of the app id and forgets every click handler (Folio is closing).</summary>
    void RemoveAll();
}

/// <summary>A toast call failed (the step and its HRESULT).</summary>
internal sealed class ToastPlatformException : Exception
{
    public ToastPlatformException()
    {
    }

    public ToastPlatformException(string message)
        : base(message)
    {
    }

    public ToastPlatformException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ToastPlatformException(string step, int hresult)
        : base($"{step} failed (HRESULT 0x{hresult:X8})")
    {
        HResult = hresult;
    }
}
