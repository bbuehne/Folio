using System.Buffers;
using System.Text;
using System.Text.Json;
using Folio.Core.Ipc;

namespace Folio.Core.OpenRequests;

/// <summary>
/// A connector's request to open a project file (ADR 0881), in the form it was sent: checked for form only, nothing was looked up on the
/// disk. All of it is untrusted: <see cref="Client"/> is only the name the connector gives itself.
/// </summary>
/// <param name="Client">The connector's own name for itself; display text.</param>
/// <param name="ProjectPath">The project's folder: a full local path, normalized by <see cref="DisplayPaths"/>.</param>
/// <param name="RelativePath">The file inside it, with <c>/</c> between names; no empty name, <c>.</c> or <c>..</c>.</param>
/// <param name="Line">The 1-based line to show, or null.</param>
public sealed record ProjectFileRequest(string Client, string ProjectPath, string RelativePath, int? Line);

/// <summary>Why Folio did not take a request (ADR 0881 section 2). Never says anything about files.</summary>
public enum OpenFileRefusal
{
    /// <summary>The request breaks a rule of the format.</summary>
    Invalid,

    /// <summary>No Folio with a window runs for this user at this elevation.</summary>
    NotRunning,

    /// <summary>The switch in Settings is off, or the running Folio is older than the command.</summary>
    Off,

    /// <summary>Too soon after another request, a question is open, or the quiet time after a No.</summary>
    Busy,
}

/// <summary>
/// The one-line JSON format of <c>folio --ask-open</c> (ADR 0881 sections 1 and 2). Reading is strict: unknown, duplicate, missing and
/// wrongly typed fields make the whole request invalid. Nothing here touches the disk.
/// </summary>
public static class OpenFileRequestFormat
{
    public const int Version = 1;
    public const string RequestType = "file.askOpen";
    public const string AskedType = "file.asked";
    public const string RefusedType = "file.refused";

    /// <summary>The longest request line in UTF-8 bytes, without its line break.</summary>
    public const int MaxLineBytes = 16 * 1024;

    public const int MaxClientLength = 40;
    public const int MaxPathLength = 1024;

    /// <summary>Reads one request line. Null when it breaks a rule.</summary>
    public static ProjectFileRequest? TryParse(ReadOnlyMemory<byte> line)
    {
        if (line.Length > MaxLineBytes)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 2 });
            return document.RootElement.ValueKind == JsonValueKind.Object ? Read(document.RootElement) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a string with a broken escape cannot be read as text.
            return null;
        }
    }

    /// <summary>
    /// The request with these values, or null when one breaks a rule. Folio checks again what arrives on its pipe with the same method,
    /// because any program of the user can write there.
    /// </summary>
    public static ProjectFileRequest? TryCreate(string? client, string? project, string? path, int? line)
    {
        if (!IsPlainText(client, MaxClientLength) || !IsPlainText(project, MaxPathLength) || !IsPlainText(path, MaxPathLength)
            || line is < 1 or > DisplayProtocol.MaxLine)
        {
            return null;
        }

        if (!DisplayPaths.TryNormalize(project, out string? projectPath, out _) || !IsRelativePath(path!))
        {
            return null;
        }

        // The joined path must pass the same rule: reserved device names, wildcards and the like.
        string joined = Path.Join(projectPath, path!.Replace('/', Path.DirectorySeparatorChar));
        return DisplayPaths.TryNormalize(joined, out _, out _) ? new ProjectFileRequest(client!, projectPath!, path, line) : null;
    }

    /// <summary>The answer line, without its line break. A null <paramref name="refusal"/> is <c>file.asked</c>.</summary>
    public static byte[] WriteAnswer(OpenFileRefusal? refusal)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", refusal is null ? AskedType : RefusedType);
            writer.WriteNumber("protocol", Version);
            if (refusal is { } reason)
            {
                writer.WriteString("code", CodeOf(reason));
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>The refusal's word in the answer.</summary>
    public static string CodeOf(OpenFileRefusal refusal) => refusal switch
    {
        OpenFileRefusal.Invalid => "invalid",
        OpenFileRefusal.NotRunning => "notRunning",
        OpenFileRefusal.Off => "off",
        OpenFileRefusal.Busy => "busy",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
    };

    /// <summary>The refusal a word stands for, or null for an unknown word.</summary>
    public static OpenFileRefusal? RefusalOf(string? code) => code switch
    {
        "invalid" => OpenFileRefusal.Invalid,
        "notRunning" => OpenFileRefusal.NotRunning,
        "off" => OpenFileRefusal.Off,
        "busy" => OpenFileRefusal.Busy,
        _ => null,
    };

    private static ProjectFileRequest? Read(JsonElement root)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? type = null, client = null, project = null, path = null;
        int? protocol = null, line = null;
        foreach (JsonProperty field in root.EnumerateObject())
        {
            if (!seen.Add(field.Name))
            {
                return null;
            }

            bool isRead = field.Name switch
            {
                "type" => TryText(field.Value, out type),
                "protocol" => TryNumber(field.Value, out protocol),
                "client" => TryText(field.Value, out client),
                "project" => TryText(field.Value, out project),
                "path" => TryText(field.Value, out path),
                "line" => TryNumber(field.Value, out line),
                _ => false,
            };
            if (!isRead)
            {
                return null;
            }
        }

        return type == RequestType && protocol == Version ? TryCreate(client, project, path, line) : null;
    }

    private static bool TryText(JsonElement value, out string? text)
    {
        text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        return text is not null;
    }

    private static bool TryNumber(JsonElement value, out int? number)
    {
        number = value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int parsed) ? parsed : null;
        return number is not null;
    }

    private static bool IsRelativePath(string path)
    {
        if (path.Contains('\\', StringComparison.Ordinal) || path.Contains(':', StringComparison.Ordinal))
        {
            return false;
        }

        // A leading, trailing or doubled '/' gives an empty name. Windows drops a dot or space at the end of a name, so such a name
        // would mean another file than the one shown; "." and ".." end in a dot too.
        foreach (string name in path.Split('/'))
        {
            if (name.Length == 0 || name[^1] is '.' or ' ')
            {
                return false;
            }
        }

        return true;
    }

    // Not blank, not too long, and no character that could make the shown text read differently from what it is.
    private static bool IsPlainText(string? text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > maxLength)
        {
            return false;
        }

        ReadOnlySpan<char> rest = text;
        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out Rune rune, out int used) != OperationStatus.Done || IsMisleading(rune))
            {
                return false;
            }

            rest = rest[used..];
        }

        return true;
    }

    // Control characters, line and paragraph separators, and the marks, embeddings, overrides and isolates that change text direction.
    private static bool IsMisleading(Rune rune) =>
        Rune.IsControl(rune) || rune.Value is 0x061C or 0x200E or 0x200F or (>= 0x2028 and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
