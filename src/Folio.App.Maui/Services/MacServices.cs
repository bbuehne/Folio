using Folio.Core.Export;
using Folio.Core.Logging;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;
using IClipboard = Folio.ViewModels.Shell.IClipboard;
using SettingsThemeMode = Folio.Core.Settings.ThemeMode;

namespace Folio.App.Maui.Services;

/// <summary>The main thread. Posted actions run in order.</summary>
internal sealed class MacUiDispatcher : IUiDispatcher
{
    public bool CheckAccess() => NSThread.IsMain;

    public void Post(Action action) => CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(action);

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Run()
        {
            try
            {
                action();
                done.TrySetResult();
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        }

        if (CheckAccess()) Run();
        else Post(Run);
        return done.Task;
    }
}

/// <summary>The Mac pasteboard.</summary>
internal sealed class MacClipboard : IClipboard
{
    private const string Png = "public.png";
    private const string Html = "public.html";
    private const string Rtf = "public.rtf";
    private const string PlainText = "public.utf8-plain-text";

    public Task SetTextAsync(string text) => OnMain(() =>
    {
        UIPasteboard.General.String = text;
        return true;
    });

    public Task SetRichTextAsync(ClipboardRichText content) => OnMain(() =>
    {
        var item = new NSMutableDictionary
        {
            [(NSString)PlainText] = NSData.FromString(content.Text, NSStringEncoding.UTF8),
            [(NSString)Html] = NSData.FromString(HtmlOf(content.CfHtml), NSStringEncoding.UTF8),
        };
        if (content.Rtf is { } rtf) item[(NSString)Rtf] = NSData.FromString(rtf, NSStringEncoding.UTF8);
        UIPasteboard.General.Items = [item];
        return true;
    });

    public Task<string?> GetTextAsync() => OnMain(() => UIPasteboard.General.String);

    public Task<ClipboardImage?> GetImageAsync() => OnMain(() =>
    {
        if (UIPasteboard.General.DataForPasteboardType(Png) is { Length: > 0 } png) return new ClipboardImage(png.ToArray(), ".png");
        // Other image types (TIFF from a screenshot tool) are written as PNG.
        return UIPasteboard.General.HasImages && UIPasteboard.General.Image?.AsPNG() is { } made ? new ClipboardImage(made.ToArray(), ".png") : null;
    });

    /// <summary>The page inside the Windows block Core builds; the Mac takes the HTML without that block's header.</summary>
    private static string HtmlOf(byte[] cfHtml)
    {
        CfHtmlDocument block = CfHtml.Parse(cfHtml);
        return block.Html ?? block.Fragment;
    }

    private static Task<T> OnMain<T>(Func<T> read) => MainThread.IsMainThread ? Task.FromResult(read()) : MainThread.InvokeOnMainThreadAsync(read);
}

/// <summary>Light or dark: the theme setting, or the system's appearance when the setting says to follow it.</summary>
internal sealed class MacThemeService : IThemeService, IDisposable
{
    private readonly Application _application;
    private readonly SettingsStore _settings;
    private readonly IUiDispatcher _dispatcher;

    public MacThemeService(Application application, SettingsStore settings, IUiDispatcher dispatcher)
    {
        _application = application;
        _settings = settings;
        _dispatcher = dispatcher;
        Current = Resolve();
        Apply();
        _application.RequestedThemeChanged += OnSystemChanged;
        _settings.Changed += OnSettingsChanged;
    }

    public ThemeVariant Current { get; private set; }

    public event EventHandler<ThemeVariant>? Changed;

    public static bool ReduceMotion => UIAccessibility.IsReduceMotionEnabled;

    public void Dispose()
    {
        _application.RequestedThemeChanged -= OnSystemChanged;
        _settings.Changed -= OnSettingsChanged;
    }

    private ThemeVariant Resolve() => _settings.Current.Theme switch
    {
        SettingsThemeMode.Light => ThemeVariant.Light,
        SettingsThemeMode.Dark => ThemeVariant.Dark,
        _ => _application.PlatformAppTheme == AppTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light,
    };

    private void Apply()
    {
        (_application.UserAppTheme, bool? dark) = _settings.Current.Theme switch
        {
            SettingsThemeMode.Light => (AppTheme.Light, false),
            SettingsThemeMode.Dark => (AppTheme.Dark, true),
            _ => (AppTheme.Unspecified, (bool?)null),
        };
        MacAppKit.SetAppearance(dark);
    }

    private void OnSystemChanged(object? sender, AppThemeChangedEventArgs e) => _dispatcher.Post(Reevaluate);

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.OldSettings.Theme != e.NewSettings.Theme) _dispatcher.Post(Reevaluate);
    }

    private void Reevaluate()
    {
        Apply();
        ThemeVariant now = Resolve();
        if (now == Current) return;
        Current = now;
        Changed?.Invoke(this, now);
    }
}

/// <summary>Opens web and mail links in the system's browser and mail program, nothing else.</summary>
internal sealed class MacExternalLauncher(ILogger log) : IExternalLauncher
{
    public bool TryOpen(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        bool web = uri.IsAbsoluteUri && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0 && uri.UserInfo.Length == 0;
        if (!web && !(uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeMailto))
        {
            log.LogWarning("Refused to open {Uri}: only http, https and mailto links are opened", LogPrivacy.SiteOf(uri));
            return false;
        }

        if (NSUrl.FromString(uri.AbsoluteUri) is not { } url) return false;
        UIApplication.SharedApplication.OpenUrl(url, new UIApplicationOpenUrlOptions(), opened =>
        {
            if (!opened) log.LogWarning("The Mac could not open {Uri}", LogPrivacy.SiteOf(uri));
        });
        return true;
    }
}
