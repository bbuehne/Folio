using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using Folio.App.Wpf.Interop;


namespace Folio.App.Wpf.Dialogs;

/// <summary>One button of a <see cref="ShellDialog"/>.</summary>
/// <param name="Text">Label with an access key (<c>_Save</c>).</param>
/// <param name="AutomationId">Stable UI Automation id.</param>
/// <param name="Result">Value returned when the button is pressed.</param>
/// <param name="IsDefault">Pressed by Enter.</param>
/// <param name="IsCancel">Pressed by Escape and by closing the dialog.</param>
internal sealed record DialogButton(string Text, string AutomationId, object Result, bool IsDefault = false, bool IsCancel = false)
{
    /// <summary>
    /// True for a button that must not be pressed by accident (ADR 0857): <see cref="Text"/> is shown as it is, with no access key,
    /// and the button is enabled only once the dialog has been on screen for <see cref="ShellDialog.GuardTime"/>.
    /// </summary>
    public bool IsGuarded { get; init; }
}

/// <summary>An address a <see cref="ShellDialog"/> asks about (ADR 0857).</summary>
/// <param name="Heading">The part to look at first, shown large: the site or the recipient.</param>
/// <param name="Address">The whole address, in a read-only box that scrolls and can be selected and copied.</param>
internal sealed record DialogAddress(string Heading, string Address);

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
    /// <summary>How long a guarded button stays disabled after the dialog appeared, so that a second click meant for the page behind it does nothing.</summary>
    internal static readonly TimeSpan GuardTime = TimeSpan.FromMilliseconds(700);

    private readonly object _cancelResult;

    private readonly TextBox? _input;

    /// <summary>True for a dialog whose list can shrink: its height is limited to the screen's.</summary>
    private readonly bool _fitsScreen;

    private ShellDialog(string title, string message, IReadOnlyList<string>? items, IReadOnlyList<DialogButton> buttons, bool stackButtons, DialogTextInput? input = null, DialogAddress? address = null)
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

        bool hasItems = items is { Count: > 0 };
        Panel root = hasItems ? new Grid { Margin = new Thickness(24, 20, 24, 20) } : new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        var text = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetAutomationId(text, "DialogMessage");
        root.Children.Add(text);

        if (hasItems)
        {
            var list = new ItemsControl { ItemsSource = items, Margin = new Thickness(12, 0, 0, 0), Focusable = false };
            AutomationProperties.SetAutomationId(list, "DialogItems");
            AutomationProperties.SetName(list, "Documents");
            root.Children.Add(ScrollerFor(list));
        }

        if (address is not null)
        {
            var heading = new TextBlock
            {
                Text = address.Heading,
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 120,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 8),
            };
            AutomationProperties.SetAutomationId(heading, "DialogAddressHeading");
            root.Children.Insert(0, heading);
            var box = new TextBox
            {
                Text = address.Address,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Width = 480,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                MaxHeight = 140,
                Margin = new Thickness(0, 0, 0, 4),
            };
            AutomationProperties.SetAutomationId(box, "DialogAddress");
            AutomationProperties.SetName(box, "Full address");
            root.Children.Add(box);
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
            Folio.App.Wpf.Controls.LiveAnnounce.SetSetting(error, AutomationLiveSetting.Polite);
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
            if (spec.IsGuarded)
            {
                Guard(button, spec.Text);
            }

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
            if (address is not null && spec.IsCancel)
            {
                Loaded += (_, _) =>
                {
                    // On Cancel, so Space cancels too. Never in no-activate mode: moving the focus takes the foreground (ADR 0114).
                    if (!Services.ShellActivation.IsQuiet)
                    {
                        button.Focus();
                    }
                };
            }
        }

        root.Children.Add(buttonRow);
        if (root is Grid grid)
        {
            // The list takes what the message and the buttons leave, so the buttons stay in the window however long it is (folio-927.12).
            for (int row = 0; row < grid.Children.Count; row++)
            {
                bool isList = grid.Children[row] is ScrollViewer;
                grid.RowDefinitions.Add(new RowDefinition { Height = isList ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetRow(grid.Children[row], row);
            }

            _fitsScreen = true;
        }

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

    /// <summary>The list in a box that scrolls. It is a Tab stop, for scrolling with the keyboard, only while there is something to scroll.</summary>
    private static ScrollViewer ScrollerFor(ItemsControl list)
    {
        var scroller = new ScrollViewer
        {
            Content = list,
            MaxHeight = 320,
            Margin = new Thickness(0, 0, 0, 12),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        AutomationProperties.SetAutomationId(scroller, "DialogItemsScroller");
        AutomationProperties.SetName(scroller, "Documents");
        scroller.ScrollChanged += (_, _) => scroller.Focusable = scroller.IsTabStop = scroller.ScrollableHeight > 0;
        return scroller;
    }

    /// <summary>Limits the height to the work area of the screen the dialog opens on (its owner's, if any).</summary>
    private void FitScreen()
    {
        nint window = new WindowInteropHelper(Owner ?? this).Handle;
        if (MonitorInterop.GetWorkAreaOfWindow(window) is { } area)
        {
            MaxHeight = Math.Min(MaxHeight, area.Height);
        }
    }

    /// <summary>Shows <paramref name="text"/> literally and keeps the button disabled until <see cref="GuardTime"/> after the dialog appeared.</summary>
    private void Guard(Button button, string text)
    {
        button.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(button, text);
        button.IsEnabled = false;
        ContentRendered += (_, _) =>
        {
            var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal, Dispatcher) { Interval = GuardTime };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                button.IsEnabled = true;
            };
            timer.Start();
        };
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

    /// <summary>Shows a dialog about an address (ADR 0857): its main part large, the whole address in a box, the buttons in a column.</summary>
    public static object ShowWithAddress(Window? owner, string title, string message, DialogAddress address, IReadOnlyList<DialogButton> buttons) =>
        ShowCore(new ShellDialog(title, message, null, buttons, stackButtons: true, address: address), owner);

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
        if (dialog._fitsScreen)
        {
            dialog.SourceInitialized += (_, _) => dialog.FitScreen();
        }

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
