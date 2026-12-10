using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Folio.App.Wpf.Dialogs;

/// <summary>One button of a <see cref="ShellDialog"/>.</summary>
/// <param name="Text">Label with an access key (<c>_Save</c>).</param>
/// <param name="AutomationId">Stable UI Automation id.</param>
/// <param name="Result">Value returned when the button is pressed.</param>
/// <param name="IsDefault">Pressed by Enter.</param>
/// <param name="IsCancel">Pressed by Escape and by closing the dialog.</param>
internal sealed record DialogButton(string Text, string AutomationId, object Result, bool IsDefault = false, bool IsCancel = false);

/// <summary>
/// A small themed modal dialog: a message, an optional list (the documents of the unsaved-changes prompt) and
/// buttons with custom labels, which <see cref="MessageBox"/> cannot do ("Save", "Don't save"). Built in code so
/// the Fluent theme styles it like the rest of the shell.
/// </summary>
internal sealed class ShellDialog : Window
{
    private readonly object _cancelResult;

    private ShellDialog(string title, string message, IReadOnlyList<string>? items, IReadOnlyList<DialogButton> buttons, bool stackButtons)
    {
        _cancelResult = buttons.Single(b => b.IsCancel).Result;
        Result = _cancelResult;

        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        MaxWidth = 560;
        AutomationProperties.SetAutomationId(this, "ShellDialog");
        SetResourceReference(BackgroundProperty, "ApplicationBackgroundBrush");

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetAutomationId(text, "DialogMessage");
        root.Children.Add(text);

        if (items is { Count: > 0 })
        {
            var list = new ItemsControl { ItemsSource = items, Margin = new Thickness(12, 0, 0, 12), Focusable = false };
            AutomationProperties.SetAutomationId(list, "DialogItems");
            AutomationProperties.SetName(list, "Documents");
            root.Children.Add(list);
        }

        // A short list of choices (encoding and line-ending pickers) reads better as a column; prompts keep the usual row.
        var buttonRow = stackButtons
            ? new StackPanel { Orientation = Orientation.Vertical, MinWidth = 380, Margin = new Thickness(0, 8, 0, 0) }
            : new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        foreach (DialogButton spec in buttons)
        {
            var button = new Button
            {
                Content = spec.Text,
                IsDefault = spec.IsDefault,
                IsCancel = spec.IsCancel,
                MinWidth = 96,
                Margin = stackButtons ? new Thickness(0, 0, 0, 6) : new Thickness(8, 0, 0, 0),
            };
            AutomationProperties.SetAutomationId(button, spec.AutomationId);
            if (stackButtons)
            {
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.Padding = new Thickness(12, 5, 12, 5);
            }

            if (spec.IsDefault)
            {
                button.SetResourceReference(StyleProperty, "AccentButtonStyle");
            }

            button.Click += (_, _) =>
            {
                Result = spec.Result;
                DialogResult = true;
            };
            buttonRow.Children.Add(button);
        }

        root.Children.Add(buttonRow);
        Content = root;
    }

    /// <summary>The pressed button's result, or the cancel button's result when the dialog was dismissed.</summary>
    public object Result { get; private set; }

    /// <summary>The dialog that is open now (the newest when dialogs nest), or null. UI thread only. For the automation
    /// channel, which captures and dismisses a dialog it cannot reach any other way (ADR 0110).</summary>
    public static ShellDialog? Current { get; private set; }

    /// <summary>Raised on the UI thread when a dialog has loaded (its first layout is done). UI thread only.</summary>
    public static event EventHandler<ShellDialog>? DialogLoaded;

    /// <summary>Closes the dialog as if it was cancelled (Escape): <see cref="Result"/> stays the cancel button's.</summary>
    public void Dismiss() => DialogResult = false;

    /// <summary>Shows the dialog modally over <paramref name="owner"/> (if any) and returns the chosen result.</summary>
    public static object Show(Window? owner, string title, string message, IReadOnlyList<string>? items, IReadOnlyList<DialogButton> buttons, bool stackButtons = false)
    {
        var dialog = new ShellDialog(title, message, items, buttons, stackButtons);
        if (owner is { IsLoaded: true })
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        Services.ShellActivation.PrepareToShow(dialog);
        ShellDialog? outer = Current;
        Current = dialog;
        dialog.Loaded += (_, _) => DialogLoaded?.Invoke(null, dialog);
        try
        {
            return dialog.ShowDialog() == true ? dialog.Result : dialog._cancelResult;
        }
        finally
        {
            Current = outer;
        }
    }
}
