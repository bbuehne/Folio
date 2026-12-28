using Foundation;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>A text box of the Find in Files panel: nothing in it is corrected or completed, Return and Escape are the panel's.</summary>
internal sealed class SearchField : View
{
    /// <summary>What the box is for, also for VoiceOver.</summary>
    public required string Name { get; init; }

    /// <summary>How to use it, for VoiceOver.</summary>
    public string Hint { get; init; } = string.Empty;

    /// <summary>What an empty box shows.</summary>
    public required string Prompt { get; init; }

    public required Func<string> Read { get; init; }

    public required Action<string> Write { get; init; }

    public Action? Return { get; init; }

    public required Action Escape { get; init; }

    /// <summary>Down: from the box to the list under it.</summary>
    public required Action Down { get; init; }

    /// <summary>Tab goes to the next box (1), Shift and Tab to the one before (-1).</summary>
    public required Action<SearchField, int> Step { get; init; }

    public required Action TookKeyboard { get; init; }

    private SearchFieldHandler.Box? Box => (Handler as SearchFieldHandler)?.PlatformView;

    public bool HasKeyboard => Box?.IsFirstResponder == true;

    public void TakeKeyboard()
    {
        if (Box is not { } box) return;
        box.BecomeFirstResponder();
        box.SelectAll(null);
    }

    public void GiveUpKeyboard() => Box?.ResignFirstResponder();

    /// <summary>The text changed elsewhere, as when the panel opens with the selection of the editor.</summary>
    public void Draw()
    {
        string text = Read();
        if (Box is { } box && box.Text != text) box.Text = text;
    }
}

internal sealed class SearchFieldHandler() : ViewHandler<SearchField, SearchFieldHandler.Box>(Mapper)
{
    public static readonly PropertyMapper<SearchField, SearchFieldHandler> Mapper = new(ViewMapper);

    protected override Box CreatePlatformView() => new(VirtualView);

    internal sealed class Box : UITextField
    {
        private const string KeyAction = "folioSearchFieldKey:";

        private static readonly NSString Tab = new("\t");

        private readonly SearchField _view;

        public Box(SearchField view)
        {
            _view = view;
            Text = view.Read();
            Font = UIFont.SystemFontOfSize(14)!;
            BorderStyle = UITextBorderStyle.RoundedRect;
            Placeholder = view.Prompt;
            AccessibilityLabel = view.Name;
            AccessibilityHint = view.Hint;
            AutocorrectionType = UITextAutocorrectionType.No;
            AutocapitalizationType = UITextAutocapitalizationType.None;
            SpellCheckingType = UITextSpellCheckingType.No;
            SmartQuotesType = UITextSmartQuotesType.No;
            SmartDashesType = UITextSmartDashesType.No;
            SmartInsertDeleteType = UITextSmartInsertDeleteType.No;
            InlinePredictionType = UITextInlinePredictionType.No;
            EditingDidBegin += (_, _) => view.TookKeyboard();
            EditingChanged += (_, _) => view.Write(Text ?? string.Empty);
            ShouldReturn = _ =>
            {
                view.Return?.Invoke();
                return false;
            };
        }

        public override UIKeyCommand[] KeyCommands => [KeyOf(UIKeyCommand.Escape), KeyOf(UIKeyCommand.DownArrow), KeyOf(Tab), KeyOf(Tab, UIKeyModifierFlags.Shift)];

        [Export(KeyAction)]
        public void OnKey(UIKeyCommand key)
        {
            string? input = key.Input?.ToString();
            if (input == UIKeyCommand.DownArrow) _view.Down();
            else if (input == "\t") _view.Step(_view, key.ModifierFlags.HasFlag(UIKeyModifierFlags.Shift) ? -1 : 1);
            else _view.Escape();
        }

        /// <summary>VoiceOver's way to press Escape: without this the box only gives the keyboard up.</summary>
        public override bool AccessibilityPerformEscape()
        {
            _view.Escape();
            return true;
        }

        private static UIKeyCommand KeyOf(NSString input, UIKeyModifierFlags modifiers = 0)
        {
            UIKeyCommand key = UIKeyCommand.Create(input, modifiers, new Selector(KeyAction));
            key.WantsPriorityOverSystemBehavior = true;
            return key;
        }
    }
}
