using System.Text.Json;
using Folio.App.Wpf.WebHost;
using Folio.Core.Preview;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The isolated HTML view's copy (folio-u6y.8, ADR 0623) without a window or a browser: the DevTools messages that read the
/// selection in an isolated world carry only Folio's constant script and the browser's own ids, the answers are read
/// defensively, Ctrl+C and Ctrl+Insert become Folio's copy (once per press), and the browser's Copy menu item is replaced.
/// The copy through a real WebView2 and the real clipboard is CI-only (see <c>RichClipboardPasteTests</c>).
/// </summary>
public sealed class HtmlViewCopyTests
{
    [Fact]
    public void The_frame_and_context_ids_are_read_from_the_browsers_answers_only_when_well_formed()
    {
        Assert.Equal("F1A2", UserContentCopy.FrameId("{\"frameTree\":{\"frame\":{\"id\":\"F1A2\",\"url\":\"https://x.folio-user.invalid/\"}}}"));
        Assert.Null(UserContentCopy.FrameId("{\"frameTree\":{\"frame\":{\"id\":7}}}"));
        Assert.Null(UserContentCopy.FrameId("not json"));
        Assert.Equal(42, UserContentCopy.ContextId("{\"executionContextId\":42}"));
        Assert.Null(UserContentCopy.ContextId("{\"executionContextId\":\"42\"}"));
        Assert.Null(UserContentCopy.ContextId("[]"));
    }

    [Fact]
    public void The_isolated_world_has_no_universal_access_and_the_evaluation_runs_the_constant_script_in_it()
    {
        using JsonDocument world = JsonDocument.Parse(UserContentCopy.IsolatedWorldCall("F\"1"));
        Assert.Equal("F\"1", world.RootElement.GetProperty("frameId").GetString()); // a JSON value, never script text
        Assert.Equal(UserContentCopy.WorldName, world.RootElement.GetProperty("worldName").GetString());
        Assert.False(world.RootElement.GetProperty("grantUniveralAccess").GetBoolean());

        using JsonDocument call = JsonDocument.Parse(UserContentCopy.EvaluateCall(9));
        Assert.Equal(UserContentScripts.ReadSelection, call.RootElement.GetProperty("expression").GetString());
        Assert.Equal(9, call.RootElement.GetProperty("contextId").GetInt32());
        Assert.True(call.RootElement.GetProperty("returnByValue").GetBoolean());
        Assert.False(call.RootElement.TryGetProperty("includeCommandLineAPI", out _));

        // Edit > Select All (ADR 0851) runs its own constant the same way, in the same world, with the same options.
        using JsonDocument selectAll = JsonDocument.Parse(UserContentCopy.EvaluateCall(9, UserContentScripts.SelectAll));
        Assert.Equal(UserContentScripts.SelectAll, selectAll.RootElement.GetProperty("expression").GetString());
        Assert.Equal(9, selectAll.RootElement.GetProperty("contextId").GetInt32());
        Assert.True(selectAll.RootElement.GetProperty("returnByValue").GetBoolean());
        Assert.Equal("true", UserContentCopy.EvaluateValue("{\"result\":{\"type\":\"boolean\",\"value\":true}}"));
    }

    [Fact]
    public void The_scripts_value_is_returned_as_json_and_an_exception_gives_nothing()
    {
        Assert.Equal("{\"kind\":\"none\"}", UserContentCopy.EvaluateValue("{\"result\":{\"type\":\"object\",\"value\":{\"kind\":\"none\"}}}"));
        Assert.Null(UserContentCopy.EvaluateValue("{\"result\":{\"type\":\"object\"},\"exceptionDetails\":{\"text\":\"Uncaught\"}}"));
        Assert.Null(UserContentCopy.EvaluateValue("{\"result\":{\"type\":\"undefined\"}}"));
        Assert.Null(UserContentCopy.EvaluateValue(""));
    }

    [Fact]
    public void The_browsers_copy_item_is_replaced_in_place_and_nothing_else_changes()
    {
        var items = new List<string> { "cut", "copy", "paste", "selectAll" };
        Assert.True(UserContentCopy.ReplaceCopy(items, static i => i, "folio-copy"));
        Assert.Equal(["cut", "folio-copy", "paste", "selectAll"], items);

        var noSelection = new List<string> { "paste", "selectAll" };
        Assert.False(UserContentCopy.ReplaceCopy(noSelection, static i => i, "folio-copy"));
        Assert.Equal(["paste", "selectAll"], noSelection);
    }

    [Fact]
    public void Ctrl_c_and_ctrl_insert_are_folios_copy_once_per_press_and_other_copy_keys_stay_the_pages()
    {
        var keys = new HtmlViewKeys([]);
        static AcceleratorKey Down(int vk, bool ctrl = false, bool shift = false, bool alt = false, bool repeat = false) =>
            new(CoreWebView2KeyEventKind.KeyDown, vk, repeat, Alt: alt, Ctrl: ctrl, Shift: shift, Win: false);
        static AcceleratorKey Up(int vk) =>
            new(CoreWebView2KeyEventKind.KeyUp, vk, IsRepeat: false, Alt: false, Ctrl: false, Shift: false, Win: false);

        Assert.Equal(HtmlKeyAction.Copy, keys.Route(Down(0x43, ctrl: true)).Action);
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Down(0x43, ctrl: true, repeat: true)).Action); // held: one copy
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x43)).Action);
        Assert.Equal(HtmlKeyAction.Copy, keys.Route(Down(0x2D, ctrl: true)).Action);
        Assert.Equal(HtmlKeyAction.Swallow, keys.Route(Up(0x2D)).Action);

        Assert.False(keys.Route(Down(0x43)).Handled);                         // C: typing
        Assert.False(keys.Route(Down(0x43, ctrl: true, shift: true)).Handled); // Ctrl+Shift+C: not copy
        Assert.False(keys.Route(Down(0x58, ctrl: true)).Handled);             // Ctrl+X: cut stays in the page's fields
        Assert.False(keys.Route(Down(0x56, ctrl: true)).Handled);             // Ctrl+V: paste into the page's fields
        Assert.False(keys.Route(Down(0x2D, shift: true)).Handled);            // Shift+Insert: paste
    }
}
