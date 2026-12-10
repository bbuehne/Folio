using System.Text.Json;
using Folio.Core.Bridge.Protocol;
using Folio.Core.Documents;
using Folio.Core.Session;
using WireViewMode = Folio.Core.Bridge.Protocol.ViewMode;

namespace Folio.ViewModels.Editor;

/// <summary>
/// Maps between the editor page's <see cref="EditorViewState"/> (<c>view.state</c>, <c>doc.open.viewState</c>) and the
/// session's <see cref="TabViewState"/> (ADR 0131): caret line/column and first visible line go to the typed fields (the
/// status bar and other views read them); the full page state is kept as JSON in the <see cref="MonacoBlob"/> blob, so
/// selections, scroll position and zoom come back exactly.
/// </summary>
public static class EditorViewStates
{
    /// <summary>Key of the editor page's state in <see cref="TabViewState.Blobs"/>.</summary>
    public const string MonacoBlob = "monaco";

    /// <summary>The session state for a page report. Other views' blobs in <paramref name="previous"/> are kept.</summary>
    public static TabViewState ToTabViewState(EditorViewState state, TabViewState previous)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(previous);
        var blobs = new Dictionary<string, string>(previous.Blobs, StringComparer.Ordinal)
        {
            [MonacoBlob] = JsonSerializer.Serialize(state, BridgeJsonContext.Default.EditorViewState),
        };
        return new TabViewState
        {
            CaretLine = ClampToInt(state.Cursor.Line),
            CaretColumn = ClampToInt(state.Cursor.Column),
            FirstVisibleLine = ClampToInt(state.FirstVisibleLine),
            Blobs = blobs,
        };
    }

    /// <summary>
    /// The state to restore with <c>doc.open</c>: the saved page state if there is a readable one; else one built from
    /// the caret and first visible line; else, when the zoom setting is not 1, a state carrying only that zoom; else null
    /// (the page starts at the top with zoom 1).
    /// </summary>
    public static EditorViewState? ToEditorViewState(TabViewState state, double defaultZoom)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Blobs.TryGetValue(MonacoBlob, out string? json) && TryParse(json) is { } saved)
        {
            return saved;
        }

        if (state.CaretLine is not { } line)
        {
            return defaultZoom == 1.0 ? null : Build(1, 1, 1, defaultZoom);
        }

        return Build(line, state.CaretColumn ?? 1, state.FirstVisibleLine ?? line, defaultZoom);
    }

    /// <summary>
    /// The text of the editor's primary selection as last reported in <paramref name="state"/> (the <see cref="MonacoBlob"/>),
    /// when it is not empty and lies on one line of <paramref name="document"/>; else null. Seeds Find in Files (folio-y2u.6).
    /// The report is throttled by the page, so a selection made a moment ago may not be in it yet (ADR 0504).
    /// </summary>
    public static string? SingleLineSelectionText(TabViewState state, TextDocument document)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(document);
        if (!state.Blobs.TryGetValue(MonacoBlob, out string? json) || TryParse(json) is not { Selections.Count: > 0 } saved)
        {
            return null;
        }

        Selection selection = saved.Selections[0];
        if (selection.Anchor.Line != selection.Active.Line || selection.Anchor.Line < 1 || selection.Anchor.Line > document.LineCount)
        {
            return null;
        }

        ReadOnlySpan<char> line = document.GetLineContent((int)selection.Anchor.Line);
        long from = Math.Min(selection.Anchor.Column, selection.Active.Column) - 1;
        long to = Math.Max(selection.Anchor.Column, selection.Active.Column) - 1;
        if (from < 0 || to > line.Length || from == to)
        {
            return null;
        }

        return line[(int)from..(int)to].ToString();
    }

    /// <summary>True when both describe the same page state (the session is not touched for a repeat report).</summary>
    public static bool SameEditorState(TabViewState a, TabViewState b) =>
        a.CaretLine == b.CaretLine
        && a.CaretColumn == b.CaretColumn
        && a.FirstVisibleLine == b.FirstVisibleLine
        && string.Equals(a.Blobs.GetValueOrDefault(MonacoBlob), b.Blobs.GetValueOrDefault(MonacoBlob), StringComparison.Ordinal);

    private static EditorViewState Build(int line, int column, int firstVisibleLine, double zoom)
    {
        var caret = new Position { Line = Math.Max(1, line), Column = Math.Max(1, column) };
        return new EditorViewState
        {
            Cursor = caret,
            Selections = [new Selection { Anchor = caret, Active = caret }],
            FirstVisibleLine = Math.Max(1, firstVisibleLine),
            ScrollTop = 0,
            Zoom = zoom,
            ViewMode = WireViewMode.Raw,
        };
    }

    private static EditorViewState? TryParse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, BridgeJsonContext.Default.EditorViewState);
        }
        catch (JsonException)
        {
            // An unreadable blob (older format, hand-edited session) is ignored, not fatal.
            return null;
        }
    }

    private static int? ClampToInt(long value) => value is >= 1 and <= int.MaxValue ? (int)value : null;
}
