using System.Text.Json;
using Folio.Core.Secrets;

namespace Folio.Core.Issues.Eponine;

/// <summary>
/// A server and the key it gave Folio (ADR 0882). They are kept together, and never in the settings: a program that may edit the
/// settings must not be able to send the key to a server of its choice.
/// </summary>
public sealed class EponineConnection
{
    internal const string SecretName = "eponine";
    private const int MaxKeyLength = 1000;

    public EponineConnection(Uri server, string key)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (!EponineAddress.IsAllowed(server))
        {
            throw new ArgumentException("Not an address a key may be sent to.", nameof(server));
        }

        if (!IsKey(key))
        {
            throw new ArgumentException("Not a key.", nameof(key));
        }

        Server = server;
        Key = key;
    }

    public Uri Server { get; }

    internal string Key { get; }

    /// <summary>The server only.</summary>
    public override string ToString() => EponineAddress.Show(Server);

    /// <summary>The connection that was kept, or null.</summary>
    public static EponineConnection? Load(ISecretStore secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        if (secrets.Read(SecretName) is not { } bytes)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes);
            return EponineAddress.TryParse(document.RootElement.GetProperty("server").GetString(), out Uri? server, out _)
                && document.RootElement.GetProperty("key").GetString() is { } key && IsKey(key)
                    ? new EponineConnection(server, key)
                    : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
        finally
        {
            Array.Clear(bytes);
        }
    }

    /// <exception cref="IOException">It could not be kept.</exception>
    public void Save(ISecretStore secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("server", Server.AbsoluteUri);
            writer.WriteString("key", Key);
            writer.WriteEndObject();
        }

        secrets.Write(SecretName, stream.ToArray());
    }

    /// <exception cref="IOException">It is still there.</exception>
    public static void Delete(ISecretStore secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);
        secrets.Delete(SecretName);
    }

    // What can stand in a header.
    internal static bool IsKey(string? key) => key is { Length: > 0 and <= MaxKeyLength } && !key.AsSpan().ContainsAnyExceptInRange('!', '~');
}
