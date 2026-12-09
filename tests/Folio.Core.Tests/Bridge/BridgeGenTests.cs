using Folio.BridgeGen;
using Xunit;
using static Folio.Core.Tests.Bridge.BridgeFixtures;

namespace Folio.Core.Tests.Bridge;

public class BridgeGenTests
{
    private static string SchemaPath => Path.Combine(RepoRoot(), "src", "Folio.Web", "src", "bridge", "generated", "bridge.schema.json");

    [Fact]
    public void Committed_csharp_matches_the_committed_schema()
    {
        IReadOnlyDictionary<string, string> files = CSharpEmitter.Emit(SchemaReader.Read(File.ReadAllText(SchemaPath)));
        string generatedDir = Path.Combine(RepoRoot(), "src", "Folio.Core", "Bridge", "Generated");

        Assert.Equal(files.Keys.Order(StringComparer.Ordinal),
            Directory.GetFiles(generatedDir, "*.g.cs").Select(Path.GetFileName).Order(StringComparer.Ordinal));
        foreach ((string name, string content) in files)
        {
            // Compare without regard to the checkout's line endings (.gitattributes text=auto).
            string committed = File.ReadAllText(Path.Combine(generatedDir, name)).Replace("\r\n", "\n", StringComparison.Ordinal);
            Assert.True(content == committed, $"{name} is stale: run `pnpm --dir src/Folio.Web run gen:bridge`.");
        }
    }

    [Fact]
    public void Reads_the_catalogue_with_kinds_directions_and_timeouts()
    {
        SchemaModel model = SchemaReader.Read(File.ReadAllText(SchemaPath));
        MessageDef flush = model.Messages.Single(m => m.Type == "doc.flush");
        Assert.Equal(("request", "hostToPage", 5000L, "DocFlushPayload", "DocFlushResult"),
            (flush.Kind, flush.Direction, flush.TimeoutMs!.Value, flush.PayloadType, flush.ResultType));
        Assert.Equal("internal", model.Enums.Single(e => e.Name == "ErrorCode").Fallback);
        Assert.Contains(model.Constants, c => c.Name == "maxMessageBytes" && c.Value == 1048576);
    }

    [Theory]
    [InlineData("""{"definitions":{"X":{"type":"object","properties":{"a":{"anyOf":[{"type":"string"},{"type":"number"}]}}}}}""", "anyOf")]
    [InlineData("""{"definitions":{"X":{"type":"object","properties":{"a":{"type":"string","enum":["p","q"]}}}}}""", "enum")]
    [InlineData("""{"definitions":{"X":{"type":"object","properties":{"a":{"$ref":"#/definitions/Missing"}}}}}""", "unknown definition")]
    [InlineData("""{"definitions":{"Int":{"type":"number"}}}""", "integer")]
    [InlineData("""{"definitions":{"E":{"type":"string","enum":["has space"]}}}""", "must match")]
    [InlineData("""{"definitions":{"X":{"type":"object","properties":{"a":{"type":"object","additionalProperties":{"type":"number"}}}}}}""", "unsupported type")]
    [InlineData("""{"definitions":{"X":{"type":"object","properties":{"a":{"type":"string"}}}}}""", "ProtocolMap")]
    [InlineData("""{"definitions":{"ProtocolMap":{"type":"object","properties":{"Bad Name":{}}}}}""", "domain.action")]
    [InlineData("""{"nodefs":{}}""", "definitions")]
    public void Fails_loudly_outside_the_supported_subset(string schema, string expected)
    {
        BridgeGenException error = Assert.Throws<BridgeGenException>(() => SchemaReader.Read(schema));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bad_request", "BadRequest")]
    [InlineData("highContrast", "HighContrast")]
    [InlineData("M1", "M1")]
    [InlineData("lf", "Lf")]
    public void Pascal_cases_wire_names(string wire, string expected) => Assert.Equal(expected, CSharpEmitter.Pascal(wire));
}
