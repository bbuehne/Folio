using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Xunit;
using static Folio.Core.Tests.Bridge.BridgeFixtures;

namespace Folio.Core.Tests.Bridge;

/// <summary>
/// Golden envelopes in tests/bridge-contract (ADR 0023). The Vitest suite
/// src/Folio.Web/tests/unit/bridge/contract.test.ts reads the same files, so a change on either
/// side that alters the wire format fails a test.
/// </summary>
public class BridgeContractTests
{
    public static TheoryData<string> ValidFiles() => Files("valid");

    public static TheoryData<string> TolerantFiles() => Files("tolerant");

    private static TheoryData<string> Files(string folder)
    {
        var data = new TheoryData<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(ContractDir, folder), "*.json").Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(ValidFiles))]
    public void Valid_golden_round_trips_through_the_generated_records(string file)
    {
        string json = File.ReadAllText(Path.Combine(ContractDir, "valid", file));

        DecodeResult decoded = EnvelopeCodec.Decode(json);
        Assert.True(decoded.Success, decoded.Error?.Message);
        Envelope envelope = decoded.Envelope!;

        Envelope typed = envelope;
        if (envelope.Payload is { } payload)
        {
            JsonTypeInfo typeInfo = PayloadType(envelope);
            object value = payload.Deserialize(typeInfo)!;
            typed = envelope with { Payload = JsonSerializer.SerializeToElement(value, typeInfo) };
        }

        string reserialized = EnvelopeCodec.Serialize(typed);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(reserialized)),
            $"{file} changed in the round trip:\n{reserialized}");
    }

    [Fact]
    public void Every_catalogue_message_has_a_golden_envelope()
    {
        var covered = Directory.GetFiles(Path.Combine(ContractDir, "valid"), "*.json")
            .Select(f => JsonNode.Parse(File.ReadAllText(f))!)
            .Select(n => ((string)n["type"]!, (string)n["kind"]!))
            .ToHashSet();

        foreach (BridgeMessageType type in BridgeMessages.All.Values)
        {
            Assert.Contains((type.Name, type.Kind.ToWire()), covered);
            if (type.Kind == Kind.Request) Assert.Contains((type.Name, "response"), covered);
        }
    }

    [Theory]
    [MemberData(nameof(TolerantFiles))]
    public void Tolerant_golden_is_accepted(string file)
    {
        DecodeResult decoded = EnvelopeCodec.Decode(File.ReadAllText(Path.Combine(ContractDir, "tolerant", file)));
        Assert.True(decoded.Success, decoded.Error?.Message);
        Envelope envelope = decoded.Envelope!;
        if (envelope.Payload is { } payload) Assert.NotNull(payload.Deserialize(PayloadType(envelope)));
        if (envelope.Error is { } error) Assert.Equal(ErrorCode.Internal, error.Code); // unknown codes read as internal
    }

    public static TheoryData<string> InvalidCases()
    {
        var data = new TheoryData<string>();
        foreach (JsonNode? c in Load("invalid.json")["cases"]!.AsArray()) data.Add((string)c!["name"]!);
        return data;
    }

    [Theory]
    [MemberData(nameof(InvalidCases))]
    public void Invalid_golden_is_rejected(string name)
    {
        JsonNode testCase = Load("invalid.json")["cases"]!.AsArray().Single(c => (string)c!["name"]! == name)!;
        string json = testCase["message"]!.ToJsonString();
        string expected = (string)testCase["error"]!;

        DecodeResult decoded = EnvelopeCodec.Decode(json);
        if (!decoded.Success)
        {
            Assert.Equal(expected, decoded.Error!.Code.ToWire());
            return;
        }

        Envelope envelope = decoded.Envelope!;
        Assert.Equal("bad_request", expected);
        Assert.ThrowsAny<Exception>(() =>
        {
            if (envelope.Payload is not { ValueKind: JsonValueKind.Object } payload) throw new JsonException("payload is not an object");
            _ = payload.Deserialize(PayloadType(envelope)) ?? throw new JsonException("null");
        });
    }

    [Fact]
    public void Lf_sha256_matches_the_text_document_hash()
    {
        using JsonDocument fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(ContractDir, "text", "lf-sha256.json")));
        bool sawLoneSurrogate = false;
        foreach (JsonElement c in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            // System.Text.Json refuses to materialize a lone surrogate, so decode the raw token.
            string text = UnescapeJsonString(c.GetProperty("text").GetRawText());
            sawLoneSurrogate |= HasLoneSurrogate(text);
            string name = c.GetProperty("name").GetString()!;
            TextDocument document = TextDocument.Create(text, DocumentEncoding.Utf8, LineEnding.Lf);
            Assert.True(c.GetProperty("lfSha256").GetString() == document.ComputeLfNormalizedSha256(), name);
            string lf = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
            Assert.True(c.GetProperty("length").GetInt64() == lf.Length, name + " (length)");
        }

        Assert.True(sawLoneSurrogate, "The golden must keep a lone-surrogate case.");
    }

    private static bool HasLoneSurrogate(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
            else if (char.IsSurrogate(text[i])) return true;
        }

        return false;
    }

    /// <summary>Decodes a raw JSON string token (with quotes) without rejecting lone surrogates.</summary>
    private static string UnescapeJsonString(string raw)
    {
        Assert.True(raw.Length >= 2 && raw[0] == '"' && raw[^1] == '"', raw);
        var sb = new System.Text.StringBuilder(raw.Length);
        for (int i = 1; i < raw.Length - 1; i++)
        {
            char ch = raw[i];
            if (ch != '\\')
            {
                sb.Append(ch);
                continue;
            }

            char esc = raw[++i];
            switch (esc)
            {
                case '"': sb.Append('"'); break;
                case '\\': sb.Append('\\'); break;
                case '/': sb.Append('/'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    sb.Append((char)Convert.ToUInt16(raw.Substring(i + 1, 4), 16));
                    i += 4;
                    break;
                default: throw new FormatException($"Bad escape \\{esc} in {raw}");
            }
        }

        return sb.ToString();
    }

    [Fact]
    public void Doc_changed_batches_apply_to_the_pre_event_snapshot()
    {
        foreach (JsonNode? c in Load("text/doc-changed-apply.json")["cases"]!.AsArray())
        {
            string name = (string)c!["name"]!;
            var changes = JsonSerializer.Deserialize(c["changes"]!.ToJsonString(), BridgeJsonContext.Default.IReadOnlyListTextEdit)!;
            LineEnding newLine = (string)c["newLineEnding"]! == "crlf" ? LineEnding.CrLf : LineEnding.Lf;
            TextDocument before = TextDocument.Create((string)c["before"]!, DocumentEncoding.Utf8, newLine);
            IReadOnlyList<Folio.Core.Documents.TextEdit> edits = BridgeTextEdits.ToDocumentEdits(changes);

            Assert.True((string)c["after"]! == before.ApplyEdits(edits).Text, name);

            // Monaco's order (end of document first) also makes one-by-one application correct.
            TextDocument sequential = edits.Aggregate(before, (doc, edit) => doc.ApplyEdits([edit]));
            Assert.True((string)c["after"]! == sequential.Text, name + " (sequential)");

            Assert.Equal(changes.Count, BridgeTextEdits.ToWireEdits(edits).Count);
        }
    }

    /// <summary>
    /// ADR 0120: the doc.changed events the real editor page sends for typing in a mixed-EOL file
    /// (asserted by src/Folio.Web/tests/e2e/monaco.spec.ts against Monaco itself) applied to
    /// TextDocument give the expected text with every untouched terminator kept, and the page's
    /// doc.flush hash (Monaco's text with LF breaks) equals Core's hash of the result.
    /// </summary>
    [Fact]
    public void Editor_round_trip_golden_keeps_untouched_terminators_and_matches_the_page_flush_hash()
    {
        JsonArray cases = Load("text/editor-roundtrip.json")["cases"]!.AsArray();
        Assert.NotEmpty(cases);
        foreach (JsonNode? c in cases)
        {
            string name = (string)c!["name"]!;
            LineEnding newLine = (string)c["coreNewLineEnding"]! switch
            {
                "crlf" => LineEnding.CrLf,
                "lf" => LineEnding.Lf,
                "cr" => LineEnding.Cr,
                string other => throw new InvalidDataException($"{name}: unknown coreNewLineEnding '{other}'"),
            };
            TextDocument document = TextDocument.Create((string)c["before"]!, DocumentEncoding.Utf8, newLine);
            foreach (JsonNode? e in c["events"]!.AsArray())
            {
                var changes = JsonSerializer.Deserialize(e!["changes"]!.ToJsonString(), BridgeJsonContext.Default.IReadOnlyListTextEdit)!;
                document = document.ApplyEdits(BridgeTextEdits.ToDocumentEdits(changes));
            }

            Assert.True((string)c["after"]! == document.Text, $"{name}: text");
            Assert.True((string)c["flush"]!["lfSha256"]! == document.ComputeLfNormalizedSha256(), $"{name}: flush hash");
        }
    }

    [Fact]
    public void Editor_round_trip_keeps_a_cr_before_a_lf_as_two_lines()
    {
        // Case "emptying a line between a CR and a LF": after the first event Monaco has three
        // lines ("x", "", "z"); Core must too, or the second event lands on the wrong line.
        TextDocument document = TextDocument.Create("x\ry\nz", DocumentEncoding.Utf8, LineEnding.Lf)
            .ApplyEdits([new Folio.Core.Documents.TextEdit(2, 1, 2, 2, string.Empty)]);
        Assert.Equal("x\r\nz", document.Text);
        Assert.Equal(3, document.LineCount);
    }

    [Fact]
    public void Chunked_golden_reassembles_in_any_order_and_resplits_identically()
    {
        JsonNode fixture = Load("transfer/doc.getText.chunked.json");
        int chunkChars = (int)fixture["chunkChars"]!;
        string payloadJson = (string)fixture["payloadJson"]!;

        DecodeResult carrier = EnvelopeCodec.Decode(fixture["carrier"]!.ToJsonString());
        Assert.True(carrier.Success, carrier.Error?.Message);
        TransferRef reference = carrier.Envelope!.Transfer!;

        TransferChunk[] chunks = fixture["chunks"]!.AsArray()
            .Select(n => EnvelopeCodec.Decode(n!.ToJsonString()).Envelope!)
            .Select(e => e.Payload!.Value.Deserialize(BridgeJsonContext.Default.TransferChunk)!)
            .ToArray();

        foreach (IEnumerable<TransferChunk> order in new[] { chunks, chunks.Reverse(), chunks.Where((_, i) => i % 2 == 1).Concat(chunks.Where((_, i) => i % 2 == 0)) })
        {
            var assembler = new TransferAssembler(chunkChars, 1 << 20, 1);
            Assert.Null(assembler.Begin(reference));
            // ToList: Select(array).Last() would only run the selector on the last element.
            TransferUpdate last = order.Select(assembler.Add).ToList()[^1];
            Assert.Equal(TransferStatus.Completed, last.Status);
            Assert.Equal(payloadJson, last.PayloadJson);
            DocGetTextResult result = JsonSerializer.Deserialize(last.PayloadJson!, BridgeJsonContext.Default.DocGetTextResult)!;
            Assert.Equal((string)fixture["payload"]!["content"]!, result.Content);
        }

        (TransferRef resplitRef, IReadOnlyList<TransferChunk> resplit) = TransferSplitter.Split(payloadJson, reference.TransferId, chunkChars);
        Assert.Equal(reference, resplitRef);
        Assert.Equal(chunks.Select(c => (c.Index, c.Data)), resplit.Select(c => (c.Index, c.Data)));
    }

    [Fact]
    public void Envelope_constants_match_the_protocol_constants()
    {
        Assert.Equal(1, ProtocolConstants.ProtocolVersion);
        Assert.Equal(1024 * 1024, ProtocolConstants.MaxMessageBytes);
        Assert.True(ProtocolConstants.ChunkChars * 6 + 1024 <= ProtocolConstants.MaxMessageBytes);
    }

    private static JsonTypeInfo PayloadType(Envelope envelope)
    {
        BridgeMessageType type = BridgeMessages.All[envelope.Type];
        return envelope.Kind == Kind.Response ? type.ResultTypeInfo! : type.PayloadTypeInfo;
    }

    private static JsonNode Load(string relativePath) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(ContractDir, relativePath)))!;
}
