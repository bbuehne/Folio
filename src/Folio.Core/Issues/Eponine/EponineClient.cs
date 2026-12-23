using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;

namespace Folio.Core.Issues.Eponine;

/// <summary>Why a request to the server failed.</summary>
public enum EponineProblem
{
    /// <summary>No answer.</summary>
    Unreachable,

    /// <summary>The key was refused.</summary>
    KeyRefused,

    /// <summary>An answer Folio cannot use.</summary>
    BadAnswer,
}

/// <summary>A failed request. The message is for the person and never holds the key.</summary>
public sealed class EponineException(EponineProblem problem, string message, Exception? inner = null) : Exception(message, inner)
{
    public EponineProblem Problem { get; } = problem;
}

/// <summary>A code the person approves in the browser.</summary>
/// <param name="DeviceCode">Folio's half; kept to itself.</param>
/// <param name="UserCode">What the person types.</param>
/// <param name="Page">Where, on the same server.</param>
/// <param name="ExpiresIn">For how long.</param>
/// <param name="Interval">How often to ask whether it was approved.</param>
public sealed record EponineCode(string DeviceCode, string UserCode, Uri Page, TimeSpan ExpiresIn, TimeSpan Interval)
{
    /// <summary>Without the codes.</summary>
    public override string ToString() => nameof(EponineCode);
}

/// <summary>Whether a code was approved.</summary>
public enum EponineApproval
{
    Pending,
    Approved,
    Denied,
    Expired,
}

/// <summary>What the server said about one list.</summary>
/// <param name="IsUnchanged">It is still the one with the tag that was sent.</param>
/// <param name="Content">The list as it came, or null when it is unchanged or gone.</param>
public readonly record struct EponineListAnswer(bool IsUnchanged, byte[]? Content, string? Tag);

/// <summary>
/// Reads issue lists from an Eponine server (ADR 0882) and gets the key for it. Sends the key, the project's id and nothing else about
/// the person's documents. Follows no redirect, keeps no cookie, and speaks only to addresses <see cref="EponineAddress"/> allows.
/// </summary>
public sealed class EponineClient : IDisposable
{
    internal const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>For one whole request.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _http;

    public EponineClient()
        : this(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
    {
    }

    /// <param name="handler">Must follow no redirect and keep no cookie; tests answer with it.</param>
    public EponineClient(HttpMessageHandler handler)
    {
        _http = new HttpClient(handler, disposeHandler: true) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Folio", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public void Dispose() => _http.Dispose();

    /// <summary>Asks for a code for a key that can only read issue lists.</summary>
    /// <exception cref="EponineException">It failed.</exception>
    public async Task<EponineCode> StartAsync(Uri server, CancellationToken cancellationToken = default)
    {
        // The label says no more than this: not the computer's name, not the person's.
        JsonElement answer = await PostAsync(server, "v1/device", """{"label":"Folio","kind":"client","scopes":["lists:read"]}""", cancellationToken).ConfigureAwait(false);
        string? device = Text(answer, "deviceCode");
        string user = IssueText.OneLine(Text(answer, "userCode") ?? string.Empty, 40);
        if (string.IsNullOrEmpty(device) || user.Length == 0 || !Uri.TryCreate(Text(answer, "verificationUri"), UriKind.Absolute, out Uri? page))
        {
            throw NotEponine();
        }

        if (!EponineAddress.IsSameServer(server, page) || page.UserInfo.Length > 0)
        {
            throw new EponineException(EponineProblem.BadAnswer, $"The server says its address is {IssueText.OneLine(page.GetLeftPart(UriPartial.Authority), 200)}. Type that address if it is yours.");
        }

        return new EponineCode(device, user, page, Seconds(answer, "expiresIn", 600, 30, 3600), Seconds(answer, "interval", 5, 1, 60));
    }

    /// <summary>Asks whether the person approved the code; the key comes once, with <see cref="EponineApproval.Approved"/>.</summary>
    /// <exception cref="EponineException">It failed.</exception>
    public async Task<(EponineApproval Approval, EponineConnection? Connection)> CheckAsync(Uri server, EponineCode code, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        JsonElement answer = await PostAsync(server, "v1/device/token", $$"""{"deviceCode":{{JsonSerializer.Serialize(code.DeviceCode, EponineJsonContext.Default.String)}}}""", cancellationToken).ConfigureAwait(false);
        switch (Text(answer, "status"))
        {
            case "pending":
                return (EponineApproval.Pending, null);
            case "denied":
                return (EponineApproval.Denied, null);
            case "expired":
                return (EponineApproval.Expired, null);
            case "approved" when Text(answer, "key") is { } key && EponineConnection.IsKey(key):
                return (EponineApproval.Approved, new EponineConnection(server, key));
            default:
                throw NotEponine();
        }
    }

    /// <summary>The lists the key may read.</summary>
    /// <exception cref="EponineException">It failed.</exception>
    public async Task<IReadOnlyList<EponineListName>> GetNamesAsync(EponineConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        using HttpRequestMessage request = Get(connection, "v1/issue-lists");
        (HttpStatusCode status, byte[] body, _) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        using JsonDocument document = ReadOk(status, body);
        try
        {
            return EponineList.ParseNames(document.RootElement);
        }
        catch (JsonException ex)
        {
            throw NotEponine(ex);
        }
    }

    /// <exception cref="EponineException">It failed.</exception>
    public async Task<EponineListAnswer> GetListAsync(EponineConnection connection, string project, string? tag, CancellationToken cancellationToken)
    {
        if (!EponineList.IsProject(project))
        {
            throw new ArgumentException("Not a project id.", nameof(project));
        }

        using HttpRequestMessage request = Get(connection, "v1/issue-lists/" + Uri.EscapeDataString(project));
        if (tag is not null && EntityTagHeaderValue.TryParse(tag, out EntityTagHeaderValue? known))
        {
            request.Headers.IfNoneMatch.Add(known);
        }

        (HttpStatusCode status, byte[] body, string? newTag) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (status == HttpStatusCode.NotModified && tag is not null)
        {
            return new EponineListAnswer(true, null, tag);
        }

        if (status == HttpStatusCode.NotFound)
        {
            return new EponineListAnswer(false, null, null);
        }

        ReadOk(status, body).Dispose();
        return new EponineListAnswer(false, body, newTag);
    }

    private static HttpRequestMessage Get(EponineConnection connection, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(connection.Server, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Key);
        return request;
    }

    private async Task<JsonElement> PostAsync(Uri server, string path, string json, CancellationToken cancellationToken)
    {
        if (!EponineAddress.IsAllowed(server))
        {
            throw new ArgumentException("Not an address Folio may use.", nameof(server));
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server, path)) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        (HttpStatusCode status, byte[] body, _) = await SendAsync(request, cancellationToken).ConfigureAwait(false);
        using JsonDocument document = ReadOk(status, body);
        return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : throw NotEponine();
    }

    private async Task<(HttpStatusCode Status, byte[] Body, string? Tag)> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);
        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            byte[] body = response.IsSuccessStatusCode ? await ReadAsync(response.Content, limit.Token).ConfigureAwait(false) : [];
            return (response.StatusCode, body, response.Headers.ETag?.ToString());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new EponineException(EponineProblem.Unreachable, "The server did not answer in time.");
        }
        catch (HttpRequestException ex) when (ex.InnerException is AuthenticationException)
        {
            throw new EponineException(EponineProblem.Unreachable, "There is no secure connection to the server: its certificate is not trusted.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException or InvalidDataException)
        {
            throw new EponineException(EponineProblem.Unreachable, "The server cannot be reached.", ex);
        }
    }

    private static async Task<byte[]> ReadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var bytes = new MemoryStream();
        byte[] buffer = new byte[64 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (bytes.Length + read > MaxBytes)
            {
                throw new EponineException(EponineProblem.BadAnswer, "The server's answer is too long.");
            }

            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }

    private static JsonDocument ReadOk(HttpStatusCode status, byte[] body)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new EponineException(EponineProblem.KeyRefused, "The server no longer accepts Folio's key.");
        }

        if (status != HttpStatusCode.OK)
        {
            throw new EponineException(
                EponineProblem.BadAnswer, status == HttpStatusCode.TooManyRequests ? "The server asks Folio to wait." : $"The server answered with error {(int)status}.");
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw NotEponine(ex);
        }
    }

    private static EponineException NotEponine(Exception? inner = null) => new(EponineProblem.BadAnswer, "This does not look like an Eponine server Folio can use.", inner);

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TimeSpan Seconds(JsonElement item, string name, int otherwise, int min, int max) =>
        TimeSpan.FromSeconds(Math.Clamp(item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : otherwise, min, max));
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string))]
internal sealed partial class EponineJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
