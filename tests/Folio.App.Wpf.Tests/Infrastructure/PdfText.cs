using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Just enough PDF reading for the print tests (folio-eeb), without a PDF library: the page count, the paper size and the text
/// the pages show. The print engine (Skia) writes each font's glyph codes in the content streams and a <c>ToUnicode</c> CMap
/// that maps them back to characters; the text here is every content stream's shown strings decoded with every CMap of the
/// file, one candidate per (stream, CMap) pair. That is exact for a page in one font (what these tests print) and harmless
/// otherwise: a wrong pairing gives text the test does not look for.
/// </summary>
internal static partial class PdfText
{
    /// <summary>The number of page objects.</summary>
    public static int Pages(byte[] pdf) => PageObject().Matches(Encoding.Latin1.GetString(pdf)).Count;

    /// <summary>The first page's MediaBox width and height in points.</summary>
    public static (double Width, double Height) MediaBox(byte[] pdf)
    {
        Match match = MediaBoxPattern().Match(Encoding.Latin1.GetString(pdf));
        if (!match.Success) throw new InvalidDataException("The PDF has no MediaBox.");
        return (double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>The decoded Flate streams of the file, in file order (streams that are not Flate are skipped).</summary>
    public static IReadOnlyList<string> Streams(byte[] pdf)
    {
        var streams = new List<string>();
        string raw = Encoding.Latin1.GetString(pdf);
        foreach (Match stream in StreamStart().Matches(raw))
        {
            int start = stream.Index + stream.Length;
            int end = raw.IndexOf("endstream", start, StringComparison.Ordinal);
            if (end < 0) continue;
            try
            {
                using var input = new MemoryStream(pdf, start, end - start);
                using var inflate = new ZLibStream(input, CompressionMode.Decompress);
                using var reader = new StreamReader(inflate, Encoding.Latin1);
                streams.Add(reader.ReadToEnd());
            }
            catch (InvalidDataException)
            {
                // Not a Flate stream (an image, a font program in another filter).
            }
        }

        return streams;
    }

    /// <summary>
    /// The image XObjects of the file: each one's dictionary, and whether its Flate-decoded samples (8-bit RGB) contain the colour
    /// (<paramref name="r"/>, <paramref name="g"/>, <paramref name="b"/>) as a pixel. An image in another filter (JPEG) is listed
    /// with false.
    /// </summary>
    public static IReadOnlyList<(string Dictionary, bool HasColour)> Images(byte[] pdf, byte r, byte g, byte b)
    {
        var images = new List<(string, bool)>();
        string raw = Encoding.Latin1.GetString(pdf);
        foreach (Match stream in StreamStart().Matches(raw))
        {
            int dictStart = raw.LastIndexOf("<<", stream.Index, StringComparison.Ordinal);
            int objStart = raw.LastIndexOf(" obj", stream.Index, StringComparison.Ordinal);
            if (dictStart < 0 || objStart < 0) continue;
            string dictionary = raw[objStart..stream.Index];
            if (!ImageSubtype().IsMatch(dictionary)) continue;
            int start = stream.Index + stream.Length;
            int end = raw.IndexOf("endstream", start, StringComparison.Ordinal);
            bool found = false;
            // 8-bit samples of three components: /DeviceRGB, or (what the engine writes) an /ICCBased sRGB profile; the sample count
            // (width x height x 3) decides, so a one-component image is not misread.
            if (end > start && dictionary.Contains("/FlateDecode", StringComparison.Ordinal) && ImageWidth().Match(dictionary) is { Success: true } width && ImageHeight().Match(dictionary) is { Success: true } height
                && Regex.IsMatch(dictionary, @"/BitsPerComponent\s+8\b"))
            {
                try
                {
                    using var input = new MemoryStream(pdf, start, end - start);
                    using var inflate = new ZLibStream(input, CompressionMode.Decompress);
                    using var samples = new MemoryStream();
                    inflate.CopyTo(samples);
                    byte[] bytes = samples.ToArray();
                    long pixels = long.Parse(width.Groups[1].Value, CultureInfo.InvariantCulture) * long.Parse(height.Groups[1].Value, CultureInfo.InvariantCulture);
                    for (int i = 0; bytes.Length == pixels * 3 && i + 2 < bytes.Length && !found; i += 3)
                    {
                        found = bytes[i] == r && bytes[i + 1] == g && bytes[i + 2] == b;
                    }
                }
                catch (InvalidDataException)
                {
                    found = false;
                }
            }

            images.Add((dictionary.Trim(), found));
        }

        return images;
    }

    /// <summary>
    /// Every candidate text of the PDF (see the class summary), joined with new lines. Spaces the engine positions instead of
    /// drawing are not there, so the tests look for markers without spaces.
    /// </summary>
    public static string Text(byte[] pdf)
    {
        IReadOnlyList<string> streams = Streams(pdf);
        List<CMap> maps = [.. streams.Where(s => s.Contains("begincmap", StringComparison.Ordinal)).Select(CMap.Parse)];
        var text = new StringBuilder();
        foreach (string content in streams.Where(s => s.Contains("BT", StringComparison.Ordinal) && TextShow().IsMatch(s)))
        {
            List<byte[]> shown = ShownStrings(content);
            foreach (CMap map in maps)
            {
                foreach (byte[] bytes in shown) text.Append(map.Decode(bytes));
                text.Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>The bytes of every string operand inside the text objects of a content stream, in order.</summary>
    private static List<byte[]> ShownStrings(string content)
    {
        var strings = new List<byte[]>();
        foreach (Match block in TextObject().Matches(content))
        {
            string body = block.Groups[1].Value;
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] == '<' && (i + 1 >= body.Length || body[i + 1] != '<'))
                {
                    int close = body.IndexOf('>', i);
                    if (close < 0) break;
                    string hex = Whitespace().Replace(body[(i + 1)..close], "");
                    if (hex.Length % 2 == 1) hex += "0"; // the PDF rule: a missing last digit is 0
                    strings.Add(Convert.FromHexString(hex));
                    i = close;
                }
                else if (body[i] == '(')
                {
                    var literal = new List<byte>();
                    int depth = 1;
                    for (i++; i < body.Length && depth > 0; i++)
                    {
                        char c = body[i];
                        if (c == '\\' && i + 1 < body.Length)
                        {
                            char e = body[++i];
                            literal.Add(e switch { 'n' => (byte)'\n', 'r' => (byte)'\r', 't' => (byte)'\t', 'b' => (byte)'\b', 'f' => (byte)'\f', _ => (byte)e });
                            continue;
                        }

                        if (c == '(') depth++;
                        if (c == ')' && --depth == 0) break;
                        literal.Add((byte)c);
                    }

                    strings.Add([.. literal]);
                }
            }
        }

        return strings;
    }

    private sealed class CMap
    {
        private readonly Dictionary<uint, string> _map = [];
        private int _width = 2;

        public static CMap Parse(string source)
        {
            var map = new CMap();
            if (CodeSpace().Match(source) is { Success: true } space) map._width = Math.Max(1, space.Groups[1].Value.Length / 2);
            foreach (Match section in BfChar().Matches(source))
            {
                foreach (Match pair in HexPair().Matches(section.Groups[1].Value))
                {
                    map._map[Convert.ToUInt32(pair.Groups[1].Value, 16)] = Utf16(pair.Groups[2].Value);
                }
            }

            foreach (Match section in BfRange().Matches(source))
            {
                foreach (Match range in HexRange().Matches(section.Groups[1].Value))
                {
                    uint low = Convert.ToUInt32(range.Groups[1].Value, 16), high = Convert.ToUInt32(range.Groups[2].Value, 16);
                    if (high < low || high - low > 0xFFFF) continue;
                    if (range.Groups[3].Success)
                    {
                        string first = Utf16(range.Groups[3].Value);
                        for (uint code = low; code <= high; code++)
                        {
                            map._map[code] = first.Length == 0 ? "" : first[..^1] + (char)(first[^1] + (code - low));
                        }
                    }
                    else
                    {
                        MatchCollection items = HexItem().Matches(range.Groups[4].Value);
                        for (uint code = low; code <= high && code - low < items.Count; code++)
                        {
                            map._map[code] = Utf16(items[(int)(code - low)].Groups[1].Value);
                        }
                    }
                }
            }

            return map;
        }

        public string Decode(byte[] bytes)
        {
            var text = new StringBuilder();
            for (int i = 0; i + _width <= bytes.Length; i += _width)
            {
                uint code = 0;
                for (int b = 0; b < _width; b++) code = (code << 8) | bytes[i + b];
                text.Append(_map.TryGetValue(code, out string? s) ? s : "\uFFFD");
            }

            return text.ToString();
        }

        private static string Utf16(string hex) =>
            hex.Length % 4 == 0 ? Encoding.BigEndianUnicode.GetString(Convert.FromHexString(hex)) : string.Empty;
    }

    [GeneratedRegex(@"/Type\s*/Page(?![s\w])")]
    private static partial Regex PageObject();

    [GeneratedRegex(@"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]")]
    private static partial Regex MediaBoxPattern();

    [GeneratedRegex(@"(?<!end)stream\r?\n")]
    private static partial Regex StreamStart();

    [GeneratedRegex(@"T[jJ]\b")]
    private static partial Regex TextShow();

    [GeneratedRegex(@"\bBT\b(.*?)\bET\b", RegexOptions.Singleline)]
    private static partial Regex TextObject();

    [GeneratedRegex(@"begincodespacerange\s*<([0-9A-Fa-f]+)>")]
    private static partial Regex CodeSpace();

    [GeneratedRegex(@"beginbfchar(.*?)endbfchar", RegexOptions.Singleline)]
    private static partial Regex BfChar();

    [GeneratedRegex(@"beginbfrange(.*?)endbfrange", RegexOptions.Singleline)]
    private static partial Regex BfRange();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]*)>")]
    private static partial Regex HexPair();

    [GeneratedRegex(@"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*(?:<([0-9A-Fa-f]*)>|\[((?:\s*<[0-9A-Fa-f]*>)*)\s*\])")]
    private static partial Regex HexRange();

    [GeneratedRegex(@"<([0-9A-Fa-f]*)>")]
    private static partial Regex HexItem();

    [GeneratedRegex(@"\s")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"/Subtype\s*/Image\b")]
    private static partial Regex ImageSubtype();

    [GeneratedRegex(@"/Width\s+(\d+)")]
    private static partial Regex ImageWidth();

    [GeneratedRegex(@"/Height\s+(\d+)")]
    private static partial Regex ImageHeight();
}
