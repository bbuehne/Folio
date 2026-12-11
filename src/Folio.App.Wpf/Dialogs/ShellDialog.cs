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

/// <summary>A one-line text box in a <see cref="ShellDialog"/> (the workspace's name prompts, folio-y2u.1).</summary>
/// <param name="InitialText">Text in the box when the dialog opens.</param>
/// <param name="SelectionLength">Characters selected from the start; -1 selects all.</param>
/// <param name="Validate">Returns why the text cannot be used, or null; the default button is disabled while it fails.</param>
internal sealed record DialogTextInput(string InitialText, int SelectionLength, Func<string, string?>? Validate);

/// <summary>
/// A small themed modal dialog: a message, an optional list (the documents of the unsaved-changes prompt) and
/// buttons with custom labels, which <see cref="MessageBox"/> cannot do ("Save", "Don't save"). Built in code so
/// the Fluent theme styles it like the rest of the shell.
/// </summary>
internal sealed class ShellDialog : Window
{
    private readonly object _cancelResult;

    private readonly TextBox? _input;

    private ShellDialog(string title, string message, IReadOnlyList<string>? items, IReadOnlyList<DialogButton> buttons, bool stackButtons, DialogTextInput? input = null)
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

        TextBlock? error = null;
        if (input is not null)
        {
            _input = new TextBox { Text = input.InitialText, MinWidth = 380, Margin = new Thickness(0, 0, 0, 4) };
            AutomationProperties.SetAutomationId(_input, "DialogInput");
            AutomationProperties.SetName(_input, message);
            root.Children.Add(_input);
            error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
            error.SetResourceReference(TextBlock.ForegroundProperty, "SystemFillColorCriticalBrush");
            AutomationProperties.SetAutomationId(error, "DialogInputError");
            AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Polite);
            root.Children.Add(error);
            Loaded += (_, _) =>
            {
                // Keyboard focus calls SetFocus, which activates the dialog and takes the foreground, so no focus is moved in
                // no-activate mode (ADR 0114; UI tests set the text through the Value pattern).
                if (!Services.ShellActivation.IsQuiet)
                {
                    _input.Focus();
                }

                int length = input.SelectionLength < 0 ? _input.Text.Length : Math.Min(input.SelectionLength, _input.Text.Length);
                _input.Select(0, length);
            };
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
        Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734

        if (_input is not null && error is not null && input!.Validate is { } validate)
        {
            Button? accept = buttonRow.Children.OfType<Button>().FirstOrDefault(b => b.IsDefault);
            void Check()
            {
                string? problem = validate(_input.Text);
                error.Text = problem ?? string.Empty;
                error.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
                if (accept is not null)
                {
                    accept.IsEnabled = problem is null;
                }
            }

            _input.TextChanged += (_, _) => Check();
            Check();
        }
    }

    /// <summary>The text box's text when the dialog has one.</summary>
    public string? InputText => _input?.Text;

    /// <summary>
    /// Shows a dialog with a one-line text box; returns the text when the default button was pressed, or null when it was
    /// cancelled.
    /// </summary>
    public static string? ShowTextPrompt(Window? owner, string title, string message, DialogTextInput input, string confirmText)
    {
        var dialog = new ShellDialog(
            title,
            message,
            null,
            [
                new DialogButton(confirmText, "OkButton", true, IsDefault: true),
                new DialogButton("Cancel", "CancelButton", false, IsCancel: true),
            ],
            stackButtons: false,
            input);
        return ShowCore(dialog, owner) is true ? dialog.InputText : null;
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
        return ShowCore(new ShellDialog(title, message, items, buttons, stackButtons), owner);
    }

    private static object ShowCore(ShellDialog dialog, Window? owner)
    {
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
