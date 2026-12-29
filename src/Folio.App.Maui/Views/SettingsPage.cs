using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using Folio.App.Maui.Services;
using Folio.Core.Settings;
using Folio.ViewModels.Settings;
using Foundation;
using Microsoft.Maui.Controls.Shapes;
using UIKit;

namespace Folio.App.Maui.Views;

/// <summary>
/// What is in the Settings window: the pages at the left, their settings as cards at the right. Every row of the catalogue is made once;
/// <see cref="SettingsViewModel"/> says which are shown (a page, a search, changed ones only), what they say and what they are set to.
/// </summary>
internal sealed class SettingsPage : ContentPage
{
    private const double ResetWidth = 62;

    private readonly SettingsViewModel _model;
    private readonly MacNotifications _notifications;
    private readonly List<Action> _draw = [];
    private readonly List<Action> _finish = [];
    private readonly Entry _search;
    private readonly ScrollView _scroll;
    private string _shownTitle = string.Empty;
    private string _said = string.Empty;
    private bool _drawing;
    private bool _queued;
    private bool _ended;

    public SettingsPage(SettingsViewModel model, MacNotifications notifications)
    {
        _model = model;
        _notifications = notifications;
        Title = "Settings";
        this.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#f3f3f3"), Color.FromArgb("#1e1e1e"));

        _search = Box("Search settings", "Settings_Search", "Search settings");
        _search.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
        _search.TextChanged += (_, e) => Take(() => model.SearchText = e.NewTextValue ?? string.Empty);
        _draw.Add(() => _search.Text = model.SearchText);

        _scroll = new ScrollView { Content = Cards(), AutomationId = "Settings_Form" };
        var root = new Grid { ColumnDefinitions = [new(230), new(GridLength.Star)] };
        root.Add(PageList(), 0, 0);
        var right = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)], Padding = new Thickness(20, 14, 0, 0) };
        right.Add(Header(), 0, 0);
        right.Add(_scroll, 0, 1);
        root.Add(right, 1, 0);
        Content = root;

        model.PropertyChanged += OnChanged;
        notifications.RefusalChanged += OnRefusalChanged;
        Draw();
    }

    /// <summary>A question is open over the page; Escape is its Cancel.</summary>
    public bool IsAsked => (Handler?.PlatformView as UIView)?.Window?.RootViewController?.PresentedViewController is UIAlertController;

    public void Search()
    {
        _search.Focus();
        _search.CursorPosition = 0;
        _search.SelectionLength = _search.Text?.Length ?? 0;
    }

    /// <summary>The window goes: what a box holds and has not handed over yet is taken.</summary>
    public void End()
    {
        if (_ended) return;
        foreach (Action finish in _finish) finish();
        _ended = true;
        _model.PropertyChanged -= OnChanged;
        _notifications.RefusalChanged -= OnRefusalChanged;
    }

    // ---- the frame ----

    private View PageList()
    {
        var list = new VerticalStackLayout { Spacing = 6 };
        foreach (SettingsPageViewModel page in _model.Pages)
        {
            Button button = FolioWindowPage.MakeButton(page.Title, () => _model.SelectedPage = page);
            button.AutomationId = page.AutomationId;
            button.FontSize = 15;
            button.HandlerChanged += (_, _) =>
            {
                if (button.Handler?.PlatformView is UIButton native) native.HorizontalAlignment = UIControlContentHorizontalAlignment.Left;
            };
            list.Add(button);
            _draw.Add(() =>
            {
                bool selected = ReferenceEquals(_model.SelectedPage, page);
                button.Text = page.MatchCountText.Length > 0 ? $"{page.Title} ({page.MatchCountText})" : page.Title;
                FolioWindowPage.SetSelected(button, selected);
                SemanticProperties.SetDescription(button, page.AccessibleName + (selected ? ", selected" : string.Empty));
            });
        }

        Switch changed = Toggle(() => _model.ChangedOnly, on => _model.ChangedOnly = on, "Settings_ChangedOnly", "Show only changed settings", needsFile: false);
        var changedRow = new HorizontalStackLayout { Spacing = 10, Children = { changed, Text("Changed only", 14, middle: true) } };
        var panel = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], RowSpacing = 12, Padding = new Thickness(12, 14) };
        panel.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#e9e9e9"), Color.FromArgb("#2a2a2a"));
        panel.Add(_search, 0, 0);
        panel.Add(new ScrollView { Content = list }, 0, 1);
        panel.Add(changedRow, 0, 2);
        return panel;
    }

    private View Header()
    {
        Label title = Text(string.Empty, 22, bold: true, middle: true);
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        title.AutomationId = "Settings_Title";
        Button reset = Act("Reset This Page...", _model.ResetPageCommand, "Settings_ResetPage");
        reset.VerticalOptions = LayoutOptions.Center;
        Label found = Text(string.Empty, 14);
        found.AutomationId = "Settings_Results";
        _draw.Add(() =>
        {
            title.Text = _model.ContentTitle;
            reset.IsVisible = !_model.IsFiltering;
            ToolTipProperties.SetText(reset, _model.ResetPageToolTip);
            Say(found, _model.HasNoResults ? _model.NoResultsText : _model.ResultSummary);
            Announce(_model.IsFiltering ? found.Text : string.Empty);
        });

        Label problems = Text(string.Empty, 14);
        Label saveError = Text(string.Empty, 14);
        saveError.AutomationId = "Settings_SaveError";
        Button open = Act("Open settings.json", _model.OpenSettingsFileCommand, "Settings_BannerOpenFile");
        Button resetFile = Act("Reset Settings File...", _model.ResetSettingsFileCommand, "Settings_BannerResetFile");
        var banner = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = 12,
            Children = { Text("settings.json has problems", 15, bold: true), problems, new HorizontalStackLayout { Spacing = 8, Children = { open, resetFile } } },
        };
        banner.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb("#fff4ce"), Color.FromArgb("#433519"));
        banner.AutomationId = "Settings_Diagnostics";
        _draw.Add(() =>
        {
            banner.IsVisible = _model.HasDiagnostics;
            problems.Text = string.Join("\n", _model.DiagnosticLines)
                + (_model.HasBlockingProblem ? "\n\nFolio will not change the file while it cannot be used. Fix it (Open settings.json) or reset it." : string.Empty);
            Say(saveError, _model.SaveError ?? string.Empty);
        });

        var line = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], MinimumHeightRequest = 34 };
        line.Add(title, 0, 0);
        line.Add(reset, 1, 0);
        return new VerticalStackLayout { Spacing = 8, Padding = new Thickness(0, 0, 20, 10), Children = { banner, saveError, line, found } };
    }

    private View Cards()
    {
        var all = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(0, 0, 20, 24) };
        foreach (SettingsPageViewModel page in _model.Pages)
        {
            Label title = Text(page.Title, 18, bold: true);
            title.Margin = new Thickness(0, 10, 0, 0);
            SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level2);
            all.Add(title);
            _draw.Add(() => title.IsVisible = _model.IsFiltering && page.IsShown);
            foreach (IGrouping<string, SettingRowViewModel> group in _model.AllRows.Where(r => r.Info.PageId == page.Id).GroupBy(r => r.Info.GroupId))
            {
                SettingsGroupViewModel shown = _model.Groups[group.Key];
                if (shown.ShowHeading)
                {
                    Label heading = Text(shown.Heading, 15, bold: true);
                    heading.Margin = new Thickness(0, 10, 0, 0);
                    SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level3);
                    all.Add(heading);
                    _draw.Add(() => heading.IsVisible = page.IsShown && shown.IsVisible);
                }

                foreach (SettingRowViewModel row in group) all.Add(Card(page, row));
            }
        }

        return all;
    }

    /// <summary>One setting: its name and what it does, its control at the right or below, and Reset while it is changed.</summary>
    private Border Card(SettingsPageViewModel page, SettingRowViewModel row)
    {
        (View? side, View? below) = ControlOf(row);
        Label label = Text(row.Label, 15, bold: true);
        Label description = Text(row.Description, 14);
        var words = new VerticalStackLayout { Spacing = 3, VerticalOptions = LayoutOptions.Center, Children = { label, description } };
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(ResetWidth), new(GridLength.Auto)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 10 };
        grid.Add(words, 0, 0);
        if (side is not null) grid.Add(side, 2, 0);
        if (row.Info.Key is not null && row.Id != "keyboard.shortcuts") // the shortcuts have Reset and Reset All of their own
        {
            Button reset = Act("Reset", row.ResetCommand, "Reset_" + row.Id);
            reset.HorizontalOptions = LayoutOptions.End;
            reset.VerticalOptions = LayoutOptions.Center;
            grid.Add(reset, 1, 0); // its place is kept free: nothing below may move away from under the pointer when a setting changes
            _draw.Add(() =>
            {
                reset.IsVisible = row.IsChanged;
                ToolTipProperties.SetText(reset, row.ResetToolTip);
                SemanticProperties.SetDescription(reset, row.ResetName);
            });
        }

        if (below is not null)
        {
            below.Margin = new Thickness(0, 10, 0, 0);
            grid.Add(below, 0, 1);
            grid.SetColumnSpan(below, 3);
        }

        var card = new Border { Content = grid, Padding = new Thickness(14, 10), StrokeThickness = 1, StrokeShape = new RoundRectangle { CornerRadius = 7 }, Margin = new Thickness(row.IsChild ? 24 : 0, 0, 0, 0), AutomationId = "Row_" + row.Id };
        card.SetAppThemeColor(BackgroundColorProperty, Colors.White, Color.FromArgb("#242424"));
        card.SetAppTheme(Border.StrokeProperty, new SolidColorBrush(Color.FromArgb("#d0d0d0")), new SolidColorBrush(Color.FromArgb("#4a4a4a")));
        _draw.Add(() => card.IsVisible = page.IsShown && row.IsVisible);
        return card;
    }

    // ---- the settings ----

    private (View? Side, View? Below) ControlOf(SettingRowViewModel row) => row.Id switch
    {
        "theme" => (Choice(row, _model.ThemeChoices, () => _model.Theme, v => _model.Theme = v), null),
        "editor.zoom" => Number(row, () => _model.ZoomPercentText, v => _model.ZoomPercentText = v, () => _model.ZoomPercentError, null, (text, up) => NumberSteps.NextZoom(text, up)),
        "display.colorTabsByRepository" => (Toggle(row, () => _model.ColorTabsByRepository, v => _model.ColorTabsByRepository = v), null),
        "watchMode.default" => (Choice(row, _model.WatchModeChoices, () => _model.WatchModeDefault, v => _model.WatchModeDefault = v), null),
        "editor.changeMarks" => (Choice(row, _model.ChangeMarksChoices, () => _model.ChangeMarks, v => _model.ChangeMarks = v), Text(_model.ChangeMarksExplanation, 14)),
        "autosave.enabled" => (Toggle(row, () => _model.AutosaveEnabled, v => _model.AutosaveEnabled = v), null),
        "autosave.delayMs" => Number(row, () => _model.AutosaveDelayText, v => _model.AutosaveDelayText = v, () => _model.AutosaveDelayError, ("second", "seconds"), Steps(0.5, 0.25, 600), enabled: () => _model.IsAutosaveDelayEnabled),
        "hotExit" => (Toggle(row, () => _model.HotExit, v => _model.HotExit = v), null),
        "view.defaultMode" => (Choice(row, _model.DefaultViewModeChoices, () => _model.DefaultViewMode, v => _model.DefaultViewMode = v), null),
        "history.enabled" => (Toggle(row, () => _model.HistoryEnabled, v => _model.HistoryEnabled = v), null),
        "history.maxAgeDays" => Number(row, () => _model.HistoryMaxAgeDaysText, v => _model.HistoryMaxAgeDaysText = v, () => _model.HistoryMaxAgeDaysError, ("day", "days"), Steps(1, 1, 3650), _model.CommitHistoryLimitsCommand),
        "history.maxVersionsPerFile" => Number(row, () => _model.HistoryMaxVersionsText, v => _model.HistoryMaxVersionsText = v, () => _model.HistoryMaxVersionsError, ("version", "versions"), Steps(10, 1, 10000), _model.CommitHistoryLimitsCommand),
        "history.maxTotalBytes" => Number(row, () => _model.HistoryMaxTotalMibText, v => _model.HistoryMaxTotalMibText = v, () => _model.HistoryMaxTotalError, ("MiB", "MiB"), Steps(256, 16, 1048576), _model.CommitHistoryLimitsCommand),
        "#historyStorage" => (null, HistoryStorage()),
        "#historyExcluded" => (null, Text(_model.HistoryExcludedPatternsText, 14)),
        "history.exclude" => (null, StringList(_model.UserHistoryExclusions)),
        "#commentsStorage" => (null, CommentsStorage()),
        "git.status" => (Toggle(row, () => _model.ShowGitStatus, v => _model.ShowGitStatus = v), null),
        "search.excludedFolders" => (null, StringList(_model.ExcludedFolders)),
        "largeFile.previewThresholdBytes" => Number(row, () => _model.PreviewThresholdMibText, v => _model.PreviewThresholdMibText = v, () => _model.PreviewThresholdError, ("MiB", "MiB"), Steps(1, 0.0625, 1048576)),
        "editor.wordWrap" => (Toggle(row, () => _model.WordWrap, v => _model.WordWrap = v), null),
        "editor.lineNumbers" => (Toggle(row, () => _model.LineNumbers, v => _model.LineNumbers = v), null),
        "editor.fontSize" => Number(row, () => _model.FontSizeText, v => _model.FontSizeText = v, () => _model.FontSizeError, ("point", "points"), Steps(1, 6, 72)),
        "editor.minimap" => (Toggle(row, () => _model.Minimap, v => _model.Minimap = v), null),
        "markdown.customCss" => (Toggle(row, () => _model.CustomCss, v => _model.CustomCss = v), Act("Open Stylesheet", _model.OpenStylesheetCommand, "Settings_OpenStylesheet")),
        "html.scriptsEnabledByDefault" => (Toggle(row, () => _model.ScriptsEnabledByDefault, v => _model.ScriptsEnabledByDefault = v), null),
        "html.openLinksWithoutAsking" => (null, StringList(_model.LinkSites)),
        "print.pageSize" => (null, Choice(row, _model.PrintPageSizeChoices, () => _model.PrintPageSize, v => _model.PrintPageSize = v)),
        "print.orientation" => (Choice(row, _model.PrintOrientationChoices, () => _model.PrintOrientation, v => _model.PrintOrientation = v), null),
        "print.marginMm" => Number(row, () => _model.PrintMarginMmText, v => _model.PrintMarginMmText = v, () => _model.PrintMarginMmError, ("mm", "mm"), Steps(1, PrintSettings.MinMarginMm, PrintSettings.MaxMarginMm)),
        "print.theme" => (null, Choice(row, _model.PrintThemeChoices, () => _model.PrintTheme, v => _model.PrintTheme = v)),
        "print.backgrounds" => (Toggle(row, () => _model.PrintBackgrounds, v => _model.PrintBackgrounds = v), null),
        "print.headerAndFooter" => (Toggle(row, () => _model.PrintHeaderAndFooter, v => _model.PrintHeaderAndFooter = v), null),
        "connections.claudeSessions" => (Toggle(row, () => _model.ClaudeSessionsConnection, v => _model.ClaudeSessionsConnection = v), Drawn(() => _model.ClaudeSessionsStateText)),
        "connections.inboxToasts" => (Toggle(row, () => _model.InboxToasts, v => _model.InboxToasts = v),
            Drawn(() => _notifications.IsRefused ? "macOS does not show notifications of Folio. To allow them, open System Settings > Notifications > Folio." : string.Empty)),
        "keyboard.shortcuts" => (null, _model.Shortcuts is { } shortcuts ? Shortcuts(shortcuts) : null),
        "#version" => (Text(_model.VersionText, 15, middle: true), null),
        "#settingsFile" => (null, SettingsFile()),
        _ => throw new NotSupportedException($"The setting {row.Id} has no control in the Mac's Settings window."),
    };

    private void OnRefusalChanged(object? sender, EventArgs e) => Draw();

    /// <summary>A line below a setting that says how things stand; none while it is empty.</summary>
    private Label Drawn(Func<string> text)
    {
        Label label = Text(string.Empty, 14);
        _draw.Add(() => Say(label, text()));
        return label;
    }

    private static Func<string, bool, string?> Steps(double step, double minimum, double maximum) => (text, up) => NumberSteps.Next(text, up ? step : -step, minimum, maximum);

    private Switch Toggle(SettingRowViewModel row, Func<bool> get, Action<bool> set) => Toggle(get, set, "Setting_" + row.Id, row.Label, needsFile: true, row.HelpText);

    private Switch Toggle(Func<bool> get, Action<bool> set, string id, string name, bool needsFile, string? help = null)
    {
        var toggle = new Switch { AutomationId = id, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        Name(toggle, name, help);
        toggle.HandlerChanged += (_, _) =>
        {
            // The Mac would draw a small check box.
            if (toggle.Handler?.PlatformView is UISwitch native) native.PreferredStyle = UISwitchStyle.Sliding;
        };
        toggle.Toggled += (_, e) => Take(() => set(e.Value));
        _draw.Add(() =>
        {
            toggle.IsToggled = get();
            toggle.IsEnabled = !needsFile || _model.IsEditable;
        });
        return toggle;
    }

    private HorizontalStackLayout Choice<T>(SettingRowViewModel row, IReadOnlyList<SettingsChoice<T>> choices, Func<T> get, Action<T> set)
    {
        var line = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center, AutomationId = "Setting_" + row.Id };
        foreach (SettingsChoice<T> choice in choices)
        {
            Button button = FolioWindowPage.MakeButton(choice.Label, () => Take(() => set(choice.Value)));
            SemanticProperties.SetHint(button, row.HelpText);
            line.Add(button);
            _draw.Add(() =>
            {
                bool selected = EqualityComparer<T>.Default.Equals(get(), choice.Value);
                FolioWindowPage.SetSelected(button, selected);
                button.IsEnabled = _model.IsEditable;
                SemanticProperties.SetDescription(button, $"{row.Label}: {choice.Label}" + (selected ? ", selected" : string.Empty));
            });
        }

        return line;
    }

    private (View Side, View Below) Number(
        SettingRowViewModel row, Func<string> get, Action<string> set, Func<string?> error, (string One, string Many)? unit, Func<string, bool, string?> next, ICommand? commit = null, Func<bool>? enabled = null)
    {
        Entry box = Box(string.Empty, "Setting_" + row.Id, row.Label, row.HelpText);
        box.WidthRequest = 90;
        box.HorizontalTextAlignment = TextAlignment.End;
        box.TextChanged += (_, e) => Take(() => set(e.NewTextValue ?? string.Empty));
        Button less = StepButton("−", up: false);
        Button more = StepButton("+", up: true);
        if (commit is not null)
        {
            box.Completed += (_, _) => commit.Execute(null);
            box.Unfocused += (_, _) => commit.Execute(null);
            _finish.Add(() => commit.Execute(null));
        }

        var line = new HorizontalStackLayout { Spacing = 4, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Children = { less, box, more } };
        if (unit is { } words)
        {
            Label word = Text(words.Many, 14, middle: true);
            word.WidthRequest = 58; // the boxes stand under each other, and stay in place when "seconds" becomes "second"
            line.Add(word);
            _draw.Add(() => word.Text = double.TryParse(get(), out double value) ? SettingsCatalog.UnitFor(value, words.One, words.Many) : words.Many);
        }

        Label problem = Text(string.Empty, 14, bold: true);
        problem.AutomationId = "Error_" + row.Id;
        _draw.Add(() =>
        {
            if (box.Text != get()) box.Text = get();
            box.IsEnabled = less.IsEnabled = more.IsEnabled = _model.IsEditable && enabled?.Invoke() != false;
            Say(problem, error() ?? string.Empty);
        });
        return (line, problem);

        Button StepButton(string sign, bool up)
        {
            Button button = FolioWindowPage.MakeButton(sign, () => Take(() =>
            {
                if (next(get(), up) is not { } text) return;
                set(text);
                commit?.Execute(null);
            }));
            SemanticProperties.SetDescription(button, (up ? "Increase " : "Decrease ") + row.Label);
            return button;
        }
    }

    private VerticalStackLayout HistoryStorage()
    {
        Label folder = Text(_model.HistoryFolderText, 14);
        Label space = Text(string.Empty, 14);
        Label status = Text(string.Empty, 14);
        _draw.Add(() =>
        {
            Say(space, _model.HistorySpaceText);
            Say(status, _model.HistoryStatusText);
        });
        return new VerticalStackLayout
        {
            Spacing = 8,
            Children = { folder, space, status, Buttons(Act("Clear History...", _model.ClearHistoryCommand, "Settings_ClearHistory"), Act("Show in Finder", _model.OpenHistoryFolderCommand, "Settings_OpenHistoryFolder")) },
        };
    }

    private VerticalStackLayout CommentsStorage()
    {
        Label status = Text(string.Empty, 14);
        _draw.Add(() => Say(status, _model.CommentsStatusText));
        return new VerticalStackLayout { Spacing = 8, Children = { status, Buttons(Act("Delete All Comments...", _model.DeleteAllCommentsCommand, "Settings_DeleteAllComments")) } };
    }

    private VerticalStackLayout SettingsFile() => new()
    {
        Spacing = 8,
        Children =
        {
            Text(_model.SettingsFilePath, 14),
            Buttons(
                Act("Open settings.json", _model.OpenSettingsFileCommand, "Settings_OpenFile"),
                Act("Show in Finder", _model.OpenSettingsFolderCommand, "Settings_OpenFolder"),
                Act("Reset Settings File...", _model.ResetSettingsFileCommand, "Settings_ResetFile")),
        },
    };

    /// <summary>A list of names the user keeps: each in a box with Remove, and a box for a new one. A box is taken when the keyboard leaves it.</summary>
    private VerticalStackLayout StringList(StringListEditorViewModel list)
    {
        Label summary = Text(string.Empty, 14);
        var rows = new VerticalStackLayout { Spacing = 6 };
        List<(StringListRowViewModel Row, Entry Box, Label Problem)> shown = [];
        Entry box = Box(string.Empty, "New_" + list.ListName, list.NewName, list.NewHelp);
        box.MaxLength = list.MaxLength;
        box.TextChanged += (_, e) => Take(() => list.NewText = e.NewTextValue ?? string.Empty);
        box.Completed += (_, _) =>
        {
            if (list.AddCommand.CanExecute(null)) list.AddCommand.Execute(null);
        };
        Button add = Act("Add", list.AddCommand, "Add_" + list.ListName);
        add.HorizontalOptions = LayoutOptions.Fill;
        SemanticProperties.SetDescription(add, list.AddName);
        var line = new Grid { ColumnDefinitions = [new(GridLength.Star), new(90)], ColumnSpacing = 8 };
        line.Add(box, 0, 0);
        line.Add(add, 1, 0);
        Label problem = Text(string.Empty, 14, bold: true);

        list.PropertyChanged += OnChanged;
        ((INotifyCollectionChanged)list.Rows).CollectionChanged += (_, _) => Build();
        _finish.Add(() =>
        {
            foreach ((StringListRowViewModel row, Entry entry, _) in shown.ToArray()) Hand(row, entry);
        });
        _draw.Add(() =>
        {
            Say(summary, list.Summary);
            if (box.Text != list.NewText) box.Text = list.NewText;
            box.IsEnabled = _model.IsEditable;
            Say(problem, list.NewError ?? string.Empty);
            foreach ((StringListRowViewModel row, Entry entry, Label wrong) in shown)
            {
                if (!entry.IsFocused && entry.Text != row.Text) entry.Text = row.Text;
                entry.IsEnabled = _model.IsEditable;
                Say(wrong, row.Error ?? string.Empty);
            }
        });
        Build();
        return new VerticalStackLayout { Spacing = 8, Children = { summary, rows, line, problem } };

        void Build()
        {
            foreach ((StringListRowViewModel row, _, _) in shown) row.PropertyChanged -= OnChanged;
            shown.Clear();
            rows.Clear();
            foreach (StringListRowViewModel row in list.Rows)
            {
                Entry entry = Box(string.Empty, "Item_" + list.ListName, row.EditName, row.HelpText);
                entry.MaxLength = row.MaxLength;
                entry.Text = row.Text;
                entry.Completed += (_, _) => Hand(row, entry);
                entry.Unfocused += (_, _) => Hand(row, entry);
                Button remove = FolioWindowPage.MakeButton("Remove", () => row.RemoveCommand.Execute(null));
                SemanticProperties.SetDescription(remove, row.RemoveName);
                Label wrong = Text(string.Empty, 14, bold: true);
                wrong.IsVisible = false;
                var item = new Grid { ColumnDefinitions = [new(GridLength.Star), new(90)], ColumnSpacing = 8 };
                item.Add(entry, 0, 0);
                item.Add(remove, 1, 0);
                rows.Add(item);
                rows.Add(wrong);
                row.PropertyChanged += OnChanged;
                shown.Add((row, entry, wrong));
            }

            QueueDraw();
        }

        void Hand(StringListRowViewModel row, Entry entry)
        {
            if (!_ended && list.Rows.Contains(row) && entry.Text != row.Text) row.Text = entry.Text ?? string.Empty;
        }
    }

    private VerticalStackLayout Shortcuts(ShortcutEditorViewModel editor)
    {
        Entry search = Box("Search commands and keys", "Shortcuts_Search", "Search commands and keys");
        search.ClearButtonVisibility = ClearButtonVisibility.WhileEditing;
        search.TextChanged += (_, e) => Take(() => editor.SearchText = e.NewTextValue ?? string.Empty);
        Label summary = Text(string.Empty, 14);
        Label problems = Text(string.Empty, 14);
        var list = new ShortcutList { Model = editor, HeightRequest = 330 };
        Label status = Text(string.Empty, 15, bold: true);
        status.AutomationId = "Shortcuts_Status";
        Label error = Text(string.Empty, 15, bold: true);
        error.AutomationId = "Shortcuts_Error";
        Button change = Act("Change...", editor.ChangeCommand, "Shortcuts_Change");
        Button remove = Act("Remove", editor.RemoveCommand, "Shortcuts_Remove");
        Button reset = Act("Reset", editor.ResetCommand, "Shortcuts_Reset");
        Button all = Act("Reset All...", editor.ResetAllCommand, "Shortcuts_ResetAll");
        Button accept = Act(string.Empty, editor.AcceptCommand, "Shortcuts_Accept");
        Button cancel = Act("Cancel", editor.CancelCommand, "Shortcuts_Cancel");
        editor.PropertyChanged += OnChanged;
        _draw.Add(() =>
        {
            if (search.Text != editor.SearchText) search.Text = editor.SearchText;
            search.IsEnabled = !editor.IsBusy;
            summary.Text = editor.Summary;
            Say(problems, editor.ProblemsText);
            Say(status, editor.StatusText);
            Say(error, editor.ErrorText);
            change.IsVisible = remove.IsVisible = reset.IsVisible = all.IsVisible = !editor.IsBusy;
            accept.IsVisible = editor.IsAsking;
            accept.Text = editor.AcceptText;
            cancel.IsVisible = editor.IsBusy;
            if (editor.IsBusy || editor.ErrorText.Length > 0) Announce(editor.ErrorText.Length > 0 ? editor.ErrorText : editor.StatusText);
        });
        return new VerticalStackLayout { Spacing = 8, Children = { search, summary, problems, list, status, error, Buttons(change, remove, reset, all, accept, cancel) } };
    }

    // ---- small parts ----

    private static Label Text(string text, double size, bool bold = false, bool middle = false)
    {
        var label = new Label { Text = text, FontSize = size, LineBreakMode = LineBreakMode.WordWrap, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None };
        if (middle) label.VerticalOptions = LayoutOptions.Center;
        FolioWindowPage.SetTextColor(label);
        return label;
    }

    private static Entry Box(string placeholder, string id, string name, string? help = null)
    {
        var box = new Entry { Placeholder = placeholder, FontSize = 15, AutomationId = id, IsSpellCheckEnabled = false, IsTextPredictionEnabled = false, VerticalOptions = LayoutOptions.Center };
        box.SetAppThemeColor(Entry.TextColorProperty, Colors.Black, Colors.White);
        Name(box, name, help);
        box.HandlerChanged += (_, _) =>
        {
            if (box.Handler?.PlatformView is not UITextField native) return;
            native.AutocapitalizationType = UITextAutocapitalizationType.None;
            native.SmartQuotesType = UITextSmartQuotesType.No;
            native.SmartDashesType = UITextSmartDashesType.No;
            native.InlinePredictionType = UITextInlinePredictionType.No;
            // The Mac's own edge cannot be seen on a white card.
            native.Layer.BorderWidth = 1;
            native.Layer.BorderColor = UIColor.Gray.CGColor;
            native.Layer.CornerRadius = 5;
        };
        return box;
    }

    private static HorizontalStackLayout Buttons(params Button[] buttons)
    {
        var line = new HorizontalStackLayout { Spacing = 8 };
        foreach (Button button in buttons) line.Add(button);
        return line;
    }

    private static void Name(View view, string name, string? help)
    {
        SemanticProperties.SetDescription(view, name);
        if (help is not null) SemanticProperties.SetHint(view, help);
    }

    private static void Say(Label label, string text)
    {
        label.Text = text;
        label.IsVisible = text.Length > 0;
    }

    private Button Act(string title, ICommand command, string id)
    {
        Button button = FolioWindowPage.MakeButton(title, () =>
        {
            if (command.CanExecute(null)) command.Execute(null);
        });
        button.AutomationId = id;
        button.HorizontalOptions = LayoutOptions.Start;
        command.CanExecuteChanged += (_, _) => QueueDraw();
        _draw.Add(() => button.IsEnabled = command.CanExecute(null));
        return button;
    }

    private void Announce(string text)
    {
        if (text == _said) return;
        _said = text;
        if (text.Length > 0 && UIAccessibility.IsVoiceOverRunning) UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, new NSString(text));
    }

    /// <summary>Something the user did. The controls say the same when they are only drawn; that is not the user's doing.</summary>
    private void Take(Action change)
    {
        if (_drawing || _ended) return;
        change();
        QueueDraw(); // also when the model refused it: the control goes back
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => QueueDraw();

    /// <summary>The model reports a change in many small steps; the page is drawn once after them.</summary>
    private void QueueDraw()
    {
        if (_queued || _ended) return;
        _queued = true;
        Dispatcher.Dispatch(Draw);
    }

    private void Draw()
    {
        _queued = false;
        if (_ended) return;
        _drawing = true;
        try
        {
            foreach (Action draw in _draw) draw();
        }
        finally
        {
            _drawing = false;
        }

        if (_shownTitle == _model.ContentTitle) return;
        _shownTitle = _model.ContentTitle;
        _ = _scroll.ScrollToAsync(0, 0, false);
    }
}
