using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Folio.ViewModels.Editor;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// Has the keyboard of an editor page that is still opening its document, and keeps what is typed until the page can take it (ADR 0885).
/// A text box, so Backspace, paste, accents and input methods work in it. It is not to be seen or clicked. UI thread only.
/// </summary>
internal sealed class EarlyKeysBox : TextBox
{
    /// <summary>A composition that was given up tells nobody, so the text is taken after this long in any case.</summary>
    private static readonly TimeSpan CompositionLimit = TimeSpan.FromSeconds(5);

    /// <summary>Somebody whose last key is longer ago than this is not in the middle of typing.</summary>
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(500);

    /// <summary>How long the next key of somebody who types is waited for.</summary>
    private static readonly TimeSpan NextKeyLimit = TimeSpan.FromMilliseconds(300);

    /// <summary>The keyboard moves within this time after a key: the next one is then still some time away.</summary>
    private static readonly TimeSpan MoveWindow = TimeSpan.FromMilliseconds(25);

    /// <summary>How often a key is waited for when the page is slow: then the keyboard moves in any case.</summary>
    internal const int MoveAttempts = 4;

    private long _composingSince;
    private long _lastTyped;
    private DroppedKeys? _droppedKeys;
    private LateKeys? _lateKeys;

    /// <summary>A key that was on its way when the box lost the keyboard is in the box now (ADR 0910).</summary>
    public event Action? LateKeyEntered;

    public EarlyKeysBox()
    {
        Width = 1;
        Height = 1;
        MinWidth = 0;
        MinHeight = 0;
        Opacity = 0;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        IsHitTestVisible = false;
        IsTabStop = false;
        AcceptsReturn = true;
        AcceptsTab = true;
        Visibility = Visibility.Collapsed;
        TextCompositionManager.AddPreviewTextInputStartHandler(this, (_, _) => _composingSince = Stopwatch.GetTimestamp());
        AddHandler(PreviewTextInputEvent, new TextCompositionEventHandler((_, _) => _composingSince = 0), handledEventsToo: true);
        TextChanged += (_, _) =>
        {
            if (Text.Length > 0) _lastTyped = Stopwatch.GetTimestamp();
        };
        Unloaded += (_, _) => EndLateKeys(); // nobody empties the box any more
        GotKeyboardFocus += (_, _) =>
        {
            EndLateKeys();
            _droppedKeys ??= new DroppedKeys();
        };
        LostKeyboardFocus += (_, _) =>
        {
            if (_droppedKeys is not { } keys) return;
            _droppedKeys = null;
            string text = keys.TakeText();
            keys.Dispose();
            Enter(text);
            // Keys pressed here that are still on their way (ADR 0910). HandOverAsync gives them to the page.
            EndLateKeys();
            if (PresentationSource.FromVisual(this) is HwndSource { Handle: var window }) _lateKeys = new LateKeys(window, ShellHasKeyboard, EnterLate);
        };
    }

    private void EnterLate(string text)
    {
        Enter(text);
        LateKeyEntered?.Invoke();
    }

    private void EndLateKeys()
    {
        _lateKeys?.Dispose();
        _lateKeys = null;
    }

    /// <summary>An element of the shell has the keyboard: not nobody, and not the frame of a page.</summary>
    private static bool ShellHasKeyboard() => Keyboard.FocusedElement is not (null or WebViewHostWindow);

    /// <summary>Enters <paramref name="text"/> at the caret, as typing would: '\b' takes back the character before it.</summary>
    internal void Enter(string text)
    {
        string[] parts = text.Replace("\n", Environment.NewLine, StringComparison.Ordinal).Split('\b');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) EditingCommands.Backspace.Execute(null, this);
            if (parts[i].Length == 0) continue;
            SelectedText = parts[i];
            CaretIndex = SelectionStart + SelectionLength;
        }
    }

    /// <summary>
    /// Gives <paramref name="session"/>'s page, which has its document, everything typed so far, and what is typed while it enters that:
    /// so nothing is lost and the order stays. Text the page does not take (a read-only document) is dropped, as typing there would be.
    /// </summary>
    public async Task HandOverAsync(BridgeSession session, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (_composingSince != 0 && Stopwatch.GetElapsedTime(_composingSince) < CompositionLimit)
            {
                await Task.Delay(50, cancellationToken).ConfigureAwait(true);
                continue;
            }

            // Keys already on their way to this box come first.
            await Dispatcher.InvokeAsync(static () => { }, DispatcherPriority.Input, cancellationToken);
            string text = Text;
            if (text.Length == 0) return;
            Clear();
            HeldTyping.Reset(this);
            await session.TypeAsync(text, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Gives <paramref name="session"/>'s page what is in the box without waiting for anything, unlike <see cref="HandOverAsync"/>: the page has
    /// the keyboard already, and a wait of 20 ms was enough for the next two keys to get in front (ADR 0910).
    /// </summary>
    public void GiveNow(BridgeSession session)
    {
        string text = Text;
        if (text.Length == 0 || _composingSince != 0) return; // HandOverAsync waits for the end of a composition
        Clear();
        HeldTyping.Reset(this);
        _ = session.TypeAsync(text, CancellationToken.None);
    }

    /// <summary>
    /// Completes when the page has all of the text (<paramref name="handOver"/> gives it the text and waits for its answer) and the last key
    /// was only just pressed: the moment to move the keyboard, because a key pressed in the few milliseconds of the move can get lost (ADR
    /// 0910). The answer has to be waited for: the page enters a key of its own in front of text it has not yet got to.
    /// </summary>
    public async Task HandOverBehindAKeyAsync(Func<Task> handOver)
    {
        for (int attempt = 0; attempt < MoveAttempts; attempt++)
        {
            await BehindAKeyAsync().ConfigureAwait(true);
            await handOver().ConfigureAwait(true);
            if (_lastTyped == 0) return;
            TimeSpan since = Stopwatch.GetElapsedTime(_lastTyped);
            if (since <= MoveWindow || since > TypingPause) return;
        }
    }

    /// <summary>
    /// Completes right behind the next key of somebody who is typing. At once when nobody is typing, and after
    /// <see cref="NextKeyLimit"/> in any case.
    /// </summary>
    public async Task BehindAKeyAsync()
    {
        if (_lastTyped == 0 || Stopwatch.GetElapsedTime(_lastTyped) > TypingPause) return;
        var typed = new TaskCompletionSource();
        void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            if (Text.Length > 0) typed.TrySetResult();
        }

        TextChanged += OnTextChanged;
        try
        {
            await Task.WhenAny(typed.Task, Task.Delay(NextKeyLimit)).ConfigureAwait(true);
        }
        finally
        {
            TextChanged -= OnTextChanged;
        }
    }

    /// <summary>Nothing for a screen reader: the editor, a moment later, is what the user is in.</summary>
    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
