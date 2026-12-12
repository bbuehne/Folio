using Xunit;
using System.Text;
using System.Text.Json;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Tests.Bridge;

/// <summary>
/// folio-8gx.1, ADR 0803: host payloads are serialized without large pooled buffers, and the JSON decodes to exactly the
/// same values as before (file preservation: the page must receive the text unchanged, SPEC 5.3).
/// </summary>
public sealed class PayloadJsonTests
{
    private static DocOpenPayload Open(string content) => new()
    {
        DocId = "d1",
        DisplayName = "big \"name\" 漢.md",
        LanguageId = "markdown",
        NewLineEol = EolKind.Crlf,
        Content = content,
        Version = 3,
        ReadOnly = false,
    };

    /// <summary>Every BMP character except surrogates, every C0 control, valid pairs (astral), repeated past the
    /// large-string threshold.</summary>
    private static string EveryCharacter()
    {
        var sb = new StringBuilder();
        for (int c = 0; c <= 0xFFFF; c++)
        {
            if (!char.IsSurrogate((char)c))
            {
                sb.Append((char)c);
            }
        }

        sb.Append("🙂🚀𝄞\U0010FFFF\U00010000");
        sb.Append("\r\n\r\r\n\n\t\"\\/\u2028\u2029\u007f");
        return sb.ToString();
    }

    [Fact]
    public void A_long_string_round_trips_exactly_and_is_written_by_the_large_string_path()
    {
        string content = EveryCharacter();
        Assert.True(content.Length >= PayloadJson.LargeStringChars);

        string json = PayloadJson.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload);

        DocOpenPayload? back = JsonSerializer.Deserialize(json, BridgeJsonContext.Default.DocOpenPayload);
        Assert.NotNull(back);
        Assert.True(string.Equals(content, back.Content, StringComparison.Ordinal), "The content changed in the round trip.");
        Assert.Equal(Open(content) with { Content = back.Content }, back);
        // The large path keeps non-ASCII as UTF-8 (System.Text.Json's default encoder would write 漢).
        Assert.Contains("漢", json[json.IndexOf("\"content\"", StringComparison.Ordinal)..], StringComparison.Ordinal);
        // And it is valid JSON with the same structure as the standard serializer's output.
        using JsonDocument ours = JsonDocument.Parse(json);
        using JsonDocument standard = JsonDocument.Parse(JsonSerializer.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload));
        Assert.Equal(
            standard.RootElement.EnumerateObject().Select(p => p.Name),
            ours.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(standard.RootElement.GetProperty("content").GetString(), ours.RootElement.GetProperty("content").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("short text with \"quotes\", \\ and 漢字 🙂\r\n")]
    public void Short_strings_are_written_exactly_as_System_Text_Json_writes_them(string content)
    {
        Assert.Equal(
            JsonSerializer.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload),
            PayloadJson.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload));
    }

    [Fact]
    public void Null_members_are_left_out_like_the_generated_context_does()
    {
        var result = new DocApplyEditsResult { Version = 5 };
        Assert.Equal(
            JsonSerializer.Serialize(result, BridgeJsonContext.Default.DocApplyEditsResult),
            PayloadJson.Serialize(result, BridgeJsonContext.Default.DocApplyEditsResult));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_long_string_with_an_unpaired_surrogate_takes_the_standard_path(int which)
    {
        // Built here, not in InlineData: xUnit's data serialization turns lone surrogates into U+FFFD.
        string bad = which switch
        {
            0 => "\uD800",
            1 => "\uDC00",
            _ => "a" + (char)0xD83D + "b",
        };
        string content = new string('x', PayloadJson.LargeStringChars) + bad;
        Assert.True(PayloadJson.HasUnpairedSurrogate(content));
        string? expected = null;
        Exception? expectedError = null;
        try
        {
            expected = JsonSerializer.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            expectedError = ex;
        }

        if (expectedError is null)
        {
            // Same writer, same string: byte-identical to before.
            Assert.Equal(expected, PayloadJson.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload));
        }
        else
        {
            Assert.Throws(expectedError.GetType(), () => PayloadJson.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload));
        }
    }

    [Fact]
    public void Replacement_characters_and_other_valid_text_decode_to_the_same_string()
    {
        string content = new string('x', PayloadJson.LargeStringChars) + "\uFFFD\uFFFE\uFEFF\u0000\u001F";
        Assert.False(PayloadJson.HasUnpairedSurrogate(content));
        string json = PayloadJson.Serialize(Open(content), BridgeJsonContext.Default.DocOpenPayload);
        Assert.Equal(content, JsonSerializer.Deserialize(json, BridgeJsonContext.Default.DocOpenPayload)!.Content);
    }

    [Fact]
    public void The_escaper_counts_exactly_what_it_writes()
    {
        string content = EveryCharacter();
        byte[] bytes = PayloadJson.EscapeToUtf8(content);
        Assert.Equal(content, JsonSerializer.Deserialize<string>(bytes));
    }
}

/// <summary>Runs alone (no parallel tests), so the heap size before and after is this test's own.</summary>
[CollectionDefinition(nameof(PayloadJsonMemoryTests), DisableParallelization = true)]
public sealed class PayloadJsonMemoryCollection;

[Collection(nameof(PayloadJsonMemoryTests))]
public sealed class PayloadJsonMemoryTests
{
    [Fact]
    public void Serializing_a_large_payload_leaves_no_large_buffer_behind()
    {
        // 20 million characters with non-ASCII and line breaks: the standard serializer rents (and the shared pool keeps)
        // a char[] of up to 6x the length plus a pooled output buffer; this path allocates only its own arrays.
        var sb = new StringBuilder(20_000_100);
        while (sb.Length < 20_000_000)
        {
            sb.Append("Ünïcödé line: äöü 漢字 🙂 \"quoted\" \\ back\r\n");
        }

        DocOpenPayload payload = new()
        {
            DocId = "d1",
            DisplayName = "big.md",
            LanguageId = "markdown",
            NewLineEol = EolKind.Crlf,
            Content = sb.ToString(),
            Version = 1,
            ReadOnly = false,
        };
        sb.Clear();
        long before = GC.GetTotalMemory(forceFullCollection: true);
        string json = PayloadJson.Serialize(payload, BridgeJsonContext.Default.DocOpenPayload);
        int length = json.Length;
        json = string.Empty;
        long after = GC.GetTotalMemory(forceFullCollection: true);

        Assert.True(length > 20_000_000);
        // The standard path keeps several hundred megabytes for this payload; the limit is generous for GC noise.
        Assert.True(after - before < 120L * 1024 * 1024, $"{(after - before) / 1048576} MiB stayed allocated after serializing.");
        GC.KeepAlive(payload);
    }
}
