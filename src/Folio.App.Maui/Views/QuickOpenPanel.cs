using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.QuickOpen;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>Go to File: a box for part of a name, and the files that fit. The view model is disposed when the panel closes.</summary>
internal sealed class QuickOpenPanel : ChoicePanel
{
    private readonly QuickOpenViewModel _model;
    private readonly Func<Func<Task>, string, Task> _open;

    /// <param name="model">What is listed.</param>
    /// <param name="open">Runs the opening of a file (its path), and sees to what is typed meanwhile.</param>
    /// <param name="log">For what goes wrong.</param>
    public QuickOpenPanel(QuickOpenViewModel model, Func<Func<Task>, string, Task> open, ILogger log)
        : base("QuickOpen", "Go to file", "Type part of a file name or path. Up and Down choose, Return opens, Escape closes.", "Files",
            model.CanOpenFolder ? "Open Folder…" : null, log)
    {
        _model = model;
        _open = open;
        Table.RegisterClassForCellReuse(typeof(QuickOpenRow), QuickOpenRow.Key);
        model.CloseRequested += OnCloseRequested;
        model.PropertyChanged += OnModelChanged;
    }

    protected override int Count => _model.Items.Count;

    protected override int Chosen
    {
        get => _model.SelectedItem is { } item ? _model.Items.ToList().FindIndex(i => ReferenceEquals(i, item)) : -1;
        set => _model.SelectedItem = _model.Items[value];
    }

    protected override string? ChosenName => _model.SelectedItem?.AccessibleName;

    protected override string Status => _model.StatusText;

    protected override void Search(string text) => _model.Query = text;

    protected override void Move(int rows) => _model.MoveSelection(rows);

    protected override void Choose()
    {
        if (_model.SelectedItem is not { } item) return;
        Run(() => _open(_model.OpenSelectedAsync, item.FullPath), "Opening a file from Go to File failed");
    }

    protected override void ButtonPressed() => Run(_model.OpenFolderAsync, "Open Folder from Go to File failed");

    protected override UITableViewCell CellFor(NSIndexPath path)
    {
        var cell = (QuickOpenRow)Table.DequeueReusableCell(QuickOpenRow.Key, path);
        cell.Show(_model.Items[path.Row], () => Press(path.Row));
        return cell;
    }

    protected override void Leave()
    {
        _model.CloseRequested -= OnCloseRequested;
        _model.PropertyChanged -= OnModelChanged;
        _model.Dispose();
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(QuickOpenViewModel.Items):
                ShowLines();
                break;
            case nameof(QuickOpenViewModel.SelectedItem):
                ShowChosen();
                break;
            case nameof(QuickOpenViewModel.StatusText):
                ShowStatus();
                break;
        }
    }
}

/// <summary>One file: its name over its folder, the matched letters bold.</summary>
internal sealed class QuickOpenRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(QuickOpenRow));

    private readonly UILabel _name = new() { TextColor = UIColor.Label, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private readonly UILabel _directory = new() { TextColor = UIColor.SecondaryLabel, LineBreakMode = UILineBreakMode.MiddleTruncation };
    private Action? _press;

    [Export("initWithStyle:reuseIdentifier:")]
    public QuickOpenRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        ContentView.AddSubviews(_name, _directory);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public void Show(QuickOpenItem item, Action press)
    {
        _press = press;
        _name.AttributedText = Marked(item.NameSegments, 14);
        _directory.AttributedText = Marked(item.DirectorySegments, 12);
        _directory.Hidden = item.Directory.Length == 0;
        AccessibilityLabel = item.AccessibleName;
        SetNeedsLayout();
    }

    public override bool AccessibilityActivate()
    {
        if (_press is not { } press) return false;
        press();
        return true;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        CGRect room = ContentView.Bounds.Inset(16, 4);
        nfloat name = _directory.Hidden ? room.Height : 20;
        _name.Frame = new CGRect(room.X, room.Y, room.Width, name);
        _directory.Frame = new CGRect(room.X, room.Y + 20, room.Width, room.Height - 20);
    }

    private static NSAttributedString Marked(IReadOnlyList<TextSegment> segments, nfloat size)
    {
        var text = new NSMutableAttributedString();
        foreach (TextSegment segment in segments)
        {
            text.Append(new NSAttributedString(segment.Text, font: segment.IsMatch ? UIFont.BoldSystemFontOfSize(size) : UIFont.SystemFontOfSize(size)));
        }

        return text;
    }
}
