using System.Text;

namespace Folio.Core.Clipboard;

/// <summary>
/// The bytes Folio places on the Windows clipboard for each format it writes (folio-264, ADR 0812 amendment). Pure, so the
/// encodings are unit tested; the shell copies them into global memory blocks.
/// </summary>
public static class ClipboardEncoding
{
    /// <summary>CF_UNICODETEXT: UTF-16LE with a terminating NUL character (readers stop at it).</summary>
    public static byte[] UnicodeText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = new byte[(text.Length + 1) * 2];
        Encoding.Unicode.GetBytes(text, bytes);
        return bytes;
    }

    /// <summary>
    /// "HTML Format": the CF_HTML block exactly as built (its byte offsets count from its first byte and stop before the
    /// NUL), followed by a terminating NUL byte as programs that read it expect.
    /// </summary>
    public static byte[] CfHtml(ReadOnlySpan<byte> cfHtml)
    {
        var bytes = new byte[cfHtml.Length + 1];
        cfHtml.CopyTo(bytes);
        return bytes;
    }

    /// <summary>
    /// "Rich Text Format": the RTF as 7-bit ASCII with a terminating NUL byte. The RTF writers escape everything outside
    /// ASCII already; any character that is not ASCII anyway is written as the RTF Unicode escape <c>\uN?</c> (N the signed
    /// 16-bit code unit, '?' the fallback for readers without Unicode), so nothing is lost or mis-decoded.
    /// </summary>
    public static byte[] Rtf(string rtf)
    {
        ArgumentNullException.ThrowIfNull(rtf);
        var ascii = new StringBuilder(rtf.Length + 1);
        foreach (char c in rtf)
        {
            if (c < 0x80)
            {
                ascii.Append(c);
            }
            else
            {
                ascii.Append(@"\u").Append(((short)c).ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('?');
            }
        }

        ascii.Append('\0');
        return Encoding.ASCII.GetBytes(ascii.ToString());
    }
}
