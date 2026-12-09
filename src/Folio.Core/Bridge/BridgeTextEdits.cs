using Folio.Core.Bridge.Protocol;
using DocumentEdit = Folio.Core.Documents.TextEdit;
using WireEdit = Folio.Core.Bridge.Protocol.TextEdit;

namespace Folio.Core.Bridge;

/// <summary>
/// Converts between the bridge's <see cref="WireEdit"/> and Core's <see cref="DocumentEdit"/>.
/// Both use Monaco coordinates (1-based, UTF-16 columns, end exclusive). A <c>doc.changed</c>
/// batch maps one to one and keeps its order: Monaco reports old ranges, non-overlapping, end of
/// document first, which is exactly what <c>TextDocument.ApplyEdits</c> takes (ADR 0049).
/// </summary>
public static class BridgeTextEdits
{
    /// <summary>Maps a wire batch to document edits.</summary>
    /// <exception cref="BridgeException"><see cref="ErrorCode.BadRequest"/> if a position is below 1 or beyond <see cref="int.MaxValue"/>.</exception>
    public static IReadOnlyList<DocumentEdit> ToDocumentEdits(IReadOnlyList<WireEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        var result = new DocumentEdit[edits.Count];
        for (int i = 0; i < edits.Count; i++)
        {
            TextRange range = edits[i].Range;
            result[i] = new DocumentEdit(
                Position(range.StartLine, i), Position(range.StartColumn, i),
                Position(range.EndLine, i), Position(range.EndColumn, i),
                edits[i].Text);
        }

        return result;
    }

    /// <summary>Maps document edits to a wire batch (for <c>doc.applyEdits</c>).</summary>
    public static IReadOnlyList<WireEdit> ToWireEdits(IReadOnlyList<DocumentEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        return edits.Select(e => new WireEdit
        {
            Range = new TextRange
            {
                StartLine = e.StartLine,
                StartColumn = e.StartColumn,
                EndLine = e.EndLine,
                EndColumn = e.EndColumn,
            },
            Text = e.Text,
        }).ToArray();
    }

    private static int Position(long value, int index) =>
        value is >= 1 and <= int.MaxValue
            ? (int)value
            : throw new BridgeException(ErrorCode.BadRequest, $"Edit {index} has position {value}, outside 1..{int.MaxValue}.");
}
