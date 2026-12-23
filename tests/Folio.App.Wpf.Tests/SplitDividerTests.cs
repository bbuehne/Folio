using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.App.Wpf.Controls;
using Folio.ViewModels.Layout;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// The divider of an HTML or LaTeX tab in Split and the panel that lays out its two sides (folio-7kw.10, ADR 0877). No window and no
/// WebView2: the panel is measured and arranged on its own. Dragging with a real mouse is not covered here.
/// </summary>
public sealed class SplitDividerTests
{
    private const double Width = 1005; // 1000 for the two sides, 5 for the divider

    private static (EditorHostPanel Panel, Border Editor, Border Side) Create()
    {
        var panel = new EditorHostPanel();
        var editor = new Border();
        var side = new Border();
        Grid.SetColumn(side, EditorHostPanel.SideViewColumn);
        panel.Children.Add(editor);
        panel.Children.Add(side);
        return (panel, editor, side);
    }

    private static void Arrange(EditorHostPanel panel)
    {
        panel.Measure(new Size(Width, 400));
        panel.Arrange(new Rect(0, 0, Width, 400));
        panel.UpdateLayout();
    }

    [Fact]
    public void Split_shares_the_width_and_the_other_views_have_no_divider() => Sta.Run(() =>
    {
        (EditorHostPanel panel, Border editor, Border side) = Create();
        panel.SetColumns(editor: true, html: true);
        Arrange(panel);
        Assert.Equal((500, 500, 5), (editor.ActualWidth, side.ActualWidth, panel.Divider.ActualWidth));

        panel.SetColumns(editor: true, html: true, share: 0.3);
        Arrange(panel);
        Assert.Equal((300, 700), (Math.Round(editor.ActualWidth), Math.Round(side.ActualWidth)));

        panel.SetColumns(editor: false, html: true, share: 0.3);
        Arrange(panel);
        Assert.Equal(Visibility.Collapsed, panel.Divider.Visibility);
        Assert.Equal((0, Width), (editor.ActualWidth, side.ActualWidth));

        panel.SetColumns(editor: true, html: false, share: 0.3);
        Arrange(panel);
        Assert.Equal(Visibility.Collapsed, panel.Divider.Visibility);
        Assert.Equal((Width, 0), (editor.ActualWidth, side.ActualWidth));
    });

    [Fact]
    public void Moving_the_divider_resizes_both_sides_and_reports_the_share_and_showing_a_tab_does_not() => Sta.Run(() =>
    {
        (EditorHostPanel panel, Border editor, Border side) = Create();
        var moved = new List<double>();
        panel.ShareMoved += moved.Add;
        panel.SetColumns(editor: true, html: true, share: 0.4);
        Assert.Empty(moved);

        panel.Divider.MoveTo(0.7);
        panel.Divider.MoveTo(0.7);
        Arrange(panel);
        Assert.Equal([0.7], moved);
        Assert.Equal((700, 300), (Math.Round(editor.ActualWidth), Math.Round(side.ActualWidth)));

        panel.Divider.MoveTo(0.99);
        Assert.Equal([0.7, SplitShare.Maximum], moved);
    });

    [Fact]
    public void The_keys_are_those_of_the_divider_in_the_page()
    {
        Assert.Equal(0.48, SplitDivider.ShareFor(Key.Left, 0.5)!.Value, 6);
        Assert.Equal(0.52, SplitDivider.ShareFor(Key.Right, 0.5)!.Value, 6);
        Assert.Equal(SplitShare.Minimum, SplitDivider.ShareFor(Key.Home, 0.5));
        Assert.Equal(SplitShare.Maximum, SplitDivider.ShareFor(Key.End, 0.5));
        Assert.Equal(SplitShare.Default, SplitDivider.ShareFor(Key.Enter, 0.3));
        Assert.Null(SplitDivider.ShareFor(Key.Up, 0.5));
        Assert.Null(SplitDivider.ShareFor(Key.Tab, 0.5));
    }

    [Fact]
    public void A_screen_reader_finds_a_named_value_it_can_set() => Sta.Run(() =>
    {
        (EditorHostPanel panel, _, _) = Create();
        panel.SetColumns(editor: true, html: true);
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(panel.Divider);
        Assert.Equal("Resize editor and preview", peer.GetName());
        Assert.Equal("SplitDivider", peer.GetAutomationId());
        Assert.Equal(AutomationControlType.Thumb, peer.GetAutomationControlType());
        Assert.True(panel.Divider.Focusable);

        var value = Assert.IsAssignableFrom<IRangeValueProvider>(peer.GetPattern(PatternInterface.RangeValue));
        Assert.Equal((50, 15, 85, false), (value.Value, value.Minimum, value.Maximum, value.IsReadOnly));
        value.SetValue(25);
        Assert.Equal(25, value.Value);
        Assert.Equal(0.25, panel.Divider.Share);
        Assert.Throws<ArgumentOutOfRangeException>(() => value.SetValue(5));
    });
}
