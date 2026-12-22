using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Settings;

/// <summary>
/// One row ("card") of the settings window (ADR 0808): the changed-from-default bar, an icon, the label with its tag, the
/// description, the reset button and the control (the card's content). The row's words come from its
/// <see cref="SettingRowViewModel"/>; the card hides itself when a search or filter does not show the row. In the narrow
/// layout (<see cref="IsNarrowProperty"/>, inherited from the window) the control moves under the text.
/// <para>UI Automation: a Group named by the label, with the description as help text and "Changed from default" as
/// ItemStatus; the control inside keeps its own AutomationId (<c>Setting_*</c>) and pattern.</para>
/// </summary>
public sealed class SettingCard : ContentControl
{
    /// <summary>The row the card shows.</summary>
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(
        nameof(Row), typeof(SettingRowViewModel), typeof(SettingCard), new PropertyMetadata(null, OnRowChanged));

    /// <summary>AutomationId of the description text (kept from the old window's hint texts, such as <c>Setting_FolioOnPathHint</c>).</summary>
    public static readonly DependencyProperty DescriptionAutomationIdProperty = DependencyProperty.Register(
        nameof(DescriptionAutomationId), typeof(string), typeof(SettingCard), new PropertyMetadata(string.Empty));

    /// <summary>AutomationId of the reset button: <c>SettingReset_{key}</c>, set from the row.</summary>
    public static readonly DependencyProperty ResetAutomationIdProperty = DependencyProperty.Register(
        nameof(ResetAutomationId), typeof(string), typeof(SettingCard), new PropertyMetadata(string.Empty));

    /// <summary>Extra content under the description (a validation message, the interface size summary, status lines).</summary>
    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(
        nameof(Footer), typeof(object), typeof(SettingCard), new PropertyMetadata(null, OnFooterChanged));

    /// <summary>Put the control under the text even in the wide layout (wide controls such as button pairs).</summary>
    public static readonly DependencyProperty IsStackedProperty = DependencyProperty.Register(
        nameof(IsStacked), typeof(bool), typeof(SettingCard), new PropertyMetadata(false));

    /// <summary>The window's narrow layout (effective width under <see cref="SettingsLayout.NarrowWidth"/>); inherited by every card.</summary>
    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.RegisterAttached(
        "IsNarrow", typeof(bool), typeof(SettingCard), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    static SettingCard()
    {
        FocusableProperty.OverrideMetadata(typeof(SettingCard), new FrameworkPropertyMetadata(false));
        IsTabStopProperty.OverrideMetadata(typeof(SettingCard), new FrameworkPropertyMetadata(false));
    }

    /// <inheritdoc cref="RowProperty"/>
    public SettingRowViewModel? Row
    {
        get => (SettingRowViewModel?)GetValue(RowProperty);
        set => SetValue(RowProperty, value);
    }

    /// <inheritdoc cref="DescriptionAutomationIdProperty"/>
    public string DescriptionAutomationId
    {
        get => (string)GetValue(DescriptionAutomationIdProperty);
        set => SetValue(DescriptionAutomationIdProperty, value);
    }

    /// <inheritdoc cref="ResetAutomationIdProperty"/>
    public string ResetAutomationId => (string)GetValue(ResetAutomationIdProperty);

    /// <inheritdoc cref="FooterProperty"/>
    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    /// <inheritdoc cref="IsStackedProperty"/>
    public bool IsStacked
    {
        get => (bool)GetValue(IsStackedProperty);
        set => SetValue(IsStackedProperty, value);
    }

    /// <summary>Reads <see cref="IsNarrowProperty"/>.</summary>
    public static bool GetIsNarrow(DependencyObject element) => (bool)element.GetValue(IsNarrowProperty);

    /// <summary>Sets <see cref="IsNarrowProperty"/>.</summary>
    public static void SetIsNarrow(DependencyObject element, bool value) => element.SetValue(IsNarrowProperty, value);

    protected override AutomationPeer OnCreateAutomationPeer() => new SettingCardAutomationPeer(this);

    /// <summary>The footer is a logical child too, so its elements inherit the DataContext and are found by name and AutomationId.</summary>
    protected override System.Collections.IEnumerator LogicalChildren
    {
        get
        {
            System.Collections.IEnumerator? baseChildren = base.LogicalChildren;
            while (baseChildren?.MoveNext() == true)
            {
                yield return baseChildren.Current;
            }

            if (Footer is not null)
            {
                yield return Footer;
            }
        }
    }

    private static void OnFooterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var card = (SettingCard)d;
        if (e.OldValue is not null)
        {
            card.RemoveLogicalChild(e.OldValue);
        }

        if (e.NewValue is not null)
        {
            card.AddLogicalChild(e.NewValue);
        }
    }

    private static void OnRowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        d.SetValue(ResetAutomationIdProperty, e.NewValue is SettingRowViewModel row ? "SettingReset_" + row.Id.TrimStart('#') : string.Empty);

    private sealed class SettingCardAutomationPeer(SettingCard owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(SettingCard);

        protected override string GetNameCore() => owner.Row?.Label ?? base.GetNameCore();

        protected override string GetHelpTextCore() => owner.Row?.HelpText ?? base.GetHelpTextCore();

        protected override string GetItemStatusCore() => owner.Row?.ItemStatus ?? string.Empty;

        protected override string GetAutomationIdCore() =>
            owner.Row is { } row ? "SettingCard_" + row.Id.TrimStart('#') : base.GetAutomationIdCore();
    }
}

/// <summary>
/// The panel around a setting's radio buttons: a UI Automation Group (named by the setting's label through
/// AutomationProperties.Name) that holds the RadioButtons, so a screen reader announces "Colour theme, group" and the
/// buttons as a set. Wraps when there is no room.
/// </summary>
public sealed class ChoiceGroupPanel : WrapPanel
{
    protected override AutomationPeer OnCreateAutomationPeer() => new ChoiceGroupAutomationPeer(this);

    private sealed class ChoiceGroupAutomationPeer(ChoiceGroupPanel owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(ChoiceGroupPanel);
    }
}

/// <summary>
/// A number box with its unit inside and +/- buttons (ADR 0808). It is a <see cref="TextBox"/>, so UI Automation sees an Edit
/// with the Value pattern and typing stays free (the view model validates, ADR 0161). Up and Down (and the buttons) step the
/// number by <see cref="Step"/> within <see cref="Minimum"/> and <see cref="Maximum"/>; text that is not a number is left alone.
/// A setting that must not be written while it is being typed names a <see cref="CommitCommand"/> (folio-yzu.4).
/// </summary>
public sealed class NumberField : TextBox
{
    /// <summary>The unit shown inside the box after the number ("pt", "mm", "seconds").</summary>
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(NumberField), new PropertyMetadata(string.Empty, OnUnitInputChanged));

    /// <summary>The unit for exactly one ("second"); empty when <see cref="Unit"/> has no plural form ("pt", "mm", "MiB").</summary>
    public static readonly DependencyProperty SingularUnitProperty = DependencyProperty.Register(
        nameof(SingularUnit), typeof(string), typeof(NumberField), new PropertyMetadata(string.Empty, OnUnitInputChanged));

    private static readonly DependencyPropertyKey DisplayUnitPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(DisplayUnit), typeof(string), typeof(NumberField), new PropertyMetadata(string.Empty));

    /// <summary>The unit as shown after the number: <see cref="SingularUnit"/> when the box holds exactly 1, else <see cref="Unit"/>.</summary>
    public static readonly DependencyProperty DisplayUnitProperty = DisplayUnitPropertyKey.DependencyProperty;

    /// <summary>How much Up, Down and the buttons change the number.</summary>
    public static readonly DependencyProperty StepProperty = DependencyProperty.Register(
        nameof(Step), typeof(double), typeof(NumberField), new PropertyMetadata(1.0));

    /// <summary>The smallest value stepping goes to.</summary>
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(NumberField), new PropertyMetadata(double.MinValue));

    /// <summary>The largest value stepping goes to.</summary>
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(NumberField), new PropertyMetadata(double.MaxValue));

    /// <summary>
    /// Run when the user is done with the number: the field loses focus, Enter, a step, or text set from outside while the field does
    /// not have the focus (UI Automation's Value pattern). Null for settings written as they are typed.
    /// </summary>
    public static readonly DependencyProperty CommitCommandProperty = DependencyProperty.Register(
        nameof(CommitCommand), typeof(ICommand), typeof(NumberField), new PropertyMetadata(null));

    /// <summary>Steps the number up by one <see cref="Step"/>.</summary>
    public static readonly RoutedCommand IncreaseCommand = new(nameof(IncreaseCommand), typeof(NumberField));

    /// <summary>Steps the number down by one <see cref="Step"/>.</summary>
    public static readonly RoutedCommand DecreaseCommand = new(nameof(DecreaseCommand), typeof(NumberField));

    public NumberField()
    {
        CommandBindings.Add(new CommandBinding(IncreaseCommand, (_, _) => StepBy(+1)));
        CommandBindings.Add(new CommandBinding(DecreaseCommand, (_, _) => StepBy(-1)));
        TextChanged += (_, _) => UpdateDisplayUnit();
        UpdateDisplayUnit();
    }

    /// <inheritdoc cref="CommitCommandProperty"/>
    public ICommand? CommitCommand
    {
        get => (ICommand?)GetValue(CommitCommandProperty);
        set => SetValue(CommitCommandProperty, value);
    }

    private void Commit()
    {
        if (CommitCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    protected override void OnLostFocus(RoutedEventArgs e)
    {
        base.OnLostFocus(e);
        Commit();
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        if (CommitCommand is not null && !IsFocused)
        {
            Dispatcher.BeginInvoke(Commit); // after the binding has passed the text on
        }
    }

    /// <inheritdoc cref="SingularUnitProperty"/>
    public string SingularUnit
    {
        get => (string)GetValue(SingularUnitProperty);
        set => SetValue(SingularUnitProperty, value);
    }

    /// <inheritdoc cref="DisplayUnitProperty"/>
    public string DisplayUnit => (string)GetValue(DisplayUnitProperty);

    private static void OnUnitInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((NumberField)d).UpdateDisplayUnit();

    private void UpdateDisplayUnit()
    {
        string plural = Unit;
        string singular = SingularUnit;
        bool parsed = double.TryParse(Text?.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out double value);
        SetValue(DisplayUnitPropertyKey, singular.Length > 0 && parsed ? SettingsCatalog.UnitFor(value, singular, plural) : plural);
    }

    /// <inheritdoc cref="UnitProperty"/>
    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    /// <inheritdoc cref="StepProperty"/>
    public double Step
    {
        get => (double)GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    /// <inheritdoc cref="MinimumProperty"/>
    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <inheritdoc cref="MaximumProperty"/>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>
    /// Changes the number by <paramref name="steps"/> times <see cref="Step"/>, clamped to the range, and puts it in the box as
    /// typed text (the binding writes it). False when the text is not a number.
    /// </summary>
    public bool StepBy(int steps)
    {
        if (!double.TryParse(Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out double value) || !double.IsFinite(value))
        {
            return false;
        }

        double next = Math.Clamp(Math.Round(value + (steps * Step), 6), Minimum, Maximum);
        Text = next.ToString("0.######", CultureInfo.CurrentCulture);
        CaretIndex = Text.Length;
        Commit();
        return true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Key == Key.Enter)
        {
            Commit(); // not handled: Enter goes on as before
        }

        if (Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Up or Key.Down)
        {
            e.Handled = StepBy(e.Key == Key.Up ? +1 : -1);
            if (e.Handled)
            {
                return;
            }
        }

        base.OnPreviewKeyDown(e);
    }
}

/// <summary>The settings window's layout rule (ADR 0808): below this effective width the page list becomes a picker.</summary>
public static class SettingsLayout
{
    /// <summary>Effective (unscaled) width in DIPs under which the layout is narrow.</summary>
    public const double NarrowWidth = 720;

    /// <summary>True when content <paramref name="effectiveWidth"/> wide (after the interface scale) uses the narrow layout.</summary>
    public static bool IsNarrow(double effectiveWidth) => effectiveWidth > 0 && effectiveWidth < NarrowWidth;

    /// <summary>
    /// The effective width of a window <paramref name="windowWidth"/> DIPs wide drawn at interface <paramref name="scale"/>. Taken
    /// from the window, not from its content: content wider than the window (a long title) would otherwise keep the wide layout
    /// that makes it too wide. <paramref name="windowWidth"/> is <see cref="FrameworkElement.ActualWidth"/>, already in DIPs, so
    /// the monitor's DPI is not an input (folio-npm).
    /// </summary>
    public static double EffectiveWidth(double windowWidth, double scale) => scale > 0 ? windowWidth / scale : windowWidth;
}

/// <summary>
/// A TextBlock that UI Automation lists as a control element even inside a template, so a setting's description keeps the
/// AutomationId its old hint text had (<c>Setting_FolioOnPathHint</c> and the like) and tests can read it.
/// </summary>
public sealed class SettingText : TextBlock
{
    protected override AutomationPeer OnCreateAutomationPeer() => new SettingTextAutomationPeer(this);

    private sealed class SettingTextAutomationPeer(SettingText owner) : TextBlockAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(owner));
    }
}
