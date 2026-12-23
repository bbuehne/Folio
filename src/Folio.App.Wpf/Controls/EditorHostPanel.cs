using System.Windows;
using System.Windows.Controls;
using Folio.App.Wpf.WebHost;
using Folio.ViewModels.Layout;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The area of a window where its tabs' editors live (ADR 0130). It sits in the tab content template; when loaded it
/// hands itself to the window's <see cref="WindowEditorHost"/>, which keeps every live editor of the window in it and
/// shows only the active tab's. The tab control reuses its content tree across tab switches, so the editors are not
/// re-parented when the user switches tabs; if WPF ever builds a new tree, the host moves them over.
/// </summary>
internal sealed class EditorHostPanel : Grid
{
    private readonly ColumnDefinition _editorColumn = new() { Width = new GridLength(1, GridUnitType.Star) };
    private readonly ColumnDefinition _htmlColumn = new() { Width = new GridLength(0) };
    private readonly SplitDivider _divider = new() { Visibility = Visibility.Collapsed };

    public EditorHostPanel()
    {
        // Every editor page in column 0; the divider of Split (ADR 0877); an HTML tab's isolated rendered view or a LaTeX tab's
        // PDF view in the last column (ADR 0406).
        ColumnDefinitions.Add(_editorColumn);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(_htmlColumn);
        SetColumn(_divider, 1);
        Children.Add(_divider);
        _divider.Moved += share =>
        {
            SetColumns(editor: true, html: true, share);
            ShareMoved?.Invoke(share);
        };
        Loaded += (_, _) => WindowEditorHost.Find(Window.GetWindow(this))?.AttachPanel(this);
    }

    /// <summary>The column of the view beside the editor.</summary>
    public const int SideViewColumn = 2;

    /// <summary>The user moved the divider of the tab that is shown; the argument is the editor's share (<see cref="SplitShare"/>).</summary>
    public event Action<double>? ShareMoved;

    /// <summary>The divider between the two sides (for tests).</summary>
    internal SplitDivider Divider => _divider;

    /// <summary>True while the editor column has width (for tests).</summary>
    internal bool EditorColumnShown => _editorColumn.Width.Value > 0;

    /// <summary>True while the HTML column has width (for tests).</summary>
    internal bool HtmlColumnShown => _htmlColumn.Width.Value > 0;

    /// <summary>Shares the width between the editor column and the HTML column: a hidden column gets zero width, two shown ones <paramref name="share"/> and the rest.</summary>
    public void SetColumns(bool editor, bool html, double share = SplitShare.Default)
    {
        bool isSplit = editor && html;
        _divider.Share = share;
        _divider.Visibility = isSplit ? Visibility.Visible : Visibility.Collapsed;
        _editorColumn.Width = editor ? new GridLength(isSplit ? _divider.Share : 1, GridUnitType.Star) : new GridLength(0);
        _htmlColumn.Width = html ? new GridLength(isSplit ? 1 - _divider.Share : 1, GridUnitType.Star) : new GridLength(0);
    }
}
