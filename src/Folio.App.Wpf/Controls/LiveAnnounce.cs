using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Threading;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The one way a status text is announced by a screen reader (folio-927.1, ADR 0860). WPF does not raise
/// <see cref="AutomationEvents.LiveRegionChanged"/> when a <see cref="TextBlock"/> marked with
/// <c>AutomationProperties.LiveSetting</c> changes, so the mark alone leaves a screen reader silent. Set
/// <see cref="SettingProperty"/> instead: it sets <c>AutomationProperties.LiveSetting</c> and raises the event.
/// <code>&lt;TextBlock Text="{Binding StatusText}" controls:LiveAnnounce.Setting="Polite" /&gt;</code>
/// <para>The rules:</para>
/// <list type="bullet">
/// <item>The text is announced when it changes to something non-empty while the element is visible, and when a text that
/// already has content becomes visible. Empty or hidden text announces nothing.</item>
/// <item>The event is raised after layout and binding (<see cref="DispatcherPriority.Background"/>, as <see cref="Region"/>
/// does), and only when a UI Automation client listens. Changes before it runs become one announcement. After a polite
/// announcement the same text stays quiet for <see cref="PoliteGap"/> and then reads its latest value, so a count or a
/// progress text that keeps changing is not read out each time. An assertive text (an error) does not wait.</item>
/// <item>Text made of inline <see cref="Run"/>s is followed too: the runs present when the element loaded are watched, since
/// a bound <see cref="Run.Text"/> never changes <see cref="TextBlock.Text"/>.</item>
/// <item>Nothing is held: the text is watched through a binding on the element itself and visibility through the element's
/// own <see cref="UIElement.IsVisibleChanged"/> (a static handler), so no static table keeps a control alive. It works
/// in a style, a DataTemplate and a virtualized list. Setting <see cref="AutomationLiveSetting.Off"/> detaches.</item>
/// </list>
/// <para>The reader hears the element's UIA name, which for a <see cref="TextBlock"/> is its text, so give it no fixed
/// <c>AutomationProperties.Name</c> (a test fails when it has one).</para>
/// </summary>
public static class LiveAnnounce
{
    /// <summary>The live-region politeness of a text; anything but Off also makes the text announce its changes.</summary>
    public static readonly DependencyProperty SettingProperty = DependencyProperty.RegisterAttached(
        "Setting", typeof(AutomationLiveSetting), typeof(LiveAnnounce),
        new PropertyMetadata(AutomationLiveSetting.Off, OnSettingChanged));

    // The watched text of the TextBlock (or of one of its Runs), only there to be notified.
    private static readonly DependencyProperty ObservedTextProperty = DependencyProperty.RegisterAttached(
        "ObservedText", typeof(string), typeof(LiveAnnounce), new PropertyMetadata(null, OnObservedTextChanged));

    // True while an announcement is queued, which is what makes several changes one announcement.
    private static readonly DependencyProperty PendingProperty = DependencyProperty.RegisterAttached(
        "Pending", typeof(bool), typeof(LiveAnnounce), new PropertyMetadata(false));

    // When the text was last announced (Environment.TickCount64); null before the first time.
    private static readonly DependencyProperty LastRaisedProperty = DependencyProperty.RegisterAttached(
        "LastRaised", typeof(long?), typeof(LiveAnnounce), new PropertyMetadata(null));

    /// <summary>How long a polite text stays quiet after it was announced.</summary>
    internal static readonly TimeSpan PoliteGap = TimeSpan.FromSeconds(2);

    /// <summary>Test seam: another <see cref="PoliteGap"/> for this thread. Null in the product.</summary>
    [field: ThreadStatic]
    internal static TimeSpan? TestPoliteGap { get; set; }

    /// <summary>
    /// Test seam: when set, it is told of every announcement instead of a UI Automation event being raised, and counts as
    /// a listening client. Null in the product, where <see cref="AutomationPeer.ListenerExists"/> decides. Per thread, since
    /// tests run side by side, each on its own UI thread.
    /// </summary>
    [field: ThreadStatic]
    internal static Action<TextBlock, string>? TestObserver { get; set; }

    public static AutomationLiveSetting GetSetting(DependencyObject element) => (AutomationLiveSetting)element.GetValue(SettingProperty);

    public static void SetSetting(DependencyObject element, AutomationLiveSetting value) => element.SetValue(SettingProperty, value);

    /// <summary>The text of a TextBlock whether it is set as Text or built from inlines.</summary>
    internal static string TextOf(TextBlock block)
    {
        if (block.Inlines.Count == 0)
        {
            return block.Text ?? string.Empty;
        }

        var builder = new StringBuilder();
        Append(builder, block.Inlines);
        return builder.ToString();
    }

    private static void Append(StringBuilder builder, InlineCollection inlines)
    {
        foreach (Inline inline in inlines)
        {
            switch (inline)
            {
                case Run run:
                    builder.Append(run.Text);
                    break;
                case LineBreak:
                    builder.Append('\n');
                    break;
                case Span span:
                    Append(builder, span.Inlines);
                    break;
            }
        }
    }

    private static void OnSettingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
        {
            throw new InvalidOperationException($"LiveAnnounce.Setting is for a TextBlock, not {d.GetType().Name}; raise the event by hand for other elements.");
        }

        var setting = (AutomationLiveSetting)e.NewValue;
        AutomationProperties.SetLiveSetting(block, setting);
        block.IsVisibleChanged -= OnIsVisibleChanged; // idempotent: a style can re-apply
        block.Loaded -= OnLoaded;
        BindingOperations.ClearBinding(block, ObservedTextProperty);
        if (setting == AutomationLiveSetting.Off)
        {
            return;
        }

        block.IsVisibleChanged += OnIsVisibleChanged;
        block.Loaded += OnLoaded;
        BindingOperations.SetBinding(block, ObservedTextProperty, new Binding { Path = new PropertyPath(TextBlock.TextProperty), Source = block, Mode = BindingMode.OneWay });
        if (block.IsLoaded)
        {
            WatchRuns(block);
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => WatchRuns((TextBlock)sender);

    // A bound Run.Text does not change TextBlock.Text: each run reports to its TextBlock through its own binding to itself.
    private static void WatchRuns(TextBlock block) => WatchRuns(block, block.Inlines);

    private static void WatchRuns(TextBlock block, InlineCollection inlines)
    {
        foreach (Inline inline in inlines)
        {
            if (inline is Run run)
            {
                if (BindingOperations.GetBindingExpressionBase(run, ObservedTextProperty) is null)
                {
                    BindingOperations.SetBinding(run, ObservedTextProperty, new Binding { Path = new PropertyPath(Run.TextProperty), Source = run, Mode = BindingMode.OneWay });
                }
            }
            else if (inline is Span span)
            {
                WatchRuns(block, span.Inlines);
            }
        }
    }

    private static void OnObservedTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        TextBlock? block = d as TextBlock;
        if (block is null)
        {
            DependencyObject? parent = d;
            while (parent is not null and not TextBlock)
            {
                parent = LogicalTreeHelper.GetParent(parent);
            }

            block = parent as TextBlock;
        }

        if (block is not null && GetSetting(block) != AutomationLiveSetting.Off)
        {
            Schedule(block);
        }
    }

    private static void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Schedule((TextBlock)sender);
        }
    }

    private static void Schedule(TextBlock block)
    {
        // Cheap early exits; the same checks run again when the queued work does, since the text may have changed since.
        if (!block.IsVisible || (TestObserver is null && !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) || (bool)block.GetValue(PendingProperty))
        {
            return;
        }

        if (TextOf(block).Length == 0)
        {
            return;
        }

        block.SetValue(PendingProperty, true);
        TimeSpan wait = QuietTimeLeft(block);
        if (wait <= TimeSpan.Zero)
        {
            block.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Raise(block));
            return;
        }

        // Still quiet: read the latest text when the gap is over. The timer keeps the block alive for that long only.
        var timer = new DispatcherTimer(DispatcherPriority.Background, block.Dispatcher) { Interval = wait };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Raise(block);
        };
        timer.Start();
    }

    private static TimeSpan QuietTimeLeft(TextBlock block) =>
        GetSetting(block) == AutomationLiveSetting.Polite && block.GetValue(LastRaisedProperty) is long last
            ? (TestPoliteGap ?? PoliteGap) - TimeSpan.FromMilliseconds(Environment.TickCount64 - last)
            : TimeSpan.Zero;

    private static void Raise(TextBlock block)
    {
        block.ClearValue(PendingProperty);
        string text = TextOf(block);
        if (!block.IsVisible || text.Length == 0 || GetSetting(block) == AutomationLiveSetting.Off)
        {
            return;
        }

        block.SetValue(LastRaisedProperty, Environment.TickCount64);
        if (TestObserver is { } observer)
        {
            observer(block, text);
            return;
        }

        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(block)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
