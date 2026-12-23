using System.Text;

namespace Folio.Core.Issues;

/// <summary>What every issue source does with the untrusted texts of a list (ADR 0880, 0882).</summary>
internal static class IssueText
{
    internal const int MaxTitleLength = 300;
    internal const int MaxStateLength = 30;

    internal static IssueState StateOf(string? status) => status switch
    {
        "open" => IssueState.Open,
        "in_progress" => IssueState.InProgress,
        "blocked" => IssueState.Blocked,
        "deferred" => IssueState.Deferred,
        "closed" => IssueState.Closed,
        _ => IssueState.Other,
    };

    /// <summary>One line; nothing that hides or reorders text.</summary>
    internal static string OneLine(string text, int maxLength = MaxTitleLength)
    {
        var builder = new StringBuilder(Math.Min(text.Length, maxLength + 1));
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (builder.Length >= maxLength)
            {
                return builder.ToString().TrimEnd() + "…";
            }

            bool isHidden = Rune.IsControl(rune) || rune.Value is 0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069) or 0x2028 or 0x2029;
            if (!isHidden)
            {
                builder.Append(rune.ToString());
            }
            else if (builder.Length > 0 && builder[^1] != ' ')
            {
                builder.Append(' ');
            }
        }

        return builder.ToString().Trim();
    }
}
