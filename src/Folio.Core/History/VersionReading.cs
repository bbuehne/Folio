using Folio.Core.Documents;

namespace Folio.Core.History;

/// <summary>How sure the reading of a stored version's bytes is (<see cref="VersionReading.Of"/>).</summary>
public enum VersionReadingKind
{
    /// <summary>The bytes are not text, by detection or in the tab's encoding.</summary>
    NotText = 0,

    /// <summary>Detection and the tab's encoding give the same text.</summary>
    Same,

    /// <summary>
    /// The bytes say what they are (a byte order mark, valid UTF-8, UTF-16 by its NUL bytes), and that is not the tab's encoding,
    /// which would read them as other text: use <see cref="VersionReading.Detected"/>, never the other one.
    /// </summary>
    OwnEncoding,

    /// <summary>They are not valid in the tab's encoding; only <see cref="VersionReading.Detected"/> exists.</summary>
    NotValidInTab,

    /// <summary>
    /// Both readings are possible and differ: detection had to guess, gave damaged text or none, while the bytes are valid in the
    /// tab's encoding (which the user may have chosen because detection is wrong for this file). Only the user can tell.
    /// </summary>
    Ambiguous,
}

/// <summary>
/// A stored version's bytes read for Restore (ADR 0833, folio-yzu.4). "Decodes without error" proves nothing: Windows-1252 accepts
/// almost any bytes, and UTF-16 almost any even number of them. So detection, which the preview uses, decides, and the tab's encoding
/// counts only where both agree or detection had to guess.
/// </summary>
/// <param name="Kind">Which reading to use, or that the user has to say.</param>
/// <param name="Detected">The text by the detection rules, or null when they take the bytes for binary data.</param>
/// <param name="InTabEncoding">The text in the tab's encoding, or null when the bytes are not valid in it.</param>
public sealed record VersionReading(VersionReadingKind Kind, TextDocument? Detected, TextDocument? InTabEncoding)
{
    /// <summary>True when detection could not read every byte (<see cref="Detected"/> has replacement characters).</summary>
    public bool IsDetectedLossy => Detected?.ReadOnlyReason == ReadOnlyReason.InvalidEncodedData;

    /// <summary>Reads <paramref name="bytes"/> both ways. CPU-bound for large versions: call it off the UI thread.</summary>
    public static VersionReading Of(ReadOnlySpan<byte> bytes, DocumentEncoding tabEncoding)
    {
        ArgumentNullException.ThrowIfNull(tabEncoding);
        TextDocument? detected = DocumentCodec.Decode(bytes).Document;
        TextDocument? inTab = DocumentCodec.Decode(bytes, options: new DocumentLoadOptions { ForcedEncoding = tabEncoding.Kind }).Document;
        if (inTab?.ReadOnlyReason == ReadOnlyReason.InvalidEncodedData)
        {
            inTab = null;
        }

        bool lossy = detected?.ReadOnlyReason == ReadOnlyReason.InvalidEncodedData;
        VersionReadingKind kind = (detected, inTab) switch
        {
            (null, null) => VersionReadingKind.NotText,
            (_, null) => VersionReadingKind.NotValidInTab,
            ({ } a, { } b) when !lossy && string.Equals(a.Text, b.Text, StringComparison.Ordinal) => VersionReadingKind.Same,
            (null, _) => VersionReadingKind.Ambiguous,
            _ when lossy => VersionReadingKind.Ambiguous,

            // Windows-1252 is what detection falls back to. A tab whose files start with a byte order mark is no rival: these bytes have none.
            ({ Encoding.Kind: TextEncodingKind.Windows1252 }, _) when !tabEncoding.HasBom => VersionReadingKind.Ambiguous,
            _ => VersionReadingKind.OwnEncoding,
        };
        return new VersionReading(kind, detected, inTab);
    }
}
