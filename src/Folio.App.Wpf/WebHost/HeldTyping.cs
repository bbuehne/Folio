using System.Runtime.CompilerServices;
using System.Windows.Controls;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Puts what the page held behind a shortcut into the box that has the keyboard now (ADR 0887). The user typed it before anything
/// in the box, but it may arrive after the first keys there: so it goes in front of them, behind what was put there before. UI thread only.
/// </summary>
internal static class HeldTyping
{
    private static readonly ConditionalWeakTable<TextBox, StrongBox<int>> Lengths = [];

    /// <param name="text">Text, or U+0008 for Backspace, which takes back the last character put here.</param>
    public static void Put(TextBox box, string text)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(text);
        StrongBox<int> length = Lengths.GetOrCreateValue(box);
        int at = Math.Min(length.Value, box.Text.Length);
        int caret = box.CaretIndex;
        int removed = 0;
        if (text == "\b")
        {
            text = string.Empty;
            removed = at == 0 ? 0 : at > 1 && char.IsLowSurrogate(box.Text[at - 1]) ? 2 : 1;
        }
        else if (!box.AcceptsReturn)
        {
            text = string.Concat(text.Where(c => !char.IsControl(c)));
        }

        if (text.Length == 0 && removed == 0) return;
        box.Select(at - removed, removed);
        box.SelectedText = text;
        length.Value = at - removed + text.Length;
        box.CaretIndex = caret >= at ? caret - removed + text.Length : Math.Min(caret, length.Value);
    }

    /// <summary>The text of <paramref name="box"/> was taken: what is put there next stands at its start.</summary>
    public static void Reset(TextBox box) => Lengths.Remove(box);
}
