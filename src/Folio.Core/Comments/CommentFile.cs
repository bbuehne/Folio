using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Folio.Core.IO;

namespace Folio.Core.Comments;

/// <summary>
/// The stored form of one document's comments (ADR 0869). Any change to the format, an added field included, needs a new
/// <see cref="CurrentVersion"/>: an older Folio then leaves the file alone instead of dropping what it does not know.
/// </summary>
internal sealed record CommentFile
{
    public const int CurrentVersion = 1;

    // Keeps other scripts readable and small instead of escaping them; the file is never put into a page.
    private static readonly CommentJsonContext Json = new(new JsonSerializerOptions(CommentJsonContext.Default.Options)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    public required int Version { get; init; }

    /// <summary>The document's full path. Its key is the file's name.</summary>
    public required string Path { get; init; }

    public required IReadOnlyList<ReviewComment> Comments { get; init; }

    public static byte[] Serialize(CommentFile file) => JsonSerializer.SerializeToUtf8Bytes(file, Json.CommentFile);

    /// <summary>
    /// Reads a stored file. <see cref="CommentStatus.Done"/> with the comments, <see cref="CommentStatus.NewerVersion"/>, or
    /// <see cref="CommentStatus.Unreadable"/> for anything that is not exactly the format (torn, edited by hand, other fields).
    /// </summary>
    public static (CommentStatus Status, CommentFile? File) Parse(byte[] bytes)
    {
        try
        {
            using (JsonDocument document = JsonDocument.Parse(bytes))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("version", out JsonElement value)
                    || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int version) || version < 1)
                {
                    return (CommentStatus.Unreadable, null);
                }

                if (version > CurrentVersion)
                {
                    return (CommentStatus.NewerVersion, null);
                }
            }

            CommentFile? file = JsonSerializer.Deserialize(bytes, Json.CommentFile);
            return file is not null && IsSound(file) ? (CommentStatus.Done, file) : (CommentStatus.Unreadable, null);
        }
        catch (Exception ex) when (TolerantJson.IsMalformed(ex) || ex is NotSupportedException)
        {
            return (CommentStatus.Unreadable, null);
        }
    }

    /// <summary>True for an id Folio made.</summary>
    public static bool IsId(string? id) => id is { Length: CommentStore.IdLength } && id.All(char.IsAsciiHexDigitLower);

    // What the code relies on. Texts are not checked again: they are shown as plain text whatever they hold.
    private static bool IsSound(CommentFile file)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        return file.Comments.All(c =>
            c is not null && IsId(c.Id) && ids.Add(c.Id) && CommentAnchors.IsValid(c.Anchor)
            && (c.Resolution is null || IsSoundAuthor(c.Resolution.By))
            && c.Replies.All(r => r is not null && IsSoundAuthor(r.Author)));
    }

    private static bool IsSoundAuthor(CommentAuthor author) => author.Kind switch
    {
        CommentAuthorKind.You => author.Name is null,
        CommentAuthorKind.Agent => !string.IsNullOrWhiteSpace(author.Name),
        _ => false,
    };
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    AllowDuplicateProperties = false,
    WriteIndented = true,
    NewLine = "\n",
    MaxDepth = 16)]
[JsonSerializable(typeof(CommentFile))]
internal sealed partial class CommentJsonContext : JsonSerializerContext;
