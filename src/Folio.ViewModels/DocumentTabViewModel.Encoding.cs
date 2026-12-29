using System.Globalization;
using Folio.Core.Documents;
using Folio.Core.Text;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels;

/// <summary>What the editor page reports about rendering the tab's document (status bar "Rendering...", ADR 0222).</summary>
public enum TabRenderState
{
    /// <summary>No page shows the document (not opened yet, hidden, or released): nothing to report.</summary>
    None = 0,

    /// <summary>The page was given the document and has not yet reported render-complete (<c>view.ready</c>).</summary>
    Rendering,

    /// <summary>The page reported render-complete for the newest open.</summary>
    Complete,
}

/// <summary>
/// The encoding, line-ending, word-count and render-state parts of <see cref="DocumentTabViewModel"/>
/// (SPEC 5.3 and 5.10, ADR 0220-0222).
/// </summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>Documents up to this many characters are counted synchronously (about 100 microseconds).</summary>
    internal const int SyncWordCountChars = 100_000;

    private int? _wordCount;
    private CancellationTokenSource? _wordCountCts;
    private Task _wordCountTask = Task.CompletedTask;
    private TabRenderState _renderState;

    /// <summary>
    /// Words in the document (<see cref="WordCounter"/>), or null until counted. Counted at once for documents up to
    /// <see cref="SyncWordCountChars"/> characters; for larger ones after a pause in typing, off the UI thread, and the
    /// previous figure stays until the new one is ready.
    /// </summary>
    public int? WordCount => _wordCount;

    /// <summary>Status bar text for <see cref="WordCount"/>: "1,234 words", "1 word", or empty before the first count.</summary>
    public string WordCountDisplay => _wordCount switch
    {
        null => string.Empty,
        1 => "1 word",
        { } n => n.ToString("N0", CultureInfo.CurrentCulture) + " words",
    };

    /// <summary>Pause after the last edit before a large document is counted again.</summary>
    internal TimeSpan WordCountDebounce { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Completes when the count scheduled for the current text is published (test seam).</summary>
    internal Task WordCountSettled => _wordCountTask;

    /// <summary>What the editor page last reported about rendering this document (set by the bridge session, ADR 0222).</summary>
    public TabRenderState RenderState => _renderState;

    /// <summary>Status bar text for <see cref="RenderState"/>: "Rendering..." while the page is working on it, otherwise empty.</summary>
    public string RenderStatusDisplay => _renderState == TabRenderState.Rendering ? "Rendering…" : string.Empty;

    /// <summary>True when "Change Line Endings" can run: editable (not read-only content or file) and no I/O running.</summary>
    public bool CanChangeLineEndings => !IsReadOnly && !_isBusy;

    /// <summary>
    /// True when "Save with Encoding" can run: no I/O running and the file does not have the read-only attribute. A document
    /// whose bytes could not be read as text qualifies: converting it is the explicit way out of read-only (ADR 0016, 0220).
    /// </summary>
    public bool CanChangeEncoding => IsText && !IsReadOnlyFile && !_isBusy;

    /// <summary>True when "Reopen with Encoding" can run: the tab has a text file to re-decode and no I/O is running.</summary>
    public bool CanReopenWithEncoding => IsText && _filePath is not null && !_isBusy;

    internal void SetRenderState(TabRenderState state)
    {
        if (SetProperty(ref _renderState, state, nameof(RenderState)))
        {
            OnPropertyChanged(nameof(RenderStatusDisplay));
        }
    }

    /// <summary>
    /// "Change Line Endings": converts every line ending of the document to <paramref name="target"/> (LF or CRLF) as one
    /// explicit edit (the document becomes dirty; Revert File undoes it), and makes it the ending for new line breaks. A file
    /// with mixed endings is converted only after the user confirms, because it rewrites lines they did not touch. Without
    /// <paramref name="target"/> the user is asked. Returns true when the document changed; false when cancelled, already in
    /// that style, or not changeable (read-only, busy).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not LF or CRLF.</exception>
    public async Task<bool> ChangeLineEndingsAsync(LineEnding? target = null)
    {
        if (target is { } t && t is not (LineEnding.Lf or LineEnding.CrLf))
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "Line endings can be changed to LF or CRLF.");
        }

        if (!CanChangeLineEndings)
        {
            return false;
        }

        TextDocument document = _document;
        if (target is null)
        {
            string? answer = await _dialogs.PickChoiceAsync(new ChoiceRequest(
                "Change Line Endings",
                $"Line endings of \"{_title}\" are now {DescribeLineEndingCounts(document)}. Convert every line ending to:",
                [
                    new ChoiceOption("lf", "LF  (Unix, macOS)"),
                    new ChoiceOption("crlf", "CRLF  (Windows)"),
                ])).ConfigureAwait(true);
            target = answer switch
            {
                "lf" => LineEnding.Lf,
                "crlf" => LineEnding.CrLf,
                _ => null,
            };
            if (target is null)
            {
                return false;
            }
        }

        if (!ReferenceEquals(document, _document) || !CanChangeLineEndings)
        {
            return false; // The document changed while the picker was open.
        }

        LineEnding ending = target.Value;
        bool alreadyThatStyle = document.LineEndingStyle == (ending == LineEnding.Lf ? LineEndingStyle.Lf : LineEndingStyle.CrLf)
            || (document.LineEndingStyle == LineEndingStyle.None && document.NewLineEnding == ending);
        if (alreadyThatStyle)
        {
            return false;
        }

        if (document.LineEndingStyle == LineEndingStyle.Mixed
            && !await _dialogs.ConfirmAsync(new ConfirmRequest(
                "Mixed line endings",
                $"\"{_title}\" has mixed line endings ({DescribeLineEndingCounts(document)}). Converting makes every line end with {(ending == LineEnding.Lf ? "LF" : "CRLF")}, including lines you did not edit. Revert File brings the original back until you save.",
                "Convert")).ConfigureAwait(true))
        {
            return false;
        }

        if (!ReferenceEquals(document, _document) || !CanChangeLineEndings)
        {
            return false;
        }

        Replace(document.WithLineEndings(ending), DocumentChangeCause.LineEndingsChanged);
        return true;
    }

    /// <summary>
    /// "Save with Encoding": the next save writes the text in <paramref name="target"/> (BOM included or not as the choice
    /// says). The text is not touched; the document becomes dirty. If <paramref name="target"/> cannot represent every
    /// character the change is refused and the dialog names the characters and where they are; nothing is replaced silently.
    /// A document that is read-only because its bytes were not valid text (ADR 0016) becomes editable, after the user
    /// confirms that each unreadable byte becomes U+FFFD. Without <paramref name="target"/> the user is asked.
    /// Returns true when the document changed.
    /// </summary>
    public async Task<bool> SaveWithEncodingAsync(DocumentEncoding? target = null)
    {
        if (!CanChangeEncoding)
        {
            return false;
        }

        TextDocument document = _document;
        if (target is null)
        {
            target = await PickEncodingAsync(
                "Save with Encoding",
                $"Encoding of \"{_title}\" is now {document.Encoding.DisplayName}. Save it as:",
                [.. DocumentEncoding.SaveChoices.Select(e => (e.Id, e.DisplayName, e))],
                document.Encoding).ConfigureAwait(true);
            if (target is null)
            {
                return false;
            }
        }

        if (!ReferenceEquals(document, _document) || !CanChangeEncoding)
        {
            return false;
        }

        bool wasUnreadable = document.IsReadOnly;
        if (!wasUnreadable && document.Encoding.Equals(target))
        {
            return false;
        }

        if (!document.TryConvertEncoding(target, out TextDocument? converted, out EncodingFitReport report))
        {
            await _dialogs.ShowErrorAsync(
                $"Cannot save \"{_title}\" as {target.DisplayName}",
                report.Describe(target) + " Nothing was changed. Pick an encoding that can hold them, or edit those characters first.").ConfigureAwait(true);
            return false;
        }

        if (wasUnreadable
            && !await _dialogs.ConfirmAsync(new ConfirmRequest(
                "Convert unreadable bytes",
                $"\"{_title}\" contains bytes that are not valid text in {document.Encoding.DisplayName}, so it is open read-only. Saving it as {target.DisplayName} writes each of them as the replacement character U+FFFD. The file on disk stays as it is until you save.",
                "Convert")).ConfigureAwait(true))
        {
            return false;
        }

        if (!ReferenceEquals(document, _document) || !CanChangeEncoding)
        {
            return false;
        }

        if (wasUnreadable)
        {
            // The text now differs from the file in a way the dirty check cannot see (the replacement characters were already
            // in the lossy view), so the tab must count as modified until it is saved or reverted.
            MarkBaselineUnknown();
        }

        Replace(converted!, DocumentChangeCause.EncodingChanged);
        return true;
    }

    /// <summary>
    /// "Reopen with Encoding": re-reads the file and decodes its bytes with <paramref name="kind"/> instead of the detected
    /// encoding, for a file Folio guessed wrong. Unsaved changes are discarded after the user confirms. The usual checks still
    /// apply: bytes that are not valid in that encoding open read-only (lossy view), text that looks binary is refused, and
    /// a document that would not save back to the same bytes is read-only. Without <paramref name="kind"/> the user is asked.
    /// Returns true when the tab now shows the file decoded with the chosen encoding.
    /// </summary>
    public async Task<bool> ReopenWithEncodingAsync(TextEncodingKind? kind = null)
    {
        if (!CanReopenWithEncoding)
        {
            return false;
        }

        if (kind is null)
        {
            DocumentEncoding current = _document.Encoding;
            DocumentEncoding? picked = await PickEncodingAsync(
                "Reopen with Encoding",
                $"\"{_title}\" was read as {current.DisplayName}. Read the file again as:",
                [.. DocumentEncoding.ReopenChoices.Select(k =>
                {
                    var e = new DocumentEncoding(k, false);
                    return (e.Name, e.KindDisplayName, e);
                })],
                new DocumentEncoding(current.Kind, false)).ConfigureAwait(true);
            if (picked is null)
            {
                return false;
            }

            kind = picked.Kind;
        }

        await _ioGate.WaitAsync().ConfigureAwait(true);
        try
        {
            if (_filePath is not { } path)
            {
                return false;
            }

            if (_isDirty && !await _dialogs.ConfirmAsync(new ConfirmRequest(
                    "Reopen with Encoding",
                    $"Reopening reads \"{_title}\" from disk again and discards your unsaved changes.",
                    "Reopen")).ConfigureAwait(true))
            {
                return false;
            }

            TextDocument confirmed = _document; // what the user agreed to discard (ADR 0511), as for Revert
            SetBusy(true);
            try
            {
                DocumentLoadResult load = await DocumentFile.LoadAsync(path, new DocumentLoadOptions { ForcedEncoding = kind }).ConfigureAwait(true);
                History?.Opened(load); // the bytes just read (ADR 0833)
                string name = new DocumentEncoding(kind.Value, false).KindDisplayName;
                switch (load.Status)
                {
                    case DocumentLoadStatus.Loaded when load.Document is not null:
                        return await ReplaceFromDiskAsync(confirmed, load.Document, DocumentChangeCause.Reopened, "Reopen with Encoding").ConfigureAwait(true);
                    case DocumentLoadStatus.Binary:
                        await _dialogs.ShowErrorAsync(
                            $"Cannot reopen \"{_title}\" as {name}",
                            $"Decoded as {name} the file looks like binary data (it contains NUL or control characters), so it was not reopened. The tab is unchanged.").ConfigureAwait(true);
                        return false;
                    default:
                        await _dialogs.ShowErrorAsync("Cannot reopen", $"\"{_title}\" is too large to reload.").ConfigureAwait(true);
                        return false;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await _dialogs.ShowErrorAsync("Cannot reopen", $"\"{_title}\" could not be read: {ex.Message}").ConfigureAwait(true);
                return false;
            }
            finally
            {
                SetBusy(false);
            }
        }
        finally
        {
            _ioGate.Release();
        }
    }

    /// <summary>
    /// "Change Encoding...": asks whether to reopen the file with another encoding (the bytes on disk are read again) or to save
    /// it with another encoding (the text is kept and written differently), then does that. Returns true when something changed.
    /// </summary>
    public async Task<bool> ChangeEncodingAsync()
    {
        if (!CanChangeEncoding && !CanReopenWithEncoding)
        {
            return false;
        }

        var options = new List<ChoiceOption>();
        if (CanChangeEncoding)
        {
            options.Add(new ChoiceOption("save", "Save with Encoding...  (keep the text, write it in another encoding)"));
        }

        if (CanReopenWithEncoding)
        {
            options.Add(new ChoiceOption("reopen", "Reopen with Encoding...  (read the file on disk again as another encoding)"));
        }

        string? answer = await _dialogs.PickChoiceAsync(new ChoiceRequest(
            "Change Encoding",
            $"\"{_title}\" is {_document.Encoding.DisplayName}. What do you want to do?",
            options)).ConfigureAwait(true);
        return answer switch
        {
            "save" => await SaveWithEncodingAsync().ConfigureAwait(true),
            "reopen" => await ReopenWithEncodingAsync().ConfigureAwait(true),
            _ => false,
        };
    }

    private async Task<DocumentEncoding?> PickEncodingAsync(
        string title,
        string message,
        IReadOnlyList<(string Id, string Label, DocumentEncoding Encoding)> choices,
        DocumentEncoding current)
    {
        string? id = await _dialogs.PickChoiceAsync(new ChoiceRequest(
            title,
            message,
            [.. choices.Select(c => new ChoiceOption(c.Id, c.Encoding.Equals(current) ? c.Label + "  (current)" : c.Label))])).ConfigureAwait(true);
        foreach ((string choiceId, _, DocumentEncoding encoding) in choices)
        {
            if (string.Equals(choiceId, id, StringComparison.Ordinal))
            {
                return encoding;
            }
        }

        return null;
    }

    private void MarkBaselineUnknown()
    {
        if (!_baselineUnknown)
        {
            _baselineUnknown = true;
            OnPropertyChanged(nameof(IsBaselineUnknown));
            OnPropertyChanged(nameof(AutosaveBlock));
        }
    }

    private static string DescribeLineEndingCounts(TextDocument document)
    {
        LineEndingCounts c = document.LineEndingCounts;
        return document.LineEndingStyle switch
        {
            LineEndingStyle.Lf => "LF",
            LineEndingStyle.CrLf => "CRLF",
            LineEndingStyle.Cr => "CR",
            LineEndingStyle.Mixed => string.Join(", ", new[] { (c.Lf, "LF"), (c.CrLf, "CRLF"), (c.Cr, "CR") }.Where(p => p.Item1 > 0).Select(p => $"{p.Item1} {p.Item2}")),
            _ => $"not set yet (new lines use {(document.NewLineEnding == LineEnding.CrLf ? "CRLF" : document.NewLineEnding == LineEnding.Cr ? "CR" : "LF")})",
        };
    }

    private void ScheduleWordCount()
    {
        _wordCountCts?.Cancel();
        _wordCountCts?.Dispose();
        _wordCountCts = null;
        if (!IsText)
        {
            SetWordCount(null);
            _wordCountTask = Task.CompletedTask;
            return;
        }

        string text = _document.Text;
        if (text.Length <= SyncWordCountChars)
        {
            SetWordCount(WordCounter.Count(text));
            _wordCountTask = Task.CompletedTask;
            return;
        }

        var cts = new CancellationTokenSource();
        _wordCountCts = cts;
        _wordCountTask = CountWordsAsync(text, WordCountDebounce, cts.Token);
    }

    private async Task CountWordsAsync(string text, TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(true);
            }

            int count = await Task.Run(() => WordCounter.Count(text), cancellationToken).ConfigureAwait(true);
            if (!cancellationToken.IsCancellationRequested)
            {
                SetWordCount(count);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer edit: that one publishes its own count.
        }
    }

    private void SetWordCount(int? count)
    {
        if (_wordCount != count)
        {
            _wordCount = count;
            OnPropertyChanged(nameof(WordCount));
            OnPropertyChanged(nameof(WordCountDisplay));
        }
    }
}
