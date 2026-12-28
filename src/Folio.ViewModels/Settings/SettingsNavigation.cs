using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Folio.ViewModels.Settings;

/// <summary>
/// One row of the settings window (ADR 0808): its words (from <see cref="SettingsCatalog"/>), whether it differs from the default,
/// whether it is shown under the current search or filter, and its reset button.
/// </summary>
public sealed class SettingRowViewModel : ObservableObject
{
    private bool _isChanged;
    private bool _isVisible = true;
    private bool _isPresent = true;
    private bool _isAvailable = true;
    private string _defaultText = string.Empty;

    internal SettingRowViewModel(SettingInfo info, SettingsContents contents, Func<SettingRowViewModel, Task> reset)
    {
        Info = info;
        SettingsPageInfo page = contents.Pages.First(p => p.Id == info.PageId);
        SettingsGroupInfo group = contents.Groups.First(g => g.Id == info.GroupId);
        Breadcrumb = page.Title + " > " + group.Heading;
        SearchText = string.Join(' ', info.Label, info.Description, group.Heading, page.Title, info.Key ?? string.Empty, info.Keywords, TagLabel(info.Tag)).ToLowerInvariant();
        ResetCommand = new AsyncRelayCommand(() => reset(this), () => _isChanged);
    }

    /// <summary>The catalogue entry.</summary>
    public SettingInfo Info { get; }

    /// <summary>The settings key, or the action row's <c>#name</c>.</summary>
    public string Id => Info.Id;

    /// <summary>The label (also the control's accessible name).</summary>
    public string Label => Info.Label;

    /// <summary>The one-line description (also the control's help text).</summary>
    public string Description => Info.Description;

    /// <summary>"Page > Group", shown above the label in search results.</summary>
    public string Breadcrumb { get; }

    /// <summary>The row's icon (Segoe Fluent Icons), empty for none.</summary>
    public string Glyph => Info.Glyph;

    /// <summary>Indented under the row before it.</summary>
    public bool IsChild => Info.Child;

    /// <summary>
    /// The tag after the label: "Changes Windows" or "Uses the internet"; "Installed Folio only" instead of "Changes Windows"
    /// where this copy of Folio does not write to Windows. Null for none.
    /// </summary>
    public string? TagText => !_isAvailable ? "Installed Folio only" : Info.Tag == SettingTag.None ? null : TagLabel(Info.Tag);

    /// <summary>True when <see cref="TagText"/> is set.</summary>
    public bool HasTag => TagText is not null;

    /// <summary>The Segoe Fluent Icons glyph shown before <see cref="TagText"/> (a screen, a globe, or an info mark); null with no tag.</summary>
    public string? TagGlyph => !_isAvailable ? "\uE946" : Info.Tag switch
    {
        SettingTag.ChangesWindows => "\uE7F4",
        SettingTag.UsesInternet => "\uE774",
        _ => null,
    };

    /// <summary>False for an installed-only setting in a copy that does not write to Windows (a development or test build): shown, disabled, with the reason.</summary>
    public bool IsAvailable
    {
        get => _isAvailable;
        internal set
        {
            if (SetProperty(ref _isAvailable, value))
            {
                OnPropertyChanged(nameof(TagText));
                OnPropertyChanged(nameof(HasTag));
                OnPropertyChanged(nameof(TagGlyph));
                OnPropertyChanged(nameof(UnavailableReason));
                OnPropertyChanged(nameof(HelpText));
            }
        }
    }

    /// <summary>Why the control is disabled, or null.</summary>
    public string? UnavailableReason => _isAvailable ? null : "This copy of Folio is not installed, so this does nothing here.";

    /// <summary>The control's help text: the description, the tag and, when disabled, why.</summary>
    public string HelpText => string.Join(' ', new[] { Description, TagText is { } tag ? tag + "." : null, UnavailableReason }.OfType<string>());

    /// <summary>True when the setting's value differs from its default (the changed marker and the reset button show).</summary>
    public bool IsChanged
    {
        get => _isChanged;
        internal set
        {
            if (SetProperty(ref _isChanged, value))
            {
                OnPropertyChanged(nameof(ItemStatus));
                ResetCommand.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>"Changed from default" while changed (UI Automation ItemStatus), otherwise empty.</summary>
    public string ItemStatus => _isChanged ? "Changed from default" : string.Empty;

    /// <summary>The reset button's tooltip, for example "Reset to default: Off".</summary>
    public string ResetToolTip => "Reset to default: " + _defaultText;

    /// <summary>The reset button's accessible name, for example "Reset Word wrap to default (Off)".</summary>
    public string ResetName => $"Reset {Label} to default ({_defaultText})";

    /// <summary>Removes the key from settings.json so the default applies (only while <see cref="IsChanged"/>).</summary>
    public IAsyncRelayCommand ResetCommand { get; }

    /// <summary>Shown under the current search and filter (always, when there is none).</summary>
    public bool IsVisible
    {
        get => _isVisible;
        internal set => SetProperty(ref _isVisible, value);
    }

    /// <summary>False when the row has nothing to show in this copy (the default-app status without the default-app service).</summary>
    internal bool IsPresent
    {
        get => _isPresent;
        set => _isPresent = value;
    }

    internal string SearchText { get; }

    internal string DefaultText
    {
        set
        {
            _defaultText = value;
            OnPropertyChanged(nameof(ResetToolTip));
            OnPropertyChanged(nameof(ResetName));
        }
    }

    internal bool Matches(IReadOnlyList<string> terms) => terms.All(t => SearchText.Contains(t, StringComparison.Ordinal));

    internal static string TagLabel(SettingTag tag) => tag switch
    {
        SettingTag.ChangesWindows => "Changes Windows",
        SettingTag.UsesInternet => "Uses the internet",
        _ => string.Empty,
    };
}

/// <summary>A group heading on a page; hidden while none of its rows is shown.</summary>
public sealed class SettingsGroupViewModel : ObservableObject
{
    private bool _isVisible = true;

    internal SettingsGroupViewModel(SettingsGroupInfo info, SettingsContents contents)
    {
        Info = info;
        string pageId = info.Id[..info.Id.IndexOf('.', StringComparison.Ordinal)];
        ShowHeading = !string.Equals(contents.Pages.First(p => p.Id == pageId).Title, info.Heading, StringComparison.Ordinal);
    }

    /// <summary>The catalogue entry.</summary>
    public SettingsGroupInfo Info { get; }

    /// <summary>The heading.</summary>
    public string Heading => Info.Heading;

    /// <summary>False when the heading would only repeat the page title (Editor).</summary>
    public bool ShowHeading { get; }

    /// <summary>True while at least one of its rows is shown.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        internal set => SetProperty(ref _isVisible, value);
    }
}

/// <summary>One entry of the page list (ADR 0808).</summary>
public sealed class SettingsPageViewModel : ObservableObject
{
    private bool _isShown;
    private int _matchCount;
    private bool _isFiltering;
    private bool _isAdvancedExpanded;
    private int _changedCount;

    internal SettingsPageViewModel(SettingsPageInfo info)
    {
        Info = info;
    }

    /// <summary>The catalogue entry.</summary>
    public SettingsPageInfo Info { get; }

    /// <summary>The page id.</summary>
    public string Id => Info.Id;

    /// <summary>The page name.</summary>
    public string Title => Info.Title;

    /// <summary>The icon (Segoe Fluent Icons).</summary>
    public string Glyph => Info.Glyph;

    /// <summary>Drawn after a separator (Updates and about).</summary>
    public bool IsSeparated => Info.Separated;

    /// <summary>AutomationId of the list entry.</summary>
    public string AutomationId => "SettingsPage_" + Info.Id;

    /// <summary>True when the page's rows are on screen: it is the current page, or a search or filter has matches on it.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => SetProperty(ref _isShown, value);
    }

    /// <summary>How many rows match the current search or filter.</summary>
    public int MatchCount
    {
        get => _matchCount;
        internal set
        {
            if (SetProperty(ref _matchCount, value))
            {
                OnPropertyChanged(nameof(MatchCountText));
                OnPropertyChanged(nameof(IsDimmed));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>The count beside the name while searching, empty otherwise.</summary>
    public string MatchCountText => _isFiltering && _matchCount > 0 ? _matchCount.ToString(System.Globalization.CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>True while searching and nothing on the page matches.</summary>
    public bool IsDimmed => _isFiltering && _matchCount == 0;

    /// <summary>The list entry's accessible name: the title, plus the match count while searching.</summary>
    public string AccessibleName => !_isFiltering ? Title : _matchCount == 1 ? Title + ", 1 match" : $"{Title}, {_matchCount} matches";

    /// <summary>The page's "Advanced" part is open (a search opens it when it matches there).</summary>
    public bool IsAdvancedExpanded
    {
        get => _isAdvancedExpanded;
        set => SetProperty(ref _isAdvancedExpanded, value);
    }

    /// <summary>How many settings on the page differ from their defaults.</summary>
    public int ChangedCount
    {
        get => _changedCount;
        internal set => SetProperty(ref _changedCount, value);
    }

    internal bool IsFiltering
    {
        set
        {
            if (_isFiltering != value)
            {
                _isFiltering = value;
                OnPropertyChanged(nameof(MatchCountText));
                OnPropertyChanged(nameof(IsDimmed));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>The title (lists and the narrow layout's picker show it).</summary>
    public override string ToString() => Title;
}

/// <summary>Looks rows up by id from XAML: <c>{Binding Rows[editor.wordWrap].Label}</c>.</summary>
public sealed class SettingRowLookup
{
    private readonly Dictionary<string, SettingRowViewModel> _rows;

    internal SettingRowLookup(IEnumerable<SettingRowViewModel> rows) => _rows = rows.ToDictionary(r => r.Id, StringComparer.Ordinal);

    /// <summary>The row with <paramref name="id"/>.</summary>
    public SettingRowViewModel this[string id] => _rows.TryGetValue(id, out SettingRowViewModel? row)
        ? row
        : throw new KeyNotFoundException($"No settings row '{id}'.");
}

/// <summary>Looks groups up by id from XAML: <c>{Binding Groups[files.saving].IsVisible}</c>.</summary>
public sealed class SettingsGroupLookup
{
    private readonly Dictionary<string, SettingsGroupViewModel> _groups;

    internal SettingsGroupLookup(IEnumerable<SettingsGroupViewModel> groups) => _groups = groups.ToDictionary(g => g.Info.Id, StringComparer.Ordinal);

    /// <summary>The group with <paramref name="id"/>.</summary>
    public SettingsGroupViewModel this[string id] => _groups.TryGetValue(id, out SettingsGroupViewModel? group)
        ? group
        : throw new KeyNotFoundException($"No settings group '{id}'.");
}

/// <summary>
/// What the settings window can do beyond editing settings.json (ADR 0808). Everything is optional: a missing service hides or
/// disables its button, so tests and Folio.Snap construct the window without the shell.
/// </summary>
public sealed record SettingsWindowServices
{
    /// <summary>Which system's settings and words the window has (ADR 0891).</summary>
    public Commands.ShortcutPlatform Platform { get; init; }

    /// <summary>True when this copy writes the Windows integration settings to Windows (installed, not a test run; ADR 0724).</summary>
    public bool WindowsIntegrationApplies { get; init; }

    /// <summary>The running version, for example "0.8.0".</summary>
    public string? Version { get; init; }

    /// <summary>Path of the user's preview stylesheet (<c>styles\preview.css</c>); null hides "Open stylesheet".</summary>
    public string? StylesheetPath { get; init; }

    /// <summary>Shows a file or folder in File Explorer; null hides "Open folder".</summary>
    public Func<string, Task>? RevealInExplorer { get; init; }

    /// <summary>Runs Check for Updates (the Help menu command); null disables "Check for updates now".</summary>
    public Func<Task>? CheckForUpdates { get; init; }

    /// <summary>Whether Check for Updates can run now; null means always when <see cref="CheckForUpdates"/> is set.</summary>
    public Func<bool>? CanCheckForUpdates { get; init; }

    /// <summary>Opens the release notes of the running version in a tab ("What's new in this version", ADR 0822); null hides the button.</summary>
    public Func<Task>? ShowWhatsNew { get; init; }

    /// <summary>Whether this build has release notes to show; null means always when <see cref="ShowWhatsNew"/> is set.</summary>
    public Func<bool>? CanShowWhatsNew { get; init; }

    /// <summary>Opens the Command Palette, which lists every command and its shortcut; null disables "Show keyboard shortcuts".</summary>
    public Func<Task>? ShowCommandPalette { get; init; }

    /// <summary>The app's commands, for the Keyboard page (ADR 0866); null shows the page without a list.</summary>
    public Commands.ICommandRegistry? Commands { get; init; }

    /// <summary>Whether this shell offers the command with an id; the Keyboard page lists only those. Null lists every command.</summary>
    public Func<string, bool>? OffersCommand { get; init; }

    /// <summary>The character a gesture with Ctrl+Alt types on the current keyboard layout, or null for none; null when the shell cannot tell.</summary>
    public Func<string, string?>? CharacterTypedBy { get; init; }

    /// <summary>The local history folder (ADR 0833), shown on the Files page; null hides the "Stored history" card.</summary>
    public string? HistoryFolder { get; init; }

    /// <summary>Measures the space local history uses; null shows no figure.</summary>
    public Func<Task<Folio.Core.History.HistorySpaceUsed>>? GetHistorySpaceUsed { get; init; }

    /// <summary>Removes all local history (asked first by the window); null disables "Clear history".</summary>
    public Func<Task<Folio.Core.History.HistoryMaintenanceResult>>? ClearHistory { get; init; }

    /// <summary>Deletes every review comment (asked first by the window, ADR 0869); null hides the card.</summary>
    public Func<Task<Folio.Core.Comments.CommentDeleteAllResult>>? DeleteAllComments { get; init; }

    /// <summary>The running app's connectors and their state (ADR 0844); null shows the switches without a session count.</summary>
    public Connections.ConnectionsViewModel? Connections { get; init; }

    /// <summary>The issue lists of an Eponine server (ADR 0882); null hides its cards.</summary>
    internal Issues.EponineIssues? EponineIssues { get; init; }

    /// <summary>Opens a page in the browser; null disables the buttons that do.</summary>
    public Shell.IExternalLauncher? Launcher { get; init; }

    /// <summary>The clock; null for the system's.</summary>
    internal TimeProvider? Time { get; init; }
}
