using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// Shown in place of a view whose page crashed too often (ADR 0865): what happened in plain words, and "Try again". The editor,
/// the HTML view and the PDF view use it. It never takes the keyboard by itself: the user may be typing when the page goes.
/// </summary>
internal sealed class PageStoppedNotice : StackPanel
{
    private readonly TextBlock _text;

    /// <param name="automationId">The text's automation id; the button's is this with "TryAgain" behind it.</param>
    /// <param name="tryAgain">Runs when the user presses the button.</param>
    public PageStoppedNotice(string automationId, Action tryAgain)
    {
        Margin = new Thickness(24);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        _text = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(_text, automationId);
        LiveAnnounce.SetSetting(_text, AutomationLiveSetting.Polite);
        TryAgainButton = new Button
        {
            Content = "Try again",
            Margin = new Thickness(0, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetAutomationId(TryAgainButton, automationId + "TryAgain");
        TryAgainButton.Click += (_, _) => tryAgain();
        Children.Add(_text);
        Children.Add(TryAgainButton);
    }

    public string Text
    {
        get => _text.Text;
        set => _text.Text = value;
    }

    /// <summary>For tests.</summary>
    internal Button TryAgainButton { get; }
}
