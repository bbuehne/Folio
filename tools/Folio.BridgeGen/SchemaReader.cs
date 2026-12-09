using System.Text.Json;
using System.Text.RegularExpressions;

namespace Folio.BridgeGen;

/// <summary>A schema construct outside the supported subset, or a malformed schema.</summary>
public sealed class BridgeGenException(string message) : Exception(message);

public enum TypeKind { String, Bool, Double, Long, Json, Named, Array, StringMap, JsonMap }

/// <summary>The C#-relevant shape of one JSON Schema property type.</summary>
public sealed record TypeRef(TypeKind Kind, string? Name = null, TypeRef? Item = null);

/// <summary><paramref name="Const"/> is the raw JSON of a literal-typed property, for example <c>1</c>.</summary>
public sealed record PropertyDef(string JsonName, TypeRef Type, bool Required, string? Description, string? Const);

public sealed record RecordDef(string Name, string? Description, IReadOnlyList<PropertyDef> Properties);

public sealed record EnumDef(string Name, string? Description, IReadOnlyList<string> Values, string? Fallback);

public sealed record ConstantDef(string Name, string? Description, long Value);

public sealed record MessageDef(
    string Type, string Kind, string Direction, string Milestone, long? TimeoutMs, string PayloadType, string? ResultType);

public sealed record SchemaModel(
    IReadOnlyList<RecordDef> Records,
    IReadOnlyList<EnumDef> Enums,
    IReadOnlyList<ConstantDef> Constants,
    IReadOnlyList<MessageDef> Messages);

/// <summary>
/// Reads the subset of JSON Schema that ts-json-schema-generator emits for
/// <c>src/Folio.Web/src/bridge/protocol.ts</c> (ARCHITECTURE 6.8). Anything else is an error,
/// never a guess.
/// </summary>
public static partial class SchemaReader
{
    public const string IntDefinition = "Int";
    public const string ConstantsDefinition = "ProtocolConstants";
    public const string CatalogueDefinition = "ProtocolMap";

    private static readonly HashSet<string> KnownPropertyKeywords =
        ["type", "$ref", "description", "items", "additionalProperties", "const"];

    public static SchemaModel Read(string schemaJson)
    {
        using JsonDocument document = JsonDocument.Parse(schemaJson);
        if (!document.RootElement.TryGetProperty("definitions", out JsonElement definitions) ||
            definitions.ValueKind != JsonValueKind.Object)
        {
            throw new BridgeGenException("Schema has no 'definitions' object.");
        }

        var enums = new List<EnumDef>();
        var records = new List<RecordDef>();
        var constants = new List<ConstantDef>();
        var messages = new List<MessageDef>();
        var definitionKinds = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (JsonProperty definition in definitions.EnumerateObject())
        {
            definitionKinds[definition.Name] = Classify(definition.Name, definition.Value);
        }

        foreach (JsonProperty definition in definitions.EnumerateObject())
        {
            string name = definition.Name;
            JsonElement body = definition.Value;
            switch (definitionKinds[name])
            {
                case "int":
                    break;
                case "enum":
                    enums.Add(ReadEnum(name, body));
                    break;
                case "constants":
                    constants.AddRange(ReadConstants(body));
                    break;
                case "catalogue":
                    messages.AddRange(ReadCatalogue(body, definitionKinds));
                    break;
                default:
                    records.Add(ReadRecord(name, body, definitionKinds));
                    break;
            }
        }

        if (messages.Count == 0)
        {
            throw new BridgeGenException($"Schema has no '{CatalogueDefinition}' definition with messages.");
        }

        return new SchemaModel(records, enums, constants, messages);
    }

    private static string Classify(string name, JsonElement body)
    {
        RequireIdentifier(name, "definition name");
        if (name == IntDefinition)
        {
            if (GetString(body, "type") != "integer" || body.TryGetProperty("properties", out _))
            {
                throw new BridgeGenException("Definition 'Int' must be an 'integer' alias (protocol.ts: @asType integer).");
            }

            return "int";
        }

        if (name == ConstantsDefinition) return "constants";
        if (name == CatalogueDefinition) return "catalogue";

        return GetString(body, "type") switch
        {
            "string" when body.TryGetProperty("enum", out _) || body.TryGetProperty("const", out _) => "enum",
            "object" when body.TryGetProperty("properties", out _) => "record",
            "object" => "record",
            _ => throw new BridgeGenException(
                $"Definition '{name}' is neither an interface nor a string-literal union: {body.GetRawText()}"),
        };
    }

    private static EnumDef ReadEnum(string name, JsonElement body)
    {
        // A one-member union is emitted as "const" instead of "enum".
        IEnumerable<JsonElement> raw = body.TryGetProperty("enum", out JsonElement list)
            ? list.EnumerateArray()
            : [body.GetProperty("const")];
        var values = raw.Select(v =>
            v.ValueKind == JsonValueKind.String
                ? v.GetString()!
                : throw new BridgeGenException($"Enum '{name}' has a non-string value {v.GetRawText()}.")).ToList();
        foreach (string value in values)
        {
            if (!WireValuePattern().IsMatch(value))
            {
                throw new BridgeGenException($"Enum '{name}' value '{value}' must match {WireValuePattern()}.");
            }
        }

        string? fallback = GetString(body, "fallback");
        if (fallback is not null && !values.Contains(fallback))
        {
            throw new BridgeGenException($"Enum '{name}' @fallback '{fallback}' is not one of its values.");
        }

        return new EnumDef(name, GetString(body, "description"), values, fallback);
    }

    private static IEnumerable<ConstantDef> ReadConstants(JsonElement body)
    {
        foreach (JsonProperty property in RequireProperties(ConstantsDefinition, body))
        {
            if (!property.Value.TryGetProperty("const", out JsonElement value) ||
                value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long number))
            {
                throw new BridgeGenException($"Constant '{property.Name}' must be an integer literal type.");
            }

            yield return new ConstantDef(property.Name, GetString(property.Value, "description"), number);
        }
    }

    private static IEnumerable<MessageDef> ReadCatalogue(JsonElement body, Dictionary<string, string> kinds)
    {
        foreach (JsonProperty entry in RequireProperties(CatalogueDefinition, body))
        {
            if (!MessageTypePattern().IsMatch(entry.Name))
            {
                throw new BridgeGenException($"Message type '{entry.Name}' must look like 'domain.action'.");
            }

            var fields = RequireProperties(entry.Name, entry.Value).ToDictionary(p => p.Name, p => p.Value);
            string ConstString(string field) =>
                fields.TryGetValue(field, out JsonElement f) && f.TryGetProperty("const", out JsonElement c) &&
                c.ValueKind == JsonValueKind.String
                    ? c.GetString()!
                    : throw new BridgeGenException($"Message '{entry.Name}' needs a string literal '{field}'.");
            string Ref(string field) =>
                fields.TryGetValue(field, out JsonElement f) && GetRef(f) is { } r && kinds.GetValueOrDefault(r) == "record"
                    ? r
                    : throw new BridgeGenException($"Message '{entry.Name}' field '{field}' must reference an interface.");

            string kind = ConstString("kind");
            long? timeout = null;
            if (fields.TryGetValue("timeoutMs", out JsonElement t))
            {
                timeout = t.TryGetProperty("const", out JsonElement tc) && tc.TryGetInt64(out long ms) && ms > 0
                    ? ms
                    : throw new BridgeGenException($"Message '{entry.Name}' timeoutMs must be a positive integer literal.");
            }

            string? result = null;
            switch (kind)
            {
                case "request":
                    result = Ref("result");
                    break;
                case "event" when fields.ContainsKey("result") || timeout is not null:
                    throw new BridgeGenException($"Event '{entry.Name}' must not have a result or timeoutMs.");
                case "event":
                    break;
                default:
                    throw new BridgeGenException($"Message '{entry.Name}' kind must be 'request' or 'event'.");
            }

            yield return new MessageDef(
                entry.Name, kind, ConstString("direction"), ConstString("milestone"), timeout, Ref("payload"), result);
        }
    }

    private static RecordDef ReadRecord(string name, JsonElement body, Dictionary<string, string> kinds)
    {
        HashSet<string> required = body.TryGetProperty("required", out JsonElement req)
            ? req.EnumerateArray().Select(r => r.GetString()!).ToHashSet(StringComparer.Ordinal)
            : [];
        var properties = new List<PropertyDef>();
        if (body.TryGetProperty("properties", out _))
        {
            foreach (JsonProperty property in RequireProperties(name, body))
            {
                RequireIdentifier(property.Name, $"property '{name}.{property.Name}'");
                string? constValue = property.Value.TryGetProperty("const", out JsonElement c) ? c.GetRawText() : null;
                properties.Add(new PropertyDef(
                    property.Name,
                    ReadType($"{name}.{property.Name}", property.Value, kinds),
                    required.Contains(property.Name),
                    GetString(property.Value, "description"),
                    constValue));
            }
        }

        return new RecordDef(name, GetString(body, "description"), properties);
    }

    private static TypeRef ReadType(string where, JsonElement schema, Dictionary<string, string> kinds)
    {
        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            if (!KnownPropertyKeywords.Contains(keyword.Name))
            {
                throw new BridgeGenException($"'{where}' uses unsupported schema keyword '{keyword.Name}': {schema.GetRawText()}");
            }
        }

        if (GetRef(schema) is { } reference)
        {
            return kinds.GetValueOrDefault(reference) switch
            {
                "int" => new TypeRef(TypeKind.Long),
                "enum" or "record" => new TypeRef(TypeKind.Named, reference),
                null => throw new BridgeGenException($"'{where}' references unknown definition '{reference}'."),
                _ => throw new BridgeGenException($"'{where}' may not reference '{reference}'."),
            };
        }

        string? type = GetString(schema, "type");
        switch (type)
        {
            case null when !schema.TryGetProperty("const", out _):
                return new TypeRef(TypeKind.Json);
            case "string":
                return new TypeRef(TypeKind.String);
            case "boolean":
                return new TypeRef(TypeKind.Bool);
            case "number" when schema.TryGetProperty("const", out JsonElement c) && c.TryGetInt64(out _):
                return new TypeRef(TypeKind.Long);
            case "number":
                return new TypeRef(TypeKind.Double);
            case "array" when schema.TryGetProperty("items", out JsonElement items):
                return new TypeRef(TypeKind.Array, Item: ReadType($"{where}[]", items, kinds));
            case "object" when schema.TryGetProperty("additionalProperties", out JsonElement values):
                if (values.ValueKind == JsonValueKind.Object && GetString(values, "type") == "string" &&
                    values.EnumerateObject().Count() == 1)
                {
                    return new TypeRef(TypeKind.StringMap);
                }

                if (values.ValueKind == JsonValueKind.Object && !values.EnumerateObject().Any())
                {
                    return new TypeRef(TypeKind.JsonMap);
                }

                break;
        }

        throw new BridgeGenException(
            $"'{where}' has an unsupported type (use a named interface or string-literal union): {schema.GetRawText()}");
    }

    private static IEnumerable<JsonProperty> RequireProperties(string where, JsonElement body) =>
        body.TryGetProperty("properties", out JsonElement properties) && properties.ValueKind == JsonValueKind.Object
            ? properties.EnumerateObject()
            : throw new BridgeGenException($"'{where}' must be an object type with properties.");

    private static string? GetRef(JsonElement schema)
    {
        const string prefix = "#/definitions/";
        string? reference = GetString(schema, "$ref");
        if (reference is null) return null;
        return reference.StartsWith(prefix, StringComparison.Ordinal)
            ? reference[prefix.Length..]
            : throw new BridgeGenException($"Unsupported $ref '{reference}'.");
    }

    private static string? GetString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static void RequireIdentifier(string name, string what)
    {
        if (!IdentifierPattern().IsMatch(name))
        {
            throw new BridgeGenException($"The {what} '{name}' must match {IdentifierPattern()}.");
        }
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9]*$")]
    private static partial Regex IdentifierPattern();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex WireValuePattern();

    [GeneratedRegex("^[a-z][A-Za-z0-9]*\\.[a-z][A-Za-z0-9]*$")]
    private static partial Regex MessageTypePattern();
}
