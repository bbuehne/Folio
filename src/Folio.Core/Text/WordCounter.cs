namespace Folio.Core.Text;

/// <summary>
/// The status bar's word count (SPEC 5.10). A word is a run of non-whitespace characters that contains at least one letter
/// or digit, so Markdown markers (<c>#</c>, <c>---</c>, <c>-</c>, <c>|</c>) do not count, and <c>don't</c>, <c>well-known</c>
/// and <c>3.14</c> are one word each. Scripts written without spaces (Chinese, Japanese) count one word per space-separated
/// run, which undercounts; the figure is an indication, not a typesetting count. One pass, no allocation, so it is cheap
/// enough to run off the UI thread for very large documents.
/// </summary>
public static class WordCounter
{
    /// <summary>Counts the words in <paramref name="text"/>.</summary>
    public static int Count(ReadOnlySpan<char> text)
    {
        int words = 0;
        bool inToken = false;
        bool tokenHasWordChar = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                if (inToken && tokenHasWordChar)
                {
                    words++;
                }

                inToken = false;
                tokenHasWordChar = false;
            }
            else
            {
                inToken = true;
                tokenHasWordChar |= char.IsLetterOrDigit(c);
            }
        }

        if (inToken && tokenHasWordChar)
        {
            words++;
        }

        return words;
    }
}
