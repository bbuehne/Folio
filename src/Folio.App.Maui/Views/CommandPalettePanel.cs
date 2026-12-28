using System.ComponentModel;
using CoreGraphics;
using Folio.ViewModels.Commands;
using Foundation;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>The command palette, and Keyboard Shortcuts: a box for part of a name, and the commands that fit with their keys.</summary>
internal sealed class CommandPalettePanel : ChoicePanel
{
    private readonly CommandPaletteViewModel _model;

    public CommandPalettePanel(CommandPaletteViewModel model, ILogger log)
        : base("CommandPalette", model.ShortcutsOnly ? "Find a keyboard shortcut" : "Find a command",
            "Type part of a command's name. Up and Down choose, Return runs it, Escape closes.", model.ShortcutsOnly ? "Keyboard shortcuts" : "Commands", null, log)
    {
        _model = model;
        Table.RegisterClassForCellReuse(typeof(CommandRow), CommandRow.Key);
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

    /// <summary>The model closes the panel before the command runs, so the text has the keyboard by then.</summary>
    protected override void Choose() => Run(ChooseAsync, "Running a command from the palette failed");

    protected override UITableViewCell CellFor(NSIndexPath path)
    {
        var cell = (CommandRow)Table.DequeueReusableCell(CommandRow.Key, path);
        cell.Show(_model.Items[path.Row], () => Press(path.Row));
        return cell;
    }

    protected override void Leave()
    {
        _model.CloseRequested -= OnCloseRequested;
        _model.PropertyChanged -= OnModelChanged;
    }

    private async Task ChooseAsync()
    {
        if (await _model.RunSelectedAsync().ConfigureAwait(true) == CommandExecutionResult.Disabled) Say(_model.StatusText);
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CommandPaletteViewModel.Items):
                ShowLines();
                break;
            case nameof(CommandPaletteViewModel.SelectedItem):
                ShowChosen();
                break;
            case nameof(CommandPaletteViewModel.StatusText):
                ShowStatus();
                break;
        }
    }
}

/// <summary>One command: its name over its group, and its keys at the right. One that cannot run now is grey.</summary>
internal sealed class CommandRow : UITableViewCell
{
    public static readonly NSString Key = new(nameof(CommandRow));

    private readonly UILabel _name = new() { Font = UIFont.SystemFontOfSize(14)!, LineBreakMode = UILineBreakMode.TailTruncation };
    private readonly UILabel _group = new() { Font = UIFont.SystemFontOfSize(12)!, TextColor = UIColor.SecondaryLabel };
    private readonly UILabel _keys = new() { Font = UIFont.SystemFontOfSize(14)!, TextAlignment = UITextAlignment.Right };
    private Action? _press;

    [Export("initWithStyle:reuseIdentifier:")]
    public CommandRow(UITableViewCellStyle style, NSString key)
        : base(style, key)
    {
        BackgroundColor = UIColor.Clear;
        SelectedBackgroundView = new UIView { BackgroundColor = FolderRow.Chosen };
        ContentView.AddSubviews(_name, _group, _keys);
        IsAccessibilityElement = true;
    }

    public void Show(PaletteItem item, Action press)
    {
        _press = press;
        _name.Text = item.DisplayName;
        _group.Text = item.IsEnabled ? item.Category : $"{item.Category}, unavailable now";
        _keys.Text = item.GestureText;
        _name.TextColor = _keys.TextColor = item.IsEnabled ? UIColor.Label : UIColor.SecondaryLabel;
        AccessibilityLabel = item.AccessibleName;
        AccessibilityTraits = item.IsEnabled ? UIAccessibilityTrait.Button : UIAccessibilityTrait.Button | UIAccessibilityTrait.NotEnabled;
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
        nfloat keys = NMath.Min(_keys.SizeThatFits(room.Size).Width, room.Width / 2);
        _keys.Frame = new CGRect(room.Right - keys, room.Y, keys, room.Height);
        nfloat text = room.Width - keys - 12;
        _name.Frame = new CGRect(room.X, room.Y, text, 20);
        _group.Frame = new CGRect(room.X, room.Y + 20, text, room.Height - 20);
    }
}
