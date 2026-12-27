using Folio.Core.Preview;
using Folio.ViewModels.Editor;
using Microsoft.Extensions.Logging;

namespace Folio.App.Maui.WebHost;

/// <summary>One load of the document: its revision and whether its scripts run.</summary>
internal sealed record UserPageLoad(long Revision, bool Scripts);

/// <summary>
/// Answers the isolated HTML view at <c>folio-user://</c>: the document from Folio's text, and the files of its folder, read-only. Which
/// files, and the headers, are the rules of Windows (ADR 0401, 0404).
/// </summary>
internal sealed class UserContentHandler(HtmlPreviewSession session, Func<UserPageLoad> load, ILogger log) : SchemeHandler(log)
{
    protected override Answer Load(string url)
    {
        HtmlViewState state = session.State;
        if (state is not { Host: { } host, Folder: { } folder, DocumentUri: { } document }
            || UserContentWebKit.ToLogical(url) is not { } address
            || UserContentPolicy.ClassifyRequest(address, host, remoteAllowed: false) != UserRequestAction.ServeLocal)
        {
            return Refused(403);
        }

        UserPageLoad page = load();
        if (string.Equals(new Uri(address).AbsolutePath, document.AbsolutePath, StringComparison.Ordinal))
        {
            return Served(session.GetDocumentContent(), "text/html; charset=utf-8", page);
        }

        DocumentFileResult file = UserContentFiles.Resolve(folder, host, address);
        if (!file.IsServed)
        {
            Log.LogInformation("HTML view: a file was not served: {Reason}", file.Problem);
            return Refused(file.Problem == DocumentFileProblem.NotFound ? 404 : 403);
        }

        try
        {
            if (UserContentFiles.Read(file.Path!) is not { } bytes)
            {
                Log.LogInformation("HTML view: a file was not served: it is too large");
                return Refused(403);
            }

            session.NoteServedFile(page.Revision, file.Path!); // watched for changes on disk
            return Served(bytes, file.ContentType!, page);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.LogInformation("HTML view: a file was not served: {Reason}", ex.GetType().Name);
            return Refused(404);
        }
    }

    private static Answer Served(byte[] bytes, string type, UserPageLoad page) => new(200, bytes, type)
    {
        MoreHeaders =
        [
            ("Content-Security-Policy", UserContentPolicy.ContentSecurityPolicy(page.Scripts, remoteReachesHost: false)),
            ("Permissions-Policy", UserContentPolicy.PermissionsPolicy),
            ("Referrer-Policy", "no-referrer"),
            ("X-DNS-Prefetch-Control", "off"),
        ],
    };
}
