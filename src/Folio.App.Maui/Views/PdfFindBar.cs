using System.ComponentModel;
using Folio.ViewModels.Search;
using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The find bar over the PDF (ADR 0824, 0894). The Mac's own searches only the text that is in the page, and pdf.js draws a page of the PDF
/// when the reader comes near it.
/// </summary>
internal sealed class PdfFindBar : HorizontalStackLayout, IDisposable
{
    private readonly HtmlFindViewModel _model;
    private readonly PdfFindField _field;
    private readonly Label _count = new() { FontSize = 14, VerticalOptions = LayoutOptions.Center, MinimumWidthRequest = 80, AutomationId = "PdfFindCount" };
    private readonly Button _case;
    private readonly Button _word;

    /// <param name="model">The tab's search.</param>
    /// <param name="tookKeyboard">The user types in the bar now.</param>
    public PdfFindBar(HtmlFindViewModel model, Action tookKeyboard)
    {
        _model = model;
        _field = new PdfFindField { Model = model, TookKeyboard = tookKeyboard, WidthRequest = 200, HeightRequest = 32, VerticalOptions = LayoutOptions.Center };
        _case = FolioWindowPage.MakeButton("Match Case", () => model.MatchCase = !model.MatchCase);
        _word = FolioWindowPage.MakeButton("Whole Word", () => model.WholeWord = !model.WholeWord);
        Button previous = FolioWindowPage.MakeButton("Previous", model.Previous);
        Button next = FolioWindowPage.MakeButton("Next", model.Next);
        Button close = FolioWindowPage.MakeButton("✕", model.Close);
        SemanticProperties.SetDescription(previous, "Previous match");
        SemanticProperties.SetDescription(next, "Next match");
        SemanticProperties.SetDescription(close, "Close the find bar");
        ToolTipProperties.SetText(close, "Close (Escape)");
        FolioWindowPage.SetTextColor(_count);
        Spacing = 8;
        Padding = new Thickness(12, 4, 12, 8);
        foreach (View part in new View[] { _field, previous, next, _count, _case, _word, close }) Add(part);
        AutomationId = "PdfFindBar";
        model.PropertyChanged += OnModelChanged;
        Draw();
    }

    public bool HasKeyboard => (_field.Handler as PdfFindFieldHandler)?.PlatformView.IsFirstResponder == true;

    public void TakeKeyboard()
    {
        if ((_field.Handler as PdfFindFieldHandler)?.PlatformView is not { } field) return;
        field.BecomeFirstResponder();
        field.SelectAll(null);
    }

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _field.Handler?.DisconnectHandler();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        Draw();
        if (e.PropertyName == nameof(HtmlFindViewModel.StatusText) && _model is { IsOpen: true, StatusText.Length: > 0 } && UIAccessibility.IsVoiceOverRunning)
        {
            UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(_model.StatusText));
        }
    }

    private void Draw()
    {
        IsVisible = _model.IsOpen;
        _count.Text = _model.StatusText;
        Mark(_case, "Match case", _model.MatchCase);
        Mark(_word, "Whole word", _model.WholeWord);
        if ((_field.Handler as PdfFindFieldHandler)?.PlatformView is { } field && field.Text != _model.Query) field.Text = _model.Query;

        static void Mark(Button button, string name, bool on)
        {
            FolioWindowPage.SetSelected(button, on);
            SemanticProperties.SetDescription(button, on ? name + ", on" : name + ", off");
        }
    }
}

/// <summary>The box of the find bar: Return and Shift+Return go through the matches, Escape closes the bar.</summary>
internal sealed class PdfFindField : View
{
    public required HtmlFindViewModel Model { get; init; }

    public required Action TookKeyboard { get; init; }
}

internal sealed class PdfFindFieldHandler() : ViewHandler<PdfFindField, PdfFindFieldHandler.Box>(Mapper)
{
    public static readonly PropertyMapper<PdfFindField, PdfFindFieldHandler> Mapper = new(ViewMapper);

    protected override Box CreatePlatformView() => new(VirtualView);

    internal sealed class Box : UITextField
    {
        private const string KeyAction = "folioFindKey:";

        private readonly HtmlFindViewModel _model;

        public Box(PdfFindField view)
        {
            _model = view.Model;
            Text = _model.Query;
            Font = UIFont.SystemFontOfSize(14)!;
            BorderStyle = UITextBorderStyle.RoundedRect;
            Placeholder = "Find in the PDF";
            AccessibilityLabel = "Find in the PDF";
            AccessibilityHint = "Return goes to the next match, Shift and Return to the previous one, Escape closes.";
            AccessibilityIdentifier = "PdfFindField";
            AutocorrectionType = UITextAutocorrectionType.No;
            AutocapitalizationType = UITextAutocapitalizationType.None;
            SpellCheckingType = UITextSpellCheckingType.No;
            SmartQuotesType = UITextSmartQuotesType.No;
            SmartDashesType = UITextSmartDashesType.No;
            InlinePredictionType = UITextInlinePredictionType.No;
            EditingDidBegin += (_, _) => view.TookKeyboard();
            EditingChanged += (_, _) => _model.Query = Text ?? string.Empty;
            ShouldReturn = _ =>
            {
                _model.Next();
                return false;
            };
        }

        public override UIKeyCommand[] KeyCommands => [KeyOf(UIKeyCommand.Escape, 0), KeyOf(new NSString("\r"), UIKeyModifierFlags.Shift)];

        [Export(KeyAction)]
        public void OnKey(UIKeyCommand key)
        {
            if (key.Input?.ToString() == UIKeyCommand.Escape) _model.Close();
            else _model.Previous();
        }

        private static UIKeyCommand KeyOf(NSString input, UIKeyModifierFlags modifiers)
        {
            UIKeyCommand key = UIKeyCommand.Create(input, modifiers, new Selector(KeyAction));
            key.WantsPriorityOverSystemBehavior = true;
            return key;
        }
    }
}
