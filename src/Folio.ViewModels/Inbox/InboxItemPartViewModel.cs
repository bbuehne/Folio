using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.SessionBridge;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Inbox;

/// <summary>
/// One web address or one snippet of text found in an item's texts (ADR 0844 decision 2, amended, folio-zsd). Its actions are the
/// person's own clicks: Copy puts <see cref="Text"/> on the clipboard and an address opens only from <see cref="InboxAddressViewModel.OpenCommand"/>.
/// Neither changes the item's answer, draft or choices, neither depends on the session being connected, and nothing is sent to a
/// session.
/// </summary>
public abstract class InboxItemPartViewModel : ObservableObject
{
    private readonly InboxItemViewModel _item;
    private string? _statusText;

    private protected InboxItemPartViewModel(InboxItemViewModel item, InboxTextPart part)
    {
        _item = item;
        Text = part.Text;
        CopyCommand = new AsyncRelayCommand(CopyAsync);
    }

    /// <summary>An address: the whole address, as it is copied and opened. A snippet: the text exactly as written. Shown in full.</summary>
    public string Text { get; }

    /// <summary>What a screen reader says for the Copy button.</summary>
    public abstract string CopyName { get; }

    /// <summary>"Copied", or why Copy or Open did not work; null before either. Announced as it appears.</summary>
    public string? StatusText
    {
        get => _statusText;
        protected set => SetProperty(ref _statusText, value);
    }

    /// <summary>Puts <see cref="Text"/> on the clipboard.</summary>
    public IAsyncRelayCommand CopyCommand { get; }

    internal abstract InboxTextPartKind Kind { get; }

    private async Task CopyAsync()
    {
        IClipboard? clipboard = _item.Inbox?.Clipboard;
        if (clipboard is null)
        {
            StatusText = "Copy is not available here.";
            return;
        }

        StatusText = null; // so that a second Copy of the same text is announced again
        try
        {
            await clipboard.SetTextAsync(Text);
            StatusText = "Copied";
        }
        catch (IOException ex)
        {
            // ClipboardUnavailableException: its message is written for the person and holds no part of the text.
            StatusText = "Could not copy. " + ex.Message;
        }
    }
}

/// <summary>A web address (<c>http</c> or <c>https</c>) in an item's text, listed in full; the person may open it with a click.</summary>
public sealed class InboxAddressViewModel : InboxItemPartViewModel
{
    private readonly InboxItemViewModel _item;
    private readonly Uri _target;

    internal InboxAddressViewModel(InboxItemViewModel item, InboxTextPart part)
        : base(item, part)
    {
        _item = item;
        _target = part.Target ?? throw new ArgumentException("An address has a target.", nameof(part));
        OpenCommand = new RelayCommand(Open);
    }

    /// <summary>What a screen reader says for the link: the whole address.</summary>
    public string OpenName => "Open " + Text;

    /// <inheritdoc />
    public override string CopyName => "Copy " + Text;

    /// <summary>Opens the address in the system's browser, as the address shows. Only the person's click or key press runs it.</summary>
    public IRelayCommand OpenCommand { get; }

    internal override InboxTextPartKind Kind => InboxTextPartKind.Address;

    private void Open()
    {
        IExternalLauncher? launcher = _item.Inbox?.Launcher;
        StatusText = null;
        StatusText = launcher is not null && launcher.TryOpen(_target)
            ? "Opened in your browser"
            : "Could not open the address. Copy it and open it yourself.";
    }
}

/// <summary>Text in an item that is meant to be pasted somewhere (between backticks or in a code block), shown exactly as written.</summary>
public sealed class InboxSnippetViewModel : InboxItemPartViewModel
{
    internal InboxSnippetViewModel(InboxItemViewModel item, InboxTextPart part)
        : base(item, part)
    {
        string flat = string.Concat(part.Text.Select(c => char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c)).Trim();
        CopyName = "Copy text: " + (flat.Length <= 60 ? flat : flat[..60] + "...");
    }

    /// <inheritdoc />
    public override string CopyName { get; }

    internal override InboxTextPartKind Kind => InboxTextPartKind.Snippet;
}
