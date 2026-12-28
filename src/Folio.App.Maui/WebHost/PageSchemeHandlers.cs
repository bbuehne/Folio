using Folio.Core.Logging;
using System.Globalization;
using Folio.Core.Bridge;
using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Foundation;
using Microsoft.Extensions.Logging;
using WebKit;

namespace Folio.App.Maui.WebHost;

/// <summary>Answers the requests of one scheme off the main thread; a request WebKit gave up is never answered (that would throw).</summary>
internal abstract class SchemeHandler(ILogger log) : NSObject, IWKUrlSchemeHandler
{
    private readonly HashSet<nint> _open = [];

    protected ILogger Log { get; } = log;

    /// <summary>Requests that have no answer yet. Main thread.</summary>
    public int InFlight => _open.Count;

    protected sealed record Answer(int Status, byte[] Body, string ContentType)
    {
        public IReadOnlyList<(string Name, string Value)> MoreHeaders { get; init; } = [];
    }

    protected static Answer Refused(int status) => new(status, [], "text/plain");

    /// <summary>What <paramref name="url"/> gets. Any thread.</summary>
    protected abstract Answer Load(string url);

    public async void StartUrlSchemeTask(WKWebView webView, IWKUrlSchemeTask urlSchemeTask)
    {
        NSUrl url = urlSchemeTask.Request.Url;
        string address = url.AbsoluteString ?? string.Empty;
        bool get = urlSchemeTask.Request.HttpMethod is "GET";
        nint key = urlSchemeTask.Handle;
        _open.Add(key);
        Answer answer;
        try
        {
            answer = get ? await Task.Run(() => Load(address)).ConfigureAwait(true) : Refused(405);
        }
        catch (Exception ex)
        {
            Log.LogWarning(ex, "A page request could not be answered");
            answer = Refused(500);
        }

        if (!_open.Remove(key)) return;
        using var headers = new NSMutableDictionary
        {
            [(NSString)"Content-Type"] = (NSString)answer.ContentType,
            [(NSString)"Content-Length"] = (NSString)answer.Body.Length.ToString(CultureInfo.InvariantCulture),
            [(NSString)"Cache-Control"] = (NSString)"no-store",
            [(NSString)"X-Content-Type-Options"] = (NSString)"nosniff",
        };
        foreach ((string name, string value) in answer.MoreHeaders) headers[(NSString)name] = (NSString)value;
        using var response = new NSHttpUrlResponse(url, answer.Status, "HTTP/1.1", headers);
        urlSchemeTask.DidReceiveResponse(response);
        if (answer.Body.Length > 0) urlSchemeTask.DidReceiveData(NSData.FromArray(answer.Body));
        urlSchemeTask.DidFinish();
    }

    public void StopUrlSchemeTask(WKWebView webView, IWKUrlSchemeTask urlSchemeTask) => _open.Remove(urlSchemeTask.Handle);
}

/// <summary>Folio's own pages at <c>folio-app://app</c>, read from the app bundle.</summary>
internal sealed class AppPageHandler(string webRoot, ILogger log) : SchemeHandler(log)
{
    private readonly string _root = Path.GetFullPath(webRoot) + Path.DirectorySeparatorChar;

    protected override Answer Load(string url)
    {
        if (!AppPageAddress.IsApp(url)) return Refused(403);
        string path = Uri.UnescapeDataString(new Uri(url).AbsolutePath.TrimStart('/'));
        string full = Path.GetFullPath(Path.Combine(_root, path));
        if (full.StartsWith(_root, StringComparison.Ordinal) && NSData.FromFile(full) is { } file) return new(200, file.ToArray(), TypeOf(full));
        Log.LogWarning("The page asked for a file that is not part of Folio: {PathHash}", LogPrivacy.HashPath(path));
        return Refused(404);
    }

    private static string TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" => "application/json",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".wasm" => "application/wasm",
        _ => "application/octet-stream",
    };
}

/// <summary>
/// The pictures in the document's folder, read-only (ADR 0233), at <c>folio-doc://doc-&lt;hash&gt;.folio.invalid</c>: the address
/// Windows serves over https, which WebKit does not let an app answer. The checks are Core's own.
/// </summary>
internal sealed class DocumentPictureHandler(Func<PreviewContentPolicy> policy, ILogger log) : SchemeHandler(log)
{
    public const string Scheme = "folio-doc";

    protected override Answer Load(string url)
    {
        if (policy() is not { Folder: { } folder, HostName: { } host } || !url.StartsWith(Scheme + "://", StringComparison.Ordinal)) return Refused(403);
        DocumentFileContent file = DocumentFolderFiles.Load(folder, host, string.Concat("https", url.AsSpan(Scheme.Length)));
        if (file is { Bytes: { } bytes, ContentType: { } type }) return new(200, bytes, type);
        Log.LogInformation("A picture was not served: {Reason}", file.Reason);
        return Refused(404);
    }
}

/// <summary>The one address Folio's pages have in a WKWebView.</summary>
internal static class AppPageAddress
{
    public const string Origin = OriginValidator.WebKitAppScheme + "://" + OriginValidator.WebKitAppHost;

    public static string Editor(string buildId) => $"{Origin}/editor.html?build={Uri.EscapeDataString(buildId)}";

    public static bool IsApp(string? url) =>
        url is not null && url.StartsWith(Origin + "/", StringComparison.Ordinal);
}
