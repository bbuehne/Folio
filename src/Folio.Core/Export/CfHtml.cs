using System.Globalization;
using System.Text;

namespace Folio.Core.Export;

/// <summary>A parsed CF_HTML clipboard block (<see cref="CfHtml.Parse"/>).</summary>
/// <param name="Version">The <c>Version</c> header.</param>
/// <param name="StartHtml">Byte offset of the context (<c>&lt;html&gt;</c>), or -1.</param>
/// <param name="EndHtml">Byte offset of the end of the context, or -1.</param>
/// <param name="StartFragment">Byte offset of the fragment (right after <c>&lt;!--StartFragment--&gt;</c>).</param>
/// <param name="EndFragment">Byte offset of the end of the fragment (where <c>&lt;!--EndFragment--&gt;</c> starts).</param>
/// <param name="SourceUrl">The <c>SourceURL</c> header, or null.</param>
/// <param name="Html">The context, decoded (null when <see cref="StartHtml"/> is -1).</param>
/// <param name="Fragment">The fragment, decoded.</param>
public sealed record CfHtmlDocument(string Version, int StartHtml, int EndHtml, int StartFragment, int EndFragment, string? SourceUrl, string? Html, string Fragment);

/// <summary>
/// The Windows "HTML Format" clipboard block, CF_HTML (folio-u6y.3, ADR 0620; Microsoft Learn, "HTML Clipboard Format"): an
/// ASCII header of byte offsets, then a minimal UTF-8 HTML document whose body holds the fragment between the
/// <c>&lt;!--StartFragment--&gt;</c> and <c>&lt;!--EndFragment--&gt;</c> comments. Every offset counts UTF-8 bytes from the
/// first byte of the block. Pure: builds and parses bytes, touches no clipboard.
/// </summary>
public static class CfHtml
{
    /// <summary>The registered clipboard format name.</summary>
    public const string FormatName = "HTML Format";

    /// <summary>The fragment start comment, verbatim.</summary>
    public const string StartMarker = "<!--StartFragment-->";

    /// <summary>The fragment end comment, verbatim.</summary>
    public const string EndMarker = "<!--EndFragment-->";

    /// <summary>Digits of every offset (left-padded with zeros, which the format allows), so the header length is fixed.</summary>
    private const int OffsetDigits = 10;

    private const string Prefix = "<html>\r\n<head>\r\n<meta charset=\"utf-8\">\r\n</head>\r\n<body>\r\n" + StartMarker;
    private const string Suffix = EndMarker + "\r\n</body>\r\n</html>";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    /// <summary>
    /// Builds the block for <paramref name="fragment"/> (one HTML element, as the page writes it). Version 0.9, the version
    /// most readers accept (Chromium writes it too). <paramref name="sourceUrl"/> (an absolute URL) is written as
    /// <c>SourceURL</c> when given. A NUL in the fragment becomes U+FFFD (readers stop at NUL); a lone surrogate becomes
    /// U+FFFD as UTF-8 encodes it.
    /// </summary>
    /// <exception cref="ArgumentException">The fragment contains a fragment marker comment, or the source URL is not an
    /// absolute ASCII URL without line breaks.</exception>
    public static byte[] Build(string fragment, Uri? sourceUrl = null)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        if (fragment.Contains("<!--StartFragment", StringComparison.OrdinalIgnoreCase)
            || fragment.Contains("<!--EndFragment", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The fragment must not contain the CF_HTML marker comments.", nameof(fragment));
        }

        string? source = null;
        if (sourceUrl is not null)
        {
            if (!sourceUrl.IsAbsoluteUri)
            {
                throw new ArgumentException("The source URL must be absolute.", nameof(sourceUrl));
            }

            source = sourceUrl.AbsoluteUri;
            if (source.Any(c => c is < ' ' or > '~'))
            {
                throw new ArgumentException("The source URL must be printable ASCII.", nameof(sourceUrl));
            }
        }

        string body = fragment.Replace('\0', '�');
        int headerLength = Header(0, 0, 0, 0, source).Length; // ASCII: chars are bytes
        int prefixBytes = Utf8.GetByteCount(Prefix);
        int fragmentBytes = Utf8.GetByteCount(body);
        int suffixBytes = Utf8.GetByteCount(Suffix);
        long total = (long)headerLength + prefixBytes + fragmentBytes + suffixBytes;
        if (total > int.MaxValue)
        {
            throw new ArgumentException("The fragment is too large for the clipboard.", nameof(fragment));
        }

        int startHtml = headerLength;
        int startFragment = startHtml + prefixBytes;
        int endFragment = startFragment + fragmentBytes;
        int endHtml = endFragment + suffixBytes;

        byte[] result = new byte[endHtml];
        int at = Encoding.ASCII.GetBytes(Header(startHtml, endHtml, startFragment, endFragment, source), result);
        at += Utf8.GetBytes(Prefix, result.AsSpan(at));
        at += Utf8.GetBytes(body, result.AsSpan(at));
        at += Utf8.GetBytes(Suffix, result.AsSpan(at));
        return at == result.Length ? result : throw new InvalidOperationException("CF_HTML length mismatch.");
    }

    private static string Header(int startHtml, int endHtml, int startFragment, int endFragment, string? source)
    {
        var header = new StringBuilder()
            .Append("Version:0.9\r\n")
            .Append("StartHTML:").Append(Offset(startHtml)).Append("\r\n")
            .Append("EndHTML:").Append(Offset(endHtml)).Append("\r\n")
            .Append("StartFragment:").Append(Offset(startFragment)).Append("\r\n")
            .Append("EndFragment:").Append(Offset(endFragment)).Append("\r\n");
        if (source is not null)
        {
            header.Append("SourceURL:").Append(source).Append("\r\n");
        }

        return header.ToString();
    }

    private static string Offset(int value) => value.ToString(CultureInfo.InvariantCulture).PadLeft(OffsetDigits, '0');

    /// <summary>
    /// Reads a CF_HTML block: the header lines (CRLF, LF or CR) up to the first line that is not <c>Key:value</c>, then the
    /// offsets checked against the data and the markers. A trailing NUL (as clipboards add) is ignored.
    /// </summary>
    /// <exception cref="FormatException">The block is not valid CF_HTML.</exception>
    public static CfHtmlDocument Parse(ReadOnlySpan<byte> data)
    {
        int length = data.Length;
        while (length > 0 && data[length - 1] == 0)
        {
            length--;
        }

        data = data[..length];
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int at = 0;
        while (at < data.Length)
        {
            int end = at;
            while (end < data.Length && data[end] is not ((byte)'\r' or (byte)'\n'))
            {
                end++;
            }

            string line = Encoding.ASCII.GetString(data[at..end]);
            int colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || line.StartsWith('<'))
            {
                break;
            }

            headers[line[..colon]] = line[(colon + 1)..].Trim();
            at = end;
            if (at < data.Length && data[at] == '\r')
            {
                at++;
            }

            if (at < data.Length && data[at] == '\n')
            {
                at++;
            }
        }

        if (!headers.TryGetValue("Version", out string? version))
        {
            throw new FormatException("CF_HTML has no Version header.");
        }

        int startHtml = Required(headers, "StartHTML");
        int endHtml = Required(headers, "EndHTML");
        int startFragment = Required(headers, "StartFragment");
        int endFragment = Required(headers, "EndFragment");
        if (startFragment < at || endFragment < startFragment || endFragment > data.Length)
        {
            throw new FormatException("CF_HTML fragment offsets are out of range.");
        }

        string? html = null;
        if (startHtml != -1 || endHtml != -1)
        {
            if (startHtml < at || endHtml < startHtml || endHtml > data.Length || startFragment < startHtml || endFragment > endHtml)
            {
                throw new FormatException("CF_HTML context offsets are out of range.");
            }

            html = Utf8.GetString(data[startHtml..endHtml]);
        }

        if (!data[..startFragment].EndsWith(Encoding.ASCII.GetBytes(StartMarker)) || !data[endFragment..].StartsWith(Encoding.ASCII.GetBytes(EndMarker)))
        {
            throw new FormatException("CF_HTML fragment offsets do not point at the fragment markers.");
        }

        headers.TryGetValue("SourceURL", out string? sourceUrl);
        return new CfHtmlDocument(version, startHtml, endHtml, startFragment, endFragment, sourceUrl, html, Utf8.GetString(data[startFragment..endFragment]));
    }

    private static int Required(Dictionary<string, string> headers, string name)
    {
        if (!headers.TryGetValue(name, out string? text) || !int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value))
        {
            throw new FormatException($"CF_HTML has no valid {name} header.");
        }

        return value;
    }
}
