namespace Folio.ViewModels.Search;

/// <summary>
/// The slice of a Replace in Files preview line that a row shows (folio-0ih): the narrow panel clips, so the row keeps a window
/// centred on the change: a few words before it, the matched and replacement text (each cut when long) and as much of the
/// rest of the line as the budget leaves, with an ellipsis wherever text is left out. The full line stays in the tooltip and
/// the accessible text. Pure and UI-free so it is unit tested; WPF only binds the four parts.
/// </summary>
/// <param name="Prefix">Text before the change, without indentation.</param>
/// <param name="Removed">The matched text (struck out).</param>
/// <param name="Inserted">The replacement (highlighted).</param>
/// <param name="Suffix">Text after the change.</param>
public sealed record ReplacePreviewWindow(string Prefix, string Removed, string Inserted, string Suffix)
{
    /// <summary>Most characters of the whole row (before the ellipses of the suffix).</summary>
    public const int Budget = 64;

    /// <summary>Most characters of the matched text and of the replacement each.</summary>
    public const int MaxSpan = 20;

    /// <summary>Fewest characters of the suffix kept (when the line has that many).</summary>
    public const int MinSuffix = 8;

    private const string Ellipsis = "…";

    /// <summary>Makes the window of a line given as its four parts (<c>ReplacePreview</c>).</summary>
    public static ReplacePreviewWindow Create(string prefix, string removed, string inserted, string suffix)
    {
        string before = KeepEnd(Plain(prefix).TrimStart(), FindInFilesMatchViewModel.KeptContextBefore);
        string cutRemoved = CutEnd(Plain(removed), MaxSpan);
        string cutInserted = CutEnd(Plain(inserted), MaxSpan);
        int room = Math.Max(MinSuffix, Budget - before.Length - cutRemoved.Length - cutInserted.Length);
        return new ReplacePreviewWindow(before, cutRemoved, cutInserted, CutEnd(Plain(suffix), room));
    }

    /// <summary>A tab is shown as one space (a tab stop would widen the clipped row unpredictably).</summary>
    private static string Plain(string text) => text.Replace('\t', ' ');

    /// <summary>The last <paramref name="keep"/> characters, from a word start when there is one, after an ellipsis.</summary>
    private static string KeepEnd(string text, int keep)
    {
        if (text.Length <= keep + 6)
        {
            return text;
        }

        int skip = text.Length - keep;
        int space = text.IndexOf(' ', skip);
        skip = space >= 0 && space < text.Length - 1 ? space + 1 : skip + (char.IsLowSurrogate(text[skip]) ? 1 : 0);
        return Ellipsis + text[skip..];
    }

    /// <summary>The first <paramref name="max"/> characters (never half a surrogate pair), then an ellipsis when cut.</summary>
    private static string CutEnd(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        int end = max - 1;
        if (end > 0 && char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return text[..end] + Ellipsis;
    }
}
