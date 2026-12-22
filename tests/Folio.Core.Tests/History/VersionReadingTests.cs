using System.Text;
using Folio.Core.Documents;
using Folio.Core.History;
using Xunit;

namespace Folio.Core.Tests.History;

/// <summary>Which reading of a stored version Restore uses (folio-yzu.4): detection decides, the tab's encoding only where it agrees.</summary>
public sealed class VersionReadingTests
{
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private static byte[] WithBom(Encoding encoding, string text) => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];

    public static TheoryData<byte[], string, VersionReadingKind, string?> Cases => new()
    {
        { Encoding.UTF8.GetBytes("café"), "windows-1252", VersionReadingKind.OwnEncoding, "café" },
        { Windows1252.GetBytes("café"), "windows-1252", VersionReadingKind.Same, "café" },
        { "plain"u8.ToArray(), "windows-1252", VersionReadingKind.Same, "plain" },
        { [], "utf-16le", VersionReadingKind.Same, "" },
        { "even"u8.ToArray(), "utf-16le", VersionReadingKind.OwnEncoding, "even" },
        { Windows1252.GetBytes("café"), "utf-16le", VersionReadingKind.OwnEncoding, "café" }, // the tab's files have a byte order mark
        { Windows1252.GetBytes("café"), "utf-16le-nobom", VersionReadingKind.Ambiguous, "café" },
        { Windows1252.GetBytes("café"), "utf-8", VersionReadingKind.NotValidInTab, "café" },
        { WithBom(Encoding.UTF8, "é"), "windows-1252", VersionReadingKind.OwnEncoding, "é" },
        { WithBom(Encoding.UTF8, "é"), "utf-8", VersionReadingKind.Same, "é" },
        { WithBom(Encoding.Unicode, "wide"), "utf-16be", VersionReadingKind.OwnEncoding, "wide" },
        { WithBom(Encoding.Unicode, "wide"), "utf-8", VersionReadingKind.NotValidInTab, "wide" },
        { Encoding.Unicode.GetBytes("wide"), "windows-1252", VersionReadingKind.NotValidInTab, "wide" },
        { [0xC3, 0xA9, 0x20, 0xE9], "windows-1252", VersionReadingKind.Ambiguous, "é \uFFFD" },
        { Encoding.Unicode.GetBytes("漢字漢字漢字漢字\n"), "utf-16le-nobom", VersionReadingKind.Ambiguous, null }, // detection takes it for binary
        { [0x00, 0x01, 0x02, 0x00, 0xFF, 0x00, 0x13], "utf-8", VersionReadingKind.NotText, null },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Of_LetsDetectionDecide(byte[] bytes, string tabEncoding, VersionReadingKind kind, string? detected)
    {
        Assert.True(DocumentEncoding.TryParseId(tabEncoding, out DocumentEncoding tab));

        VersionReading reading = VersionReading.Of(bytes, tab);

        Assert.Equal(kind, reading.Kind);
        Assert.Equal(detected, reading.Detected?.Text);
        Assert.Equal(kind is VersionReadingKind.NotText or VersionReadingKind.NotValidInTab, reading.InTabEncoding is null);
    }
}
