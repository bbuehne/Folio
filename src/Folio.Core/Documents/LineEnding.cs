namespace Folio.Core.Documents;

/// <summary>The terminator of one line. The last line of a document never has one.</summary>
public enum LineEnding
{
    /// <summary>No terminator (only the last line of a document).</summary>
    None = 0,

    /// <summary><c>\n</c></summary>
    Lf,

    /// <summary><c>\r\n</c></summary>
    CrLf,

    /// <summary><c>\r</c> on its own.</summary>
    Cr,
}

/// <summary>Summary of a document's line terminators, for the status bar.</summary>
public enum LineEndingStyle
{
    /// <summary>The document has no line terminators at all (empty or a single line).</summary>
    None = 0,
    Lf,
    CrLf,
    Cr,

    /// <summary>More than one kind of terminator is present. Each line keeps its own (ADR 0015).</summary>
    Mixed,
}

/// <summary>How many lines end with each terminator.</summary>
public readonly record struct LineEndingCounts(int Lf, int CrLf, int Cr)
{
    /// <summary>Total number of terminators (the line count minus one).</summary>
    public int Total => Lf + CrLf + Cr;

    /// <summary>The single kind present, <see cref="LineEndingStyle.Mixed"/>, or <see cref="LineEndingStyle.None"/>.</summary>
    public LineEndingStyle Style
    {
        get
        {
            int kinds = (Lf > 0 ? 1 : 0) + (CrLf > 0 ? 1 : 0) + (Cr > 0 ? 1 : 0);
            if (kinds == 0)
            {
                return LineEndingStyle.None;
            }

            if (kinds > 1)
            {
                return LineEndingStyle.Mixed;
            }

            return Lf > 0 ? LineEndingStyle.Lf : CrLf > 0 ? LineEndingStyle.CrLf : LineEndingStyle.Cr;
        }
    }

    /// <summary>
    /// The most frequent terminator, used for line breaks the user inserts (ADR 0015, ADR 0034).
    /// Ties prefer CRLF, then LF, then CR. With no terminators, returns <paramref name="fallback"/>.
    /// </summary>
    public LineEnding Dominant(LineEnding fallback)
    {
        if (Total == 0)
        {
            return fallback;
        }

        if (CrLf >= Lf && CrLf >= Cr)
        {
            return LineEnding.CrLf;
        }

        return Lf >= Cr ? LineEnding.Lf : LineEnding.Cr;
    }
}

/// <summary>Helpers for <see cref="LineEnding"/>.</summary>
public static class LineEndings
{
    /// <summary>The characters of the terminator (empty for <see cref="LineEnding.None"/>).</summary>
    public static string ToText(this LineEnding ending) => ending switch
    {
        LineEnding.None => string.Empty,
        LineEnding.Lf => "\n",
        LineEnding.CrLf => "\r\n",
        LineEnding.Cr => "\r",
        _ => throw new ArgumentOutOfRangeException(nameof(ending), ending, "Unknown line ending."),
    };
}
