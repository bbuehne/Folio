using System.Diagnostics;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The characters that arrive while the keyboard goes from a box for early keys to the page (ADR 0887). Only then does the shell know that
/// they belong into the text: at other times the page's find box or its rendered view may be what gets the keyboard. UI thread only.
/// </summary>
internal sealed class KeysOnTheWay
{
    /// <summary>The page normally has the keyboard after a few milliseconds; from then on nothing arrives here.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    private object? _session;
    private long _since;
    private char _high;

    /// <summary>The page of <paramref name="session"/> (a bridge session) is about to get the keyboard.</summary>
    public void Expect(object session)
    {
        _session = session;
        _since = Stopwatch.GetTimestamp();
        _high = default;
    }

    /// <summary>The text to enter for <paramref name="character"/>, or null: not expected, a control character, or half of a pair.</summary>
    public string? Take(object session, char character)
    {
        if (!ReferenceEquals(session, _session) || Stopwatch.GetElapsedTime(_since) > Limit) return null;
        char high = _high;
        _high = default;
        if (char.IsHighSurrogate(character))
        {
            _high = character;
            return null;
        }

        if (char.IsLowSurrogate(character)) return high == default ? null : new string([high, character]);
        if (character == '\r') return "\n";
        return char.IsControl(character) && character != '\t' ? null : character.ToString();
    }
}
