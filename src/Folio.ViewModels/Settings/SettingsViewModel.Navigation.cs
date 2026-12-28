using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Settings;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The settings window's pages, search, "Changed only" filter, per-setting and per-page reset, and its action buttons
/// (folio-5l5, ADR 0808). Rows, groups and pages come from <see cref="SettingsCatalog"/>.
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>The template written when "Open stylesheet" finds no <c>preview.css</c>. Comments only, so it changes nothing.</summary>
    internal static string StylesheetTemplate { get; } =
        $"/* Folio preview stylesheet (styles{Path.DirectorySeparatorChar}preview.css in the settings folder).\n" +
        "   Applied to rendered Markdown and CSV previews while \"Use my preview stylesheet\" is on in Settings, Preview.\n" +
        "   Folio follows changes to this file as you save it. Examples:\n" +
        "\n" +
        "   .markdown-body { font-family: Georgia, serif; }\n" +
        "   .markdown-body h1 { color: #0b5cad; }\n" +
        "*/\n";

    private List<SettingRowViewModel> _rows = [];
    private List<SettingsGroupViewModel> _groups = [];
    private List<SettingsPageViewModel> _pages = [];
    private SettingsPageViewModel _currentPage = null!;
    private string _searchText = string.Empty;
    private bool _changedOnly;
    private AsyncRelayCommand _resetPageCommand = null!;
    private AsyncRelayCommand _openStylesheetCommand = null!;
    private AsyncRelayCommand _openFolderCommand = null!;
    private AsyncRelayCommand _checkForUpdatesCommand = null!;
    private AsyncRelayCommand _showShortcutsCommand = null!;
    private AsyncRelayCommand _showWhatsNewCommand = null!;

    /// <summary>The pages, in list order.</summary>
    public IReadOnlyList<SettingsPageViewModel> Pages => _pages;

    /// <summary>Rows by id (settings key or action row name), for XAML: <c>Rows[editor.wordWrap]</c>.</summary>
    public SettingRowLookup Rows { get; private set; } = null!;

    /// <summary>Every row, in catalogue order.</summary>
    public IReadOnlyList<SettingRowViewModel> AllRows => _rows;

    /// <summary>Groups by id, for XAML: <c>Groups[files.saving]</c>.</summary>
    public SettingsGroupLookup Groups { get; private set; } = null!;

    /// <summary>The page shown when there is no search or filter (never null).</summary>
    public SettingsPageViewModel CurrentPage => _currentPage;

    /// <summary>
    /// The page list's selection: <see cref="CurrentPage"/>, or null while a search or filter replaces the page. Choosing a
    /// page shows it and ends the search.
    /// </summary>
    public SettingsPageViewModel? SelectedPage
    {
        get => IsFiltering ? null : _currentPage;
        set
        {
            if (value is null)
            {
                return; // the list clears its selection while searching
            }

            bool changed = !ReferenceEquals(value, _currentPage);
            _currentPage = value;
            if (IsFiltering)
            {
                _searchText = string.Empty;
                _changedOnly = false;
                OnPropertyChanged(nameof(SearchText));
                OnPropertyChanged(nameof(ChangedOnly));
            }
            else if (!changed)
            {
                return;
            }

            ApplyFilter();
        }
    }

    /// <summary>The search box's text. Matches labels, descriptions, group and page names, JSON keys and keywords.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            value ??= string.Empty;
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Show only settings that differ from their defaults (the "Changed only" filter).</summary>
    public bool ChangedOnly
    {
        get => _changedOnly;
        set
        {
            if (SetProperty(ref _changedOnly, value))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>True while a search or the "Changed only" filter replaces the page with results.</summary>
    public bool IsFiltering => _searchText.Trim().Length > 0 || _changedOnly;

    /// <summary>The heading over the content: the page title, "Search results" or "Changed settings".</summary>
    public string ContentTitle => !IsFiltering ? _currentPage.Title : _searchText.Trim().Length > 0 ? "Search results" : "Changed settings";

    /// <summary>How many settings the search or filter found, for example '6 settings match "size"'; empty without one.</summary>
    public string ResultSummary
    {
        get
        {
            if (!IsFiltering)
            {
                return string.Empty;
            }

            int count = _rows.Count(r => r.IsVisible && !r.Info.IsPointer); // a pointer to another page is not a setting
            string query = _searchText.Trim();
            string what = count == 1 ? "1 setting" : count.ToString(CultureInfo.CurrentCulture) + " settings";
            return query.Length == 0
                ? what + (count == 1 ? " differs" : " differ") + " from the default"
                : what + (count == 1 ? " matches" : " match") + " \"" + query + "\"" + (_changedOnly ? " and changed" : string.Empty);
        }
    }

    /// <summary>True when a search or filter found nothing.</summary>
    public bool HasNoResults => IsFiltering && !_rows.Any(r => r.IsVisible);

    /// <summary>What to say when nothing matches.</summary>
    public string NoResultsText => _searchText.Trim().Length > 0
        ? "No settings match \"" + _searchText.Trim() + "\"" + (_changedOnly ? " among the changed ones." : ".")
        : "Every setting has its default value.";

    /// <summary>"Reset this page...": puts every changed setting on the current page back to its default, after a confirmation listing them.</summary>
    public IAsyncRelayCommand ResetPageCommand => _resetPageCommand;

    /// <summary>The reset button's tooltip: what it would change.</summary>
    public string ResetPageToolTip => _currentPage.ChangedCount switch
    {
        0 => "Every setting on this page has its default value.",
        1 => "One setting on this page differs from the default.",
        int n => n.ToString(CultureInfo.CurrentCulture) + " settings on this page differ from the default.",
    };

    /// <summary>True when this copy writes the Windows integration settings to Windows.</summary>
    public bool WindowsIntegrationApplies => _services.WindowsIntegrationApplies;

    /// <summary>"Folio 0.8.0", or "Folio" when the version is not known.</summary>
    public string VersionText => _services.Version is { Length: > 0 } v ? "Folio " + v : "Folio";

    /// <summary>Why "Check for updates now" is unavailable, or null.</summary>
    public string? CheckForUpdatesUnavailableReason => _services.CheckForUpdates is null
        ? "Updates are checked only in the installed Folio."
        : null;

    /// <summary>Runs Check for Updates (the same command as the Help menu).</summary>
    public IAsyncRelayCommand CheckForUpdatesCommand => _checkForUpdatesCommand;

    /// <summary>Opens the release notes of the running version in a read-only tab (ADR 0822).</summary>
    public IAsyncRelayCommand ShowWhatsNewCommand => _showWhatsNewCommand;

    /// <summary>True when "What's new in this version" is offered at all (installed or packed copies carry notes).</summary>
    public bool CanShowWhatsNew => _services.ShowWhatsNew is not null && (_services.CanShowWhatsNew?.Invoke() ?? true);

    /// <summary>Opens the Command Palette, which lists every command with its shortcut.</summary>
    public IAsyncRelayCommand ShowKeyboardShortcutsCommand => _showShortcutsCommand;

    /// <summary>Opens <c>styles\preview.css</c> in a tab, first creating it from a commented template if it does not exist (never overwrites).</summary>
    public IAsyncRelayCommand OpenStylesheetCommand => _openStylesheetCommand;

    /// <summary>True when "Open stylesheet" is offered.</summary>
    public bool CanOpenStylesheet => _services.StylesheetPath is not null && _openFile is not null;

    /// <summary>Shows the settings folder (settings.json selected) in File Explorer.</summary>
    public IAsyncRelayCommand OpenSettingsFolderCommand => _openFolderCommand;

    /// <summary>True when "Open folder" is offered.</summary>
    public bool CanOpenSettingsFolder => _services.RevealInExplorer is not null;

    /// <summary>Ends a search and the filter (Esc in the search box). False when there was none (a second Esc closes the window).</summary>
    public bool ClearFilter()
    {
        if (!IsFiltering)
        {
            return false;
        }

        _searchText = string.Empty;
        _changedOnly = false;
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(ChangedOnly));
        ApplyFilter();
        return true;
    }

    /// <summary>Shows the next (or previous) page, wrapping around (Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+PgDn, Ctrl+PgUp).</summary>
    public void ShowAdjacentPage(int direction)
    {
        int index = _pages.IndexOf(_currentPage);
        int next = ((index + Math.Sign(direction)) % _pages.Count + _pages.Count) % _pages.Count;
        SelectedPage = _pages[next];
    }

    /// <summary>Shows the page with <paramref name="id"/> (the Preview page's "Go to Privacy and security").</summary>
    public void ShowPage(string id) => SelectedPage = _pages.First(p => p.Id == id);

    private void InitializeNavigation()
    {
        SettingsContents contents = SettingsCatalog.For(_services.Platform);
        _rows = [.. contents.Rows.Select(info => new SettingRowViewModel(info, contents, ResetRowAsync))];
        _groups = [.. contents.Groups.Select(g => new SettingsGroupViewModel(g, contents))];
        _pages = [.. contents.Pages.Select(p => new SettingsPageViewModel(p))];
        _currentPage = _pages[0];
        Rows = new SettingRowLookup(_rows);
        Groups = new SettingsGroupLookup(_groups);
        foreach (SettingRowViewModel row in _rows)
        {
            row.IsAvailable = !row.Info.InstalledOnly || _services.WindowsIntegrationApplies;
            row.IsPresent = row.Id switch
            {
                "#defaultApp" => DefaultApp is not null,
                "#historyStorage" => HasHistoryService,
                "#commentsStorage" => HasCommentsService,
                "#eponine" or "issues.otherDocuments" => ShowsEponine,
                _ => true,
            };
            row.DefaultText = row.Info.Format?.Invoke(FolioSettings.Defaults) ?? string.Empty;
        }

        _resetPageCommand = new AsyncRelayCommand(ResetPageAsync, () => !_disposed && IsEditable && !IsFiltering && _currentPage.ChangedCount > 0);
        _openStylesheetCommand = new AsyncRelayCommand(OpenStylesheetAsync, () => !_disposed && CanOpenStylesheet);
        _openFolderCommand = new AsyncRelayCommand(OpenSettingsFolderAsync, () => !_disposed && CanOpenSettingsFolder);
        _checkForUpdatesCommand = new AsyncRelayCommand(
            async () =>
            {
                await _services.CheckForUpdates!().ConfigureAwait(true);
                _checkForUpdatesCommand.NotifyCanExecuteChanged();
            },
            () => !_disposed && _services.CheckForUpdates is not null && (_services.CanCheckForUpdates?.Invoke() ?? true));
        _showWhatsNewCommand = new AsyncRelayCommand(() => _services.ShowWhatsNew!(), () => !_disposed && _services.ShowWhatsNew is not null);
        _showShortcutsCommand = new AsyncRelayCommand(() => _services.ShowCommandPalette!(), () => !_disposed && _services.ShowCommandPalette is not null);
        RefreshRows();
    }

    /// <summary>Takes the changed markers from the settings now shown, then the filter (a reset may hide a row from "Changed only").</summary>
    private void RefreshRows()
    {
        if (Rows is null)
        {
            return; // called from the constructor before the rows exist
        }

        foreach (SettingRowViewModel row in _rows)
        {
            row.IsChanged = row.Info.Key is { } key && !SettingsStore.IsDefault(_shown, key);
            if (row.Id is "#eponine" or "issues.otherDocuments")
            {
                row.IsPresent = ShowsEponine;
            }
        }

        foreach (SettingsPageViewModel page in _pages)
        {
            page.ChangedCount = _rows.Count(r => r.Info.PageId == page.Id && r.IsChanged);
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        bool filtering = IsFiltering;
        string[] terms = _searchText.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        foreach (SettingRowViewModel row in _rows)
        {
            bool matches = row.IsPresent
                && (!_changedOnly || row.IsChanged)
                && row.Matches(terms);
            row.IsVisible = filtering ? matches : row.IsPresent;
        }

        foreach (SettingsGroupViewModel group in _groups)
        {
            group.IsVisible = _rows.Any(r => r.Info.GroupId == group.Info.Id && r.IsVisible);
        }

        foreach (SettingsPageViewModel page in _pages)
        {
            int matches = filtering ? _rows.Count(r => r.Info.PageId == page.Id && r.IsVisible && !r.Info.IsPointer) : 0;
            bool anyVisible = filtering && _rows.Any(r => r.Info.PageId == page.Id && r.IsVisible);
            page.IsFiltering = filtering;
            page.MatchCount = matches;
            page.IsShown = filtering ? anyVisible : ReferenceEquals(page, _currentPage);
            if (filtering && _rows.Any(r => r.Info.PageId == page.Id && r.Info.Advanced && r.IsVisible))
            {
                page.IsAdvancedExpanded = true; // a match in "Advanced" opens it
            }
        }

        OnPropertyChanged(nameof(IsFiltering));
        OnPropertyChanged(nameof(SelectedPage));
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(ContentTitle));
        OnPropertyChanged(nameof(ResultSummary));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(NoResultsText));
        OnPropertyChanged(nameof(ResetPageToolTip));
        _resetPageCommand?.NotifyCanExecuteChanged();
    }

    private Task ResetRowAsync(SettingRowViewModel row)
    {
        if (row.Info.Key == ShortcutsKey && Shortcuts is { } shortcuts && !_disposed)
        {
            return shortcuts.ResetAllAsync(); // many shortcuts at once: asks first
        }

        if (row.Info.Key is { } key && !_disposed)
        {
            ResetKeys([key]);
        }

        return Task.CompletedTask;
    }

    private async Task ResetPageAsync()
    {
        SettingsPageViewModel page = _currentPage;
        SettingRowViewModel[] changed = [.. _rows.Where(r => r.Info.PageId == page.Id && r.IsChanged)];
        if (changed.Length == 0)
        {
            return;
        }

        bool confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest("Reset " + page.Title, DescribePageReset(changed), "Reset")).ConfigureAwait(true);
        if (!confirmed || _disposed)
        {
            return;
        }

        ResetKeys([.. changed.Select(r => r.Info.Key!)]);
    }

    /// <summary>The confirmation text: each setting from its value to its default, and what changes in Windows.</summary>
    internal string DescribePageReset(IReadOnlyList<SettingRowViewModel> changed)
    {
        var text = new StringBuilder("These settings go back to their defaults:");
        text.Append(Environment.NewLine);
        foreach (SettingRowViewModel row in changed)
        {
            Func<FolioSettings, string> format = row.Info.Format!;
            text.Append(Environment.NewLine).Append("- ").Append(row.Label).Append(": ")
                .Append(format(_shown)).Append(" to ").Append(format(FolioSettings.Defaults));
        }

        string[] notes = [.. changed.Where(r => _services.WindowsIntegrationApplies && r.Info.ResetNote is not null).Select(r => r.Info.ResetNote!)];
        if (notes.Length > 0)
        {
            text.Append(Environment.NewLine).Append(Environment.NewLine).Append(string.Join(' ', notes));
        }

        text.Append(Environment.NewLine).Append(Environment.NewLine).Append("You can change them back here at any time.");
        return text.ToString();
    }

    private void ResetKeys(string[] keys)
    {
        if (Shortcuts is { } shortcuts && keys.Contains(ShortcutsKey))
        {
            // Entries of commands this Folio does not know are not ours to remove (ADR 0866).
            keys = [.. keys.Where(k => k != ShortcutsKey)];
            if (!CommitShortcuts(shortcuts.WithoutKnown) || keys.Length == 0)
            {
                return;
            }
        }

        SettingsUpdateResult result = _store.ResetToDefault(keys);
        SaveError = result.Success ? null : result.Error;
        Reload();
    }

    private async Task OpenStylesheetAsync()
    {
        if (_services.StylesheetPath is not { } path || _openFile is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // CreateNew: an existing stylesheet is never replaced.
            using var created = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            await created.WriteAsync(Encoding.UTF8.GetBytes(StylesheetTemplate)).ConfigureAwait(true);
        }
        catch (IOException) when (File.Exists(path))
        {
            // It exists: open it as it is.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync("Could not open preview.css", ex.Message).ConfigureAwait(true);
            return;
        }

        await _openFile(path).ConfigureAwait(true);
    }

    private Task OpenSettingsFolderAsync() =>
        _services.RevealInExplorer is { } reveal
            ? reveal(File.Exists(_store.FilePath) ? _store.FilePath : Path.GetDirectoryName(_store.FilePath)!)
            : Task.CompletedTask;
}
