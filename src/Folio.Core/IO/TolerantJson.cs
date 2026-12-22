using System.Text.Json;
using System.Text.Json.Nodes;

namespace Folio.Core.IO;

/// <summary>
/// Reads JSON files a person can edit, or that may be damaged (settings, recent list, tab colors, session, window placements) into a tree.
/// </summary>
/// <remarks>
/// <see cref="JsonNode"/> reads lazily: a key written twice, or text that is not valid Unicode (<c>"\ud800"</c>), parses, and then
/// throws <see cref="ArgumentException"/> or <see cref="InvalidOperationException"/> from whichever line happens to look at it first.
/// Here such a file is refused at once, so callers have one failure to handle, <see cref="JsonException"/>, and a tree they were given
/// cannot fail later (folio-yzu.2, ADR 0052).
/// </remarks>
internal static class TolerantJson
{
    /// <summary>Comments, trailing commas and a byte order mark are accepted; duplicate keys are not. Nesting stops at the default 64 levels.</summary>
    private static readonly JsonDocumentOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
    };

    /// <summary>The tree of <paramref name="utf8"/> (null for the JSON literal <c>null</c>), fully checked.</summary>
    /// <exception cref="JsonException">The content is not usable JSON, for any reason.</exception>
    public static JsonNode? Parse(ReadOnlySpan<byte> utf8)
    {
        ReadOnlySpan<byte> bom = [0xEF, 0xBB, 0xBF];
        if (utf8.StartsWith(bom))
        {
            utf8 = utf8[bom.Length..];
        }

        try
        {
            JsonNode? root = JsonNode.Parse(utf8, nodeOptions: null, Options);
            Visit(root);
            return root;
        }
        catch (Exception ex) when (ex is not JsonException && IsMalformed(ex))
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    /// <summary>
    /// True for what the JSON readers throw for content that is not usable: <see cref="JsonException"/>, and what they throw while a key or
    /// text is read that is not valid Unicode. For readers that use <see cref="JsonDocument"/> and skip the damaged part (folio-yzu.4).
    /// </summary>
    public static bool IsMalformed(Exception ex) => ex is JsonException or ArgumentException or InvalidOperationException or FormatException;

    /// <summary>Reads every key and string once. The recursion is as deep as the parser allows (64).</summary>
    private static void Visit(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject map:
                foreach (KeyValuePair<string, JsonNode?> property in map)
                {
                    Visit(property.Value);
                }

                break;
            case JsonArray list:
                foreach (JsonNode? item in list)
                {
                    Visit(item);
                }

                break;
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                _ = value.GetValue<string>();
                break;
        }
    }
}
