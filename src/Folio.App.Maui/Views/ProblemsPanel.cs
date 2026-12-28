using System.ComponentModel;
using Folio.ViewModels.Links;
using Folio.ViewModels.Shell;
using Foundation;
using Microsoft.Extensions.Logging;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// The broken links of the open folder and the links to the shown document (ADR 0845, 0899), at the right edge of the window. The window's
/// <see cref="ProblemsPanelViewModel"/> does the work; this draws it and passes clicks and keys on.
/// </summary>
internal sealed class ProblemsPanel : Grid, IDisposable
{
    private readonly ProblemsPanelViewModel _model;
    private readonly ILogger _log;
    private readonly LinkList _problems;
    private readonly LinkList _backlinks;
    private readonly Button _showProblems;
    private readonly Button _showBacklinks;
    private readonly Label _status = TextOf("ProblemsStatus");
    private readonly Label _summary = TextOf("ProblemsSummary");

    /// <param name="model">The window's problems and backlinks.</param>
    /// <param name="open">Opens the file with the path that follows, and keeps what is typed meanwhile for it.</param>
    /// <param name="close">The user closes the panel.</param>
    /// <param name="tookKeyboard">The user went from the document to a list.</param>
    /// <param name="toText">The user goes back to the document.</param>
    public ProblemsPanel(ProblemsPanelViewModel model, Func<Func<Task>, string, Task> open, Action close, Action tookKeyboard, Action toText, IUiDispatcher dispatcher, ILogger log)
    {
        _model = model;
        _log = log;
        _problems = new LinkList
        {
            Name = "Problems by file and line. Return opens the file at the link.",
            AutomationId = "ProblemsList",
            Dispatcher = dispatcher,
            Rows = model.Problems,
            Selected = () => model.SelectedProblem,
            Select = row => model.SelectedProblem = (ProblemRowViewModel)row,
            Read = row => LineOf((ProblemRowViewModel)row),
            Open = row => Run(() => open(() => model.OpenAsync((ProblemRowViewModel)row), ((ProblemRowViewModel)row).Problem.SourcePath)),
            Close = close,
            TookKeyboard = tookKeyboard,
            ToText = toText,
        };
        _backlinks = new LinkList
        {
            Name = "Files that link to the current file. Return opens the linking file at the link.",
            AutomationId = "BacklinksList",
            Dispatcher = dispatcher,
            Rows = model.Backlinks,
            Selected = () => model.SelectedBacklink,
            Select = row => model.SelectedBacklink = (BacklinkRowViewModel)row,
            Read = row => LineOf((BacklinkRowViewModel)row),
            Open = row => Run(() => open(() => model.OpenAsync((BacklinkRowViewModel)row), ((BacklinkRowViewModel)row).Backlink.SourcePath)),
            Close = close,
            TookKeyboard = tookKeyboard,
            ToText = toText,
        };
        _showProblems = Act("Problems", "Broken links in the Markdown and HTML files of the folder", () => Show(LinksSection.Problems));
        _showBacklinks = Act("Backlinks", "Files in the folder that link to the current one", () => Show(LinksSection.Backlinks));
        Button hide = Act("✕", "Close (Escape)", close);
        SemanticProperties.SetDescription(hide, "Close Problems");

        RowSpacing = 6;
        ColumnSpacing = 6;
        Padding = new Thickness(10, 8);
        RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)];
        ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)];
        this.Add(new HorizontalStackLayout { Spacing = 6, Children = { _showProblems, _showBacklinks } }, 0, 0);
        this.Add(hide, 1, 0);
        AddWide(_status, 1);
        AddWide(_summary, 2);
        AddWide(_problems, 3);
        AddWide(_backlinks, 3);
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        AutomationId = "ProblemsPanel";
        model.PropertyChanged += OnModelChanged;
        Draw();
    }

    /// <summary>A list of the panel, not the document, has the keyboard.</summary>
    public bool HasKeyboard => _problems.HasKeyboard || _backlinks.HasKeyboard;

    private LinkList Shown => _model.ShowsBacklinks ? _backlinks : _problems;

    /// <summary>The shown list gets the keyboard, with a row selected so that the user sees where it is.</summary>
    public void TakeKeyboard() => Shown.TakeKeyboard();

    public void Dispose()
    {
        _model.PropertyChanged -= OnModelChanged;
        foreach (LinkList list in new[] { _problems, _backlinks }) list.Handler?.DisconnectHandler();
    }

    private static LinkLine LineOf(ProblemRowViewModel row) =>
        new(row.FileName, row.LineText, row.KindText, !row.IsNote, row.Message, row.Folder, row.Context, row.AccessibleName);

    private static LinkLine LineOf(BacklinkRowViewModel row) =>
        new(row.FileName, row.LineText, string.Empty, false, row.FragmentText, row.Folder, row.Context, row.AccessibleName);

    private static Label TextOf(string id)
    {
        var label = new Label { FontSize = 13, LineBreakMode = LineBreakMode.WordWrap, AutomationId = id };
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static Button Act(string title, string tip, Action act)
    {
        Button button = FolioWindowPage.MakeButton(title, act);
        ToolTipProperties.SetText(button, tip);
        return button;
    }

    private static void Say(Label label, string? text)
    {
        label.Text = text;
        label.IsVisible = !string.IsNullOrEmpty(text);
    }

    private static void Mark(Button button, string text, bool shown)
    {
        button.Text = text;
        FolioWindowPage.SetSelected(button, shown);
        SemanticProperties.SetDescription(button, shown ? text + ", shown" : text);
    }

    private void AddWide(View view, int row)
    {
        this.Add(view, 0, row);
        this.SetColumnSpan(view, 2);
    }

    /// <summary>A list that is hidden cannot keep the keyboard: the other one gets it.</summary>
    private void Show(LinksSection section)
    {
        bool hadKeyboard = HasKeyboard;
        _model.Section = section;
        if (hadKeyboard) TakeKeyboard();
    }

    private async void Run(Func<Task> act)
    {
        try
        {
            await act().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Opening a file from the Problems panel failed");
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        Draw();
        switch (e.PropertyName)
        {
            // The view model says these two at the end of every update, also when a row only moved to another line.
            case nameof(ProblemsPanelViewModel.ProblemsHeader):
                _problems.Refresh();
                break;
            case nameof(ProblemsPanelViewModel.BacklinksHeader):
                _backlinks.Refresh();
                break;
            case nameof(ProblemsPanelViewModel.SelectedProblem):
                _problems.DrawSelection();
                break;
            case nameof(ProblemsPanelViewModel.SelectedBacklink):
                _backlinks.DrawSelection();
                break;
            case nameof(ProblemsPanelViewModel.StatusText):
                Announce(_model.StatusText);
                break;
            case nameof(ProblemsPanelViewModel.ProblemsSummary) when _model.ShowsProblems:
                Announce(_model.ProblemsSummary);
                break;
            case nameof(ProblemsPanelViewModel.BacklinksSummary) when _model.ShowsBacklinks:
                Announce(_model.BacklinksSummary);
                break;
        }
    }

    private static void Announce(string? text)
    {
        if (!string.IsNullOrEmpty(text) && UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
    }

    private void Draw()
    {
        Mark(_showProblems, _model.ProblemsHeader, _model.ShowsProblems);
        Mark(_showBacklinks, _model.BacklinksHeader, _model.ShowsBacklinks);
        Say(_status, _model.StatusText);
        Say(_summary, _model.ShowsBacklinks ? _model.BacklinksSummary : _model.ProblemsSummary);
        _problems.IsVisible = _model.ShowsProblems;
        _backlinks.IsVisible = _model.ShowsBacklinks;
    }
}
