using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.ViewModels.Layout;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The divider between the editor and the rendered view of an HTML or LaTeX tab in Split (ADR 0877). It works like the
/// divider the page draws for the other formats: drag it, or Tab to it and press the arrow keys, Home, End, or Enter for
/// the middle. Dragging does not take the keyboard from the document. It has a column of its own, because the WebView2
/// controls beside it are native windows that WPF cannot draw over. A UI Automation client reads and sets it as a percentage.
/// </summary>
internal sealed class SplitDivider : Border
{
    /// <summary>Its width in device-independent pixels.</summary>
    public const double Thickness = 5;

    private double _share = SplitShare.Default;
    private double _grip;

    public SplitDivider()
    {
        Width = Thickness;
        Focusable = true;
        FocusVisualStyle = null; // the accent colour shows the focus
        Cursor = Cursors.SizeWE;
        AutomationProperties.SetAutomationId(this, "SplitDivider");
        AutomationProperties.SetName(this, "Resize editor and preview");
        UpdateColour();
    }

    /// <summary>The user moved the divider; the argument is the new share of the editor.</summary>
    public event Action<double>? Moved;

    /// <summary>The editor's share of the width. Setting it does not raise <see cref="Moved"/>.</summary>
    public double Share
    {
        get => _share;
        set
        {
            double next = SplitShare.Clamp(value);
            if (next == _share) return;
            double old = _share;
            _share = next;
            if (UIElementAutomationPeer.FromElement(this) is { } peer)
            {
                peer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, Math.Round(old * 100), Math.Round(next * 100));
            }
        }
    }

    internal void MoveTo(double share)
    {
        double before = _share;
        Share = share;
        if (_share != before) Moved?.Invoke(_share);
    }

    /// <summary>The key's new share, or null for a key the divider does not use.</summary>
    internal static double? ShareFor(Key key, double share) => key switch
    {
        Key.Left => share - SplitShare.KeyStep,
        Key.Right => share + SplitShare.KeyStep,
        Key.Home => SplitShare.Minimum,
        Key.End => SplitShare.Maximum,
        Key.Enter => SplitShare.Default,
        _ => null,
    };

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _grip = e.GetPosition(this).X;
        CaptureMouse();
        UpdateColour();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured && Parent is FrameworkElement panel)
        {
            MoveTo(SplitShare.At(e.GetPosition(panel).X - _grip, panel.ActualWidth - Thickness));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        UpdateColour();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        UpdateColour();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        UpdateColour();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && Keyboard.Modifiers == ModifierKeys.None && ShareFor(e.Key, _share) is { } next)
        {
            MoveTo(next);
            e.Handled = true;
        }
    }

    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusedChanged(e);
        UpdateColour();
    }

    private void UpdateColour() => SetResourceReference(BackgroundProperty,
        IsMouseOver || IsMouseCaptured || IsKeyboardFocused ? "AccentFillColorDefaultBrush" : "DividerStrokeColorDefaultBrush");

    private sealed class Peer(SplitDivider owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        private SplitDivider Divider => (SplitDivider)Owner;

        public bool IsReadOnly => false;

        public double Minimum => SplitShare.Minimum * 100;

        public double Maximum => SplitShare.Maximum * 100;

        public double SmallChange => SplitShare.KeyStep * 100;

        public double LargeChange => SplitShare.KeyStep * 100;

        public double Value => Math.Round(Divider.Share * 100);

        public void SetValue(double value)
        {
            if (!IsEnabled()) throw new ElementNotEnabledException();
            ArgumentOutOfRangeException.ThrowIfLessThan(value, Minimum);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, Maximum);
            Divider.MoveTo(value / 100);
        }

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.RangeValue ? this : base.GetPattern(patternInterface);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Thumb;

        protected override string GetClassNameCore() => nameof(SplitDivider);

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => false;
    }
}
