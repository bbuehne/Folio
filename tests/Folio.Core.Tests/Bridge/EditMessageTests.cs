using System.Text.Json;
using Folio.Core.Bridge;
using Folio.Core.Bridge.Protocol;
using Xunit;

namespace Folio.Core.Tests.Bridge;

/// <summary>
/// The Edit menu's bridge messages (folio-tdo, ADR 0851): <c>editor.edit</c> is a host-to-page request, <c>view.state.edit</c> is
/// optional (an M1 page leaves it out), and the values a newer page may add read as the documented fallbacks. The golden envelopes
/// in tests/bridge-contract round-trip in <see cref="BridgeContractTests"/>; this pins the typed meaning.
/// </summary>
public sealed class EditMessageTests
{
    [Fact]
    public void Editor_edit_is_a_host_request_with_a_ten_second_timeout()
    {
        BridgeMessageType type = BridgeMessages.All["editor.edit"];
        Assert.Equal(Kind.Request, type.Kind);
        Assert.Equal(Direction.HostToPage, type.Direction);
        Assert.Same(BridgeMessages.EditorEdit, type);
        Assert.Equal(TimeSpan.FromSeconds(10), BridgeMessages.EditorEdit.Timeout);
    }

    [Fact]
    public void A_paste_request_carries_the_text_exactly_and_leaves_out_what_is_not_set()
    {
        var payload = new EditorEditPayload { DocId = "d1", Command = EditCommand.Paste, Text = "a\r\nb\u00e9\t" };
        string json = JsonSerializer.Serialize(payload, BridgeJsonContext.Default.EditorEditPayload);
        Assert.Equal("{\"docId\":\"d1\",\"command\":\"paste\",\"text\":\"a\\r\\nb\\u00E9\\t\"}", json);
        EditorEditPayload back = JsonSerializer.Deserialize(json, BridgeJsonContext.Default.EditorEditPayload)!;
        Assert.Equal(payload, back);
    }

    [Theory]
    [InlineData(EditCommand.Undo, "undo")]
    [InlineData(EditCommand.Redo, "redo")]
    [InlineData(EditCommand.Cut, "cut")]
    [InlineData(EditCommand.Copy, "copy")]
    [InlineData(EditCommand.Paste, "paste")]
    [InlineData(EditCommand.SelectAll, "selectAll")]
    public void Commands_have_their_wire_names(EditCommand command, string wire)
    {
        Assert.Equal(wire, command.ToWire());
        Assert.True(EditCommandWire.TryParse(wire, out EditCommand parsed));
        Assert.Equal(command, parsed);
    }

    [Fact]
    public void An_unknown_target_or_pane_from_a_newer_page_reads_as_the_fallback()
    {
        EditorEditResult result = JsonSerializer.Deserialize("{\"target\":\"somewhereNew\"}", BridgeJsonContext.Default.EditorEditResult)!;
        Assert.Equal(EditTarget.None, result.Target);
        EditorEditState state = JsonSerializer.Deserialize(
            "{\"pane\":\"outline\",\"canUndo\":true,\"canRedo\":false,\"readOnly\":false,\"hasSelection\":false}", BridgeJsonContext.Default.EditorEditState)!;
        Assert.Equal(EditPane.Editor, state.Pane);
    }

    [Fact]
    public void A_view_state_without_edit_is_an_m1_view_state()
    {
        const string json = "{\"docId\":\"d1\",\"state\":{\"cursor\":{\"line\":1,\"column\":1},\"selections\":[],\"firstVisibleLine\":1,\"scrollTop\":0,\"zoom\":1,\"viewMode\":\"raw\"}}";
        ViewStatePayload payload = JsonSerializer.Deserialize(json, BridgeJsonContext.Default.ViewStatePayload)!;
        Assert.Null(payload.Edit);
        Assert.DoesNotContain("edit", JsonSerializer.Serialize(payload, BridgeJsonContext.Default.ViewStatePayload), StringComparison.Ordinal);
    }
}
