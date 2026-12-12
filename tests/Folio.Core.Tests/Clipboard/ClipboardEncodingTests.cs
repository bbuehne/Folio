using System.Text;
using Folio.Core.Clipboard;
using Xunit;

namespace Folio.Core.Tests.Clipboard;

/// <summary>The bytes placed on the clipboard per format (folio-264, ADR 0812 amendment).</summary>
public sealed class ClipboardEncodingTests
{
    [Fact]
    public void Unicode_text_is_utf16_with_one_terminating_nul()
    {
        byte[] bytes = ClipboardEncoding.UnicodeText("a ü ✓ 😀");

        Assert.Equal([.. Encoding.Unicode.GetBytes("a ü ✓ 😀"), 0, 0], bytes);
    }

    [Fact]
    public void Empty_text_is_just_the_nul()
    {
        Assert.Equal([0, 0], ClipboardEncoding.UnicodeText(string.Empty));
    }

    [Fact]
    public void Cf_html_is_placed_byte_for_byte_with_a_trailing_nul()
    {
        byte[] built = Folio.Core.Export.CfHtml.Build("<p>ü</p>");

        byte[] bytes = ClipboardEncoding.CfHtml(built);

        Assert.Equal([.. built, 0], bytes);
        Assert.Equal("<p>ü</p>", Folio.Core.Export.CfHtml.Parse(bytes).Fragment); // offsets still right, the NUL ignored
    }

    [Fact]
    public void Ascii_rtf_is_kept_as_is_with_a_trailing_nul()
    {
        const string rtf = @"{\rtf1\ansi Rich {\b copy} \u252?\par}";

        Assert.Equal([.. Encoding.ASCII.GetBytes(rtf), 0], ClipboardEncoding.Rtf(rtf));
    }

    [Fact]
    public void Characters_outside_ascii_in_rtf_become_unicode_escapes()
    {
        // ü is U+00FC (252); ✓ U+2713 (10003); a code unit above 0x7FFF is written signed, as RTF requires (U+FFFD = -3).
        byte[] bytes = ClipboardEncoding.Rtf("{" + (char)0x00FC + (char)0x2713 + (char)0xFFFD + "}");

        string u = (char)92 + "u"; // a backslash and u, the RTF Unicode escape
        Assert.Equal("{" + u + "252?" + u + "10003?" + u + "-3?}" + (char)0, Encoding.ASCII.GetString(bytes));
    }

    [Fact]
    public void Null_input_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => ClipboardEncoding.UnicodeText(null!));
        Assert.Throws<ArgumentNullException>(() => ClipboardEncoding.Rtf(null!));
    }
}
