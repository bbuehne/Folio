using System.ComponentModel;
using Folio.ViewModels.Search;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// Find in Files and Replace in Files (ADR 0896), in place of the folder's files. The window's <see cref="FindInFilesViewModel"/> does the
/// work; this draws it and passes clicks and keys on.
/// </summary>
internal sealed class SearchPanel : Grid, IDisposable
{
    private readonly FindInFilesViewModel _model;
    private readonly ReplaceInFilesViewModel _replace;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger _log;
    private readonly Action _tookKeyboard;
    private readonly Func<Func<Task>, string, Task> _open;
    private readonly SearchRows _found;
    private readonly SearchRows _planned;
    private readonly SearchRows _done;
    private readonly SearchField _query;
    private readonly SearchField _replacement;
    private readonly SearchField _include;
    private readonly SearchField _exclude;
    private readonly SearchList _results;
    private readonly SearchList _preview;
    private readonly SearchList _summary;
    private readonly Button _showReplace;
    private readonly Button _case;
    private readonly Button _word;
    private readonly Button _regex;
    private readonly Button _previewReplace;
    private readonly Button _openFolder;
    private readonly Button _apply;
    private readonly Button _undo;
    private readonly Button _cancelPlanning;
    private readonly Label _error = TextOf("FindError");
    private readonly Label _status = TextOf("FindStatus");
    private readonly Label _detail = TextOf("FindDetail");
    private readonly Label _replaceError = TextOf("ReplaceError");
    private readonly Label _progress = TextOf("ReplaceProgress");
    private readonly Label _totals = TextOf("ReplaceTotals", bold: true);
    private readonly Label _note = TextOf("ReplaceNote");
    private readonly Label _outcome = TextOf("ReplaceSummaryText", bold: true);
    private readonly Grid _replaceLine;
    private readonly VerticalStackLayout _busy;
    private readonly Grid _previewPart;
    private readonly Grid _summaryPart;

    /// <param name="model">The window's search.</param>
    /// <param name="open">Opens a file (its path) with the given action, and sees to what is typed meanwhile.</param>
    /// <param name="openFolder">Asks for a folder to open.</param>
    /// <param name="tookKeyboard">The user went from the document to the panel.</param>
    /// <param name="dispatcher">The main thread.</param>
    /// <param name="log">For what goes wrong.</param>
    public SearchPanel(FindInFilesViewModel model, Func<Func<Task>, string, Task> open, Action openFolder, Action tookKeyboard, IUiDispatcher dispatcher, ILogger log)
    {
        _model = model;
        _replace = model.Replace;
        _dispatcher = dispatcher;
        _log = log;
        _tookKeyboard = tookKeyboard;
        _open = open;
        _found = new SearchRows(model.Files, dispatcher);
        _planned = new SearchRows(_replace.PreviewFiles, dispatcher);
        _done = new SearchRows(_replace.Summary, dispatcher);

        _query = Box("Find", "Find", "Text or regular expression to find in the folder's files. Return searches at once, Down goes to the results.", () => model.Query, t => model.Query = t, model.SearchNow);
        _replacement = Box("Replace with", "Replace with", "With a regular expression, $1 or ${name} insert a group and $$ a dollar sign. Return shows the preview.",
            () => model.ReplaceText, t => model.ReplaceText = t, () => Run(model.PreviewReplaceAsync));
        _include = Box("Files to include", "*.md, docs/**", "Patterns with commas between them. Empty for all files.", () => model.Include, t => model.Include = t, model.SearchNow);
        _exclude = Box("Files to exclude", "*.log, drafts/**", "Patterns with commas between them. Empty for none.", () => model.Exclude, t => model.Exclude = t, model.SearchNow);

        _results = List("FindResults", "Found files and matches", _found, row => row is FindInFilesMatchViewModel match ? (() => model.ActivateAsync(match), match.File.FullPath) : null);
        _preview = List("ReplacePreview", "Replacements. Space ticks or unticks, Return opens.", _planned,
            row => row is ReplacePreviewMatchViewModel match ? (() => _replace.OpenPreviewItemAsync(match), match.File.FullPath) : null);
        _summary = List("ReplaceSummary", "What was replaced", _done, row => row is ReplaceSummaryItem item ? (() => _replace.OpenAsync(item), item.FullPath) : null);

        var title = new Label { Text = "Find in Files", FontSize = 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        FolioWindowPage.SetTextColor(title);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
        _showReplace = Act("Replace", "Shows or hides the box for the new text", () => model.IsReplaceVisible = !model.IsReplaceVisible);
        Button close = Act("✕", "Close (Escape)", model.Close);
        SemanticProperties.SetDescription(close, "Close Find in Files");
        _case = Act("Match Case", "Match case", () => model.MatchCase = !model.MatchCase);
        _word = Act("Whole Word", "Match whole words only", () => model.WholeWord = !model.WholeWord);
        _regex = Act("Regex", "Use a regular expression", () => model.IsRegex = !model.IsRegex);
        _previewReplace = Act("Preview", "Shows every replacement first; nothing is written until you confirm. Search first: the results are what is replaced.", () => Run(model.PreviewReplaceAsync));
        _openFolder = Act("Open Folder...", "Choose the folder to search", openFolder);
        _openFolder.HorizontalOptions = LayoutOptions.Start;
        _apply = Act("Replace", "Writes the ticked replacements", () => Run(_replace.ApplyAsync));
        _undo = Act(_replace.UndoText, _replace.UndoToolTip, () => Run(_replace.UndoAsync));
        _cancelPlanning = Act("Cancel", "Back to the results; nothing is written (Escape)", _replace.Cancel);
        _cancelPlanning.HorizontalOptions = LayoutOptions.Start;
        Button cancel = Act("Cancel", "Back to the results; nothing is written (Escape)", _replace.Cancel);
        Button done = Act("Done", "Back to the results (Escape)", _replace.Close);

        var head = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 6 };
        head.Add(title, 0);
        head.Add(_showReplace, 1);
        head.Add(close, 2);
        _replaceLine = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 6 };
        _replaceLine.Add(_replacement, 0);
        _replaceLine.Add(_previewReplace, 1);
        var top = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                head, _query, new HorizontalStackLayout { Spacing = 6, Children = { _case, _word, _regex } }, _replaceLine,
                Caption("Files to include"), _include, Caption("Files to exclude"), _exclude, _error, _status, _detail, _openFolder, _replaceError,
            },
        };

        _busy = new VerticalStackLayout { Spacing = 8, Children = { _progress, _cancelPlanning } };
        _previewPart = Part(new VerticalStackLayout { Spacing = 4, Children = { _totals, _note } }, _preview, _apply, cancel);
        _summaryPart = Part(_outcome, _summary, _undo, done);
        RowSpacing = 6;
        Padding = new Thickness(10, 8);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)];
        this.Add(top, 0, 0);
        foreach (View part in new View[] { _results, _busy, _previewPart, _summaryPart }) this.Add(part, 0, 1);
        AutomationId = "FindInFilesPanel";

        model.PropertyChanged += OnModelChanged;
        _replace.PropertyChanged += OnReplaceChanged;
        model.FocusRequested += OnFocusRequested;
        model.ReplaceFocusRequested += OnReplaceFocusRequested;
        _replace.StageShown += OnStageShown;
        Draw();
    }

    /// <summary>A box or a list of the panel, not the document, has the keyboard.</summary>
    public bool HasKeyboard => Boxes.Any(b => b.HasKeyboard) || Lists.Any(l => l.HasKeyboard);

    public void TakeKeyboard() => _query.TakeKeyboard();

    private SearchField[] Boxes => [_query, _replacement, _include, _exclude];

    private SearchList[] Lists => [_results, _preview, _summary];

    /// <summary>The panel is hidden: no box in it may go on taking keys.</summary>
    public void GiveUpKeyboard()
    {
        foreach (SearchField box in Boxes) box.GiveUpKeyboard();
        foreach (SearchList list in Lists) list.GiveUpKeyboard();
    }

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        _replace.PropertyChanged -= OnReplaceChanged;
        _model.FocusRequested -= OnFocusRequested;
        _model.ReplaceFocusRequested -= OnReplaceFocusRequested;
        _replace.StageShown -= OnStageShown;
        foreach (SearchRows rows in new[] { _found, _planned, _done }) rows.Dispose();
        foreach (View view in Boxes.Concat<View>(Lists)) view.Handler?.DisconnectHandler();
    }

    private static Label TextOf(string id, bool bold = false)
    {
        var label = new Label { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap, AutomationId = id, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static Label Caption(string text)
    {
        var label = new Label { Text = text, FontSize = 13 };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static Button Act(string title, string tip, Action act)
    {
        Button button = FolioWindowPage.MakeButton(title, act);
        ToolTipProperties.SetText(button, tip);
        return button;
    }

    private static Grid Part(View head, SearchList list, params Button[] buttons)
    {
        var part = new Grid { RowSpacing = 6, RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        var foot = new HorizontalStackLayout { Spacing = 6 };
        foreach (Button button in buttons) foot.Add(button);
        part.Add(head, 0, 0);
        part.Add(list, 0, 1);
        part.Add(foot, 0, 2);
        return part;
    }

    private static void Say(Label label, string? text)
    {
        label.Text = text;
        label.IsVisible = !string.IsNullOrEmpty(text);
    }

    private static void Announce(string? text)
    {
        if (!string.IsNullOrEmpty(text) && UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
    }

    private static void Mark(Button button, string name, bool on)
    {
        FolioWindowPage.SetSelected(button, on);
        SemanticProperties.SetDescription(button, on ? name + ", on" : name + ", off");
    }

    private SearchField Box(string name, string prompt, string hint, Func<string> read, Action<string> write, Action act) => new()
    {
        Name = name, Prompt = prompt, Hint = hint, Read = read, Write = write, Return = act, Escape = Escape, Down = ToList, Step = Step, TookKeyboard = _tookKeyboard, HeightRequest = 32, AutomationId = name,
    };

    private SearchList List(string id, string name, SearchRows rows, Func<object, (Func<Task> Act, string Path)?> opening) => new()
    {
        Rows = rows, Name = name, Escape = Escape, TookKeyboard = _tookKeyboard, AutomationId = id,
        Open = row =>
        {
            if (opening(row) is { } found) Run(() => _open(found.Act, found.Path));
        },
    };

    private void Step(SearchField from, int by)
    {
        SearchField[] shown = [.. Boxes.Where(b => b != _replacement || _model.IsReplaceVisible)];
        shown[(Array.IndexOf(shown, from) + by + shown.Length) % shown.Length].TakeKeyboard();
    }

    private void Escape()
    {
        if (!_model.Escape()) _model.Close();
    }

    private async void Run(Func<Task> act)
    {
        try
        {
            await act().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "An action of the Find in Files panel failed");
        }
    }

    /// <summary>Once the panel is laid out: only then can a box have the keyboard.</summary>
    private void OnFocusRequested(object? sender, EventArgs e) => _dispatcher.Post(_query.TakeKeyboard);

    private void OnReplaceFocusRequested(object? sender, EventArgs e) => _dispatcher.Post(() => (_model.Query.Length == 0 ? _query : _replacement).TakeKeyboard());

    /// <summary>The preview or the summary appeared: the keyboard goes to it.</summary>
    private void OnStageShown(object? sender, EventArgs e) => _dispatcher.Post(() =>
    {
        if (_model.IsOpen && _replace.IsActive) ToList();
    });

    /// <summary>The keyboard goes to the list that is shown, if it has a row.</summary>
    private void ToList()
    {
        if (_replace.IsBusy) return;
        (SearchList list, SearchRows rows) = _replace.IsPreviewShown ? (_preview, _planned) : _replace.IsSummaryShown ? (_summary, _done) : (_results, _found);
        if (rows.Rows.Count == 0) return;
        if (rows.SelectedIndex < 0) rows.MoveToEdge(last: false);
        list.TakeKeyboard();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        Draw();
        if (e.PropertyName == nameof(FindInFilesViewModel.ErrorText)) Announce(_model.ErrorText);
        // Not every count of a running search: only how it ended.
        if (e.PropertyName == nameof(FindInFilesViewModel.StatusText) && !_model.IsSearching) Announce(_model.StatusText);
    }

    private void OnReplaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The list with the keyboard is about to go: back to the box, or the next Escape would reach nothing.
        bool back = !_replace.IsActive && (_preview.HasKeyboard || _summary.HasKeyboard);
        Draw();
        if (back) _query.TakeKeyboard();
        if (e.PropertyName == nameof(ReplaceInFilesViewModel.ErrorText)) Announce(_replace.ErrorText);
        else if (e.PropertyName == nameof(ReplaceInFilesViewModel.TotalsText)) Announce(_replace.TotalsText);
        else if (e.PropertyName == nameof(ReplaceInFilesViewModel.SummaryText)) Announce(_replace.SummaryText);
    }

    private void Draw()
    {
        foreach (SearchField box in Boxes) box.Draw();
        Mark(_case, "Match case", _model.MatchCase);
        Mark(_word, "Match whole word", _model.WholeWord);
        Mark(_regex, "Regular expression", _model.IsRegex);
        Mark(_showReplace, "Show Replace", _model.IsReplaceVisible);
        _replaceLine.IsVisible = _model.IsReplaceVisible;
        _previewReplace.IsEnabled = _model.CanPreviewReplace;
        Say(_error, _model.ErrorText);
        Say(_status, _model.StatusText);
        Say(_detail, _model.DetailText);
        _openFolder.IsVisible = !_model.HasRoot;
        Say(_replaceError, _replace.ErrorText);

        _results.IsVisible = !_replace.IsActive;
        _busy.IsVisible = _replace.IsBusy;
        _progress.Text = _replace.ProgressText;
        _cancelPlanning.IsVisible = _replace.IsPlanning;
        _previewPart.IsVisible = _replace.IsPreviewShown;
        _totals.Text = _replace.TotalsText;
        Say(_note, _replace.Note);
        _apply.IsEnabled = _replace.CanApply;
        SemanticProperties.SetDescription(_apply, "Replace: " + _replace.TotalsText);
        _summaryPart.IsVisible = _replace.IsSummaryShown;
        _outcome.Text = _replace.SummaryText;
        _undo.IsVisible = _replace.CanUndo;
        _undo.Text = _replace.UndoText;
        ToolTipProperties.SetText(_undo, _replace.UndoToolTip);
    }
}
