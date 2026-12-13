using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.TabColors;

namespace Folio.ViewModels.TabColors;

/// <summary>
/// One level of the file's path in the Tab Color dialog (ADR 0823): the drive or share root, a folder, or the file itself (last).
/// </summary>
public sealed partial class TabColorSegmentViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isHidden;
    private TabColor? _ruleColor;
    private TabColor? _automaticColor;
    private TabColor? _previewColor;

    internal TabColorSegmentViewModel(string path, string label, int level, int levelCount, bool isFile, bool isRepositoryRoot)
    {
        Path = path;
        Label = label;
        Level = level;
        LevelCount = levelCount;
        IsFile = isFile;
        IsRepositoryRoot = isRepositoryRoot;
    }

    /// <summary>The normalized path of this level.</summary>
    public string Path { get; }

    /// <summary>What the breadcrumb shows: the folder or file name, or the root as written (<c>C:\</c>).</summary>
    public string Label { get; }

    /// <summary>1 for the root, <see cref="LevelCount"/> for the file.</summary>
    public int Level { get; }

    /// <summary>How many levels the path has.</summary>
    public int LevelCount { get; }

    /// <summary>True for the last segment, the file itself (a rule on it colors that file only).</summary>
    public bool IsFile { get; }

    /// <summary>True for the root of the git working tree that holds the file.</summary>
    public bool IsRepositoryRoot { get; }

    /// <summary>The color of the rule already set on exactly this path, or null.</summary>
    public TabColor? RuleColor
    {
        get => _ruleColor;
        internal set
        {
            if (SetProperty(ref _ruleColor, value))
            {
                OnPropertyChanged(nameof(DisplayColor));
                OnPropertyChanged(nameof(IsAutomatic));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>
    /// The automatic color this run gave the repository (repository root segment only, setting on), or null. Not a rule: Apply at
    /// this segment turns it into one.
    /// </summary>
    public TabColor? AutomaticColor
    {
        get => _automaticColor;
        internal set
        {
            if (SetProperty(ref _automaticColor, value))
            {
                OnPropertyChanged(nameof(DisplayColor));
                OnPropertyChanged(nameof(IsAutomatic));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>True when the segment shows an automatic color (no rule here): the breadcrumb says "automatic" beside it.</summary>
    public bool IsAutomatic => _ruleColor is null && _automaticColor is not null;

    /// <summary>The selected segment: the place Apply sets the rule.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(DisplayColor));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>The color the user picked, shown on the selected segment before Apply (null for None or when not selected).</summary>
    public TabColor? PreviewColor
    {
        get => _previewColor;
        internal set
        {
            if (SetProperty(ref _previewColor, value))
            {
                OnPropertyChanged(nameof(DisplayColor));
                OnPropertyChanged(nameof(AccessibleName));
            }
        }
    }

    /// <summary>
    /// The color the breadcrumb paints this segment: the pick on the selected segment, else the rule already set here, else the
    /// automatic repository color.
    /// </summary>
    public TabColor? DisplayColor => IsSelected ? PreviewColor : RuleColor ?? AutomaticColor;

    /// <summary>True while the segment is above the repository root (or the file's folder) and the "…" expander is closed.</summary>
    public bool IsHidden
    {
        get => _isHidden;
        internal set => SetProperty(ref _isHidden, value);
    }

    /// <summary>
    /// The UI Automation name: the kind and name of the level, its place, and its color, e.g. "Folder Folio, level 4 of 6, repository
    /// root, color Blue, selected".
    /// </summary>
    public string AccessibleName
    {
        get
        {
            string kind = IsFile ? "File" : Level == 1 ? "Drive" : "Folder";
            var parts = new List<string> { $"{kind} {Label}", $"level {Level} of {LevelCount}" };
            if (IsRepositoryRoot)
            {
                parts.Add("repository root");
            }

            parts.Add(RuleColor is { } rule
                ? $"color {TabColorPalette.Get(rule).Name}"
                : AutomaticColor is { } auto ? $"color {TabColorPalette.Get(auto).Name} (automatic, not saved)" : "no color set here");
            if (IsSelected)
            {
                parts.Add(PreviewColor is { } pick ? $"selected, will be {TabColorPalette.Get(pick).Name}" : "selected, will have no color");
            }

            return string.Join(", ", parts);
        }
    }
}

/// <summary>One swatch of the Tab Color dialog: a palette color, or None (<see cref="Color"/> null).</summary>
public sealed partial class TabColorSwatchViewModel : ObservableObject
{
    private bool _isSelected;

    internal TabColorSwatchViewModel(TabColor? color)
    {
        Color = color;
        Name = color is { } c ? TabColorPalette.Get(c).Name : "None";
        Set = color is { } s ? TabColorPalette.Get(s).Set : 0;
        AutomationId = "TabColorSwatch_" + Name;
        AccessibleName = Set == 0 ? "No color" : $"{Name}, color set {Set}";
    }

    /// <summary>The color, or null for None.</summary>
    public TabColor? Color { get; }

    /// <summary>The color's name ("Blue", "None"): the tooltip; the swatch is never the only cue.</summary>
    public string Name { get; }

    /// <summary>The swatch set (1 or 2) that shows it; 0 for None, which both sets show.</summary>
    public int Set { get; }

    /// <summary>The UI Automation name, with the set: "Blue, color set 1", "No color".</summary>
    public string AccessibleName { get; }

    /// <summary>"TabColorSwatch_Blue".</summary>
    public string AutomationId { get; }

    /// <summary>True for the picked swatch.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        internal set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// The Tab Color dialog (folio-7s4, ADR 0823): a row of swatches (None and the palette) and, for a file tab, a breadcrumb of the
/// file's path. The selected segment starts on the root of the git repository that holds the file, or on the file's folder when
/// there is none; levels above it are collapsed behind "…" until <see cref="Expand"/>. Apply sets (or, with None, removes) the rule on
/// the selected segment only; rules on other levels stay. An untitled tab has no path: the dialog only picks its own color.
/// </summary>
public sealed partial class TabColorDialogViewModel : ObservableObject
{
    private readonly DocumentTabViewModel _tab;
    private readonly TabColorService? _service;
    private TabColorSegmentViewModel? _selectedSegment;
    private TabColorSwatchViewModel _selectedSwatch;
    private bool _isExpanded;
    private int _activeSet = 1;
    private int _setBeforePeek;

    internal TabColorDialogViewModel(DocumentTabViewModel tab, TabColorService? service)
    {
        _tab = tab ?? throw new ArgumentNullException(nameof(tab));
        _service = service;
        AllSwatches = [new TabColorSwatchViewModel(null), .. TabColorPalette.All.Select(i => new TabColorSwatchViewModel(i.Color))];

        string? file = tab.FilePath is { } path ? TabColorRules.NormalizePath(path) : null;
        if (file is not null && service is not null)
        {
            RepositoryRoot = service.FindRepositoryRoot(file);
            IReadOnlyList<string> levels = TabColorRules.Levels(file);
            for (int i = 0; i < levels.Count; i++)
            {
                string level = levels[i];
                bool isFile = i == levels.Count - 1;
                string label = i == 0 ? level : System.IO.Path.GetFileName(level);
                bool isRepo = RepositoryRoot is not null && string.Equals(level, RepositoryRoot, StringComparison.OrdinalIgnoreCase);
                Segments.Add(new TabColorSegmentViewModel(level, label, i + 1, levels.Count, isFile, isRepo));
            }

            // Start on the repository root, else the file's folder. Levels above it are tucked behind the expander, unless one of them
            // holds a rule (then the user sees at once where the color comes from).
            int anchor = Segments.ToList().FindIndex(s => s.IsRepositoryRoot);
            if (anchor < 0)
            {
                anchor = Math.Max(0, Segments.Count - 2);
            }

            AnchorIndex = anchor;
            RefreshRuleColors();
            _isExpanded = Segments.Take(anchor).Any(s => s.RuleColor is not null);
            ApplyHidden();
            _selectedSwatch = AllSwatches[0];
            SelectSegment(Segments[anchor]);
        }
        else
        {
            _selectedSwatch = AllSwatches.First(s => s.Color == tab.OwnColor);
            _selectedSwatch.IsSelected = true;
        }

        // Open on the set that holds the color the tab shows now.
        _activeSet = tab.EffectiveColor is { } shown ? TabColorPalette.Get(shown).Set : 1;
    }

    /// <summary>The tab being colored.</summary>
    public DocumentTabViewModel Tab => _tab;

    /// <summary>The dialog's title line: "Tab Color: readme.md".</summary>
    public string Title => $"Tab Color: {_tab.Title}";

    /// <summary>None, then every color of both sets.</summary>
    public IReadOnlyList<TabColorSwatchViewModel> AllSwatches { get; }

    /// <summary>The swatches on show: None, then the eight colors of <see cref="ActiveSet"/>.</summary>
    public IReadOnlyList<TabColorSwatchViewModel> Swatches => [.. AllSwatches.Where(s => s.Set == 0 || s.Set == _activeSet)];

    /// <summary>The swatch set on show (1 or 2). The dialog opens on the set of the color the tab shows.</summary>
    public int ActiveSet
    {
        get => _activeSet;
        set
        {
            if (value is < 1 or > TabColorPalette.SetCount)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "There are two swatch sets.");
            }

            if (SetProperty(ref _activeSet, value))
            {
                OnPropertyChanged(nameof(Swatches));
                OnPropertyChanged(nameof(ToggleSetName));
            }
        }
    }

    /// <summary>The set toggle's UI Automation name: "Show color set 2".</summary>
    public string ToggleSetName => $"Show color set {(_activeSet == 1 ? 2 : 1)}";

    /// <summary>Switches between the two swatch sets (the toggle next to the swatches).</summary>
    public void ToggleSet() => ActiveSet = _activeSet == 1 ? 2 : 1;

    /// <summary>Alt went down: show set 2 while it is held (<see cref="EndPeek"/> puts back the set that was on show).</summary>
    public void BeginPeek()
    {
        if (_setBeforePeek == 0)
        {
            _setBeforePeek = _activeSet;
            ActiveSet = 2;
        }
    }

    /// <summary>Alt came up: back to the set on show before <see cref="BeginPeek"/>.</summary>
    public void EndPeek()
    {
        if (_setBeforePeek != 0)
        {
            int back = _setBeforePeek;
            _setBeforePeek = 0;
            ActiveSet = back;
        }
    }

    /// <summary>The file's path from the root to the file; empty for an untitled tab.</summary>
    public ObservableCollection<TabColorSegmentViewModel> Segments { get; } = [];

    /// <summary>True when the tab has a path to put a rule on (a file tab); false for an untitled tab.</summary>
    public bool HasPath => Segments.Count > 0;

    /// <summary>The root of the git working tree that holds the file, or null (none, or the search was too slow).</summary>
    public string? RepositoryRoot { get; }

    /// <summary>The index of the segment the dialog starts on (the repository root, else the file's folder).</summary>
    public int AnchorIndex { get; }

    /// <summary>How many levels are above the starting segment (behind the expander).</summary>
    public int HiddenLevelCount => HasPath ? AnchorIndex : 0;

    /// <summary>True once the levels above the starting segment are shown.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        private set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                ApplyHidden();
                OnPropertyChanged(nameof(CanExpand));
            }
        }
    }

    /// <summary>True while there are levels behind the "…" expander.</summary>
    public bool CanExpand => !_isExpanded && HiddenLevelCount > 0;

    /// <summary>The expander's UI Automation name: "Show 3 higher folders".</summary>
    public string ExpandName => HiddenLevelCount == 1 ? "Show 1 higher folder" : $"Show {HiddenLevelCount} higher folders";

    /// <summary>The level Apply sets the rule on; null for an untitled tab.</summary>
    public TabColorSegmentViewModel? SelectedSegment => _selectedSegment;

    /// <summary>The picked swatch.</summary>
    public TabColorSwatchViewModel SelectedSwatch => _selectedSwatch;

    /// <summary>What Apply will do, in words (the dialog's live status line).</summary>
    public string Summary
    {
        get
        {
            string colorName = _selectedSwatch.Name;
            if (_selectedSegment is not { } segment)
            {
                return _selectedSwatch.Color is null ? "This tab will have no color." : $"This tab will be {colorName}.";
            }

            // Names, not full paths: the breadcrumb shows where each one is, and its tooltips give the full paths.
            string place = segment.IsFile ? "this file" : segment.Label;
            string action = _selectedSwatch.Color is null
                ? segment.RuleColor is null ? $"No color is set on {place}." : $"Removes the color set on {place}."
                : segment.IsFile ? $"{colorName} for this file only." : $"{colorName} for every file in {place}.";
            TabColorResolution after = ResolveAfterApply();
            string result = after.Color is not { } c
                ? " This tab will have no color."
                : after.Source == TabColorSource.Automatic
                    ? $" This tab will be {TabColorPalette.Get(c).Name} (automatic, not saved)."
                    : after.RulePath is { } p && !string.Equals(p, segment.Path, StringComparison.OrdinalIgnoreCase)
                        ? $" This tab will be {TabColorPalette.Get(c).Name}, from {LabelOf(p)}{(IsDeeper(p, segment.Path) ? ", which is closer to the file" : string.Empty)}."
                        : $" This tab will be {TabColorPalette.Get(c).Name}.";
            return action + result;
        }
    }

    /// <summary>Shows the levels above the starting segment.</summary>
    public void Expand() => IsExpanded = true;

    /// <summary>Selects <paramref name="segment"/> (shows it if hidden) and picks the swatch of the rule already there, or None.</summary>
    public void SelectSegment(TabColorSegmentViewModel segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (!Segments.Contains(segment))
        {
            throw new ArgumentException("The segment is not part of this dialog.", nameof(segment));
        }

        if (segment.IsHidden)
        {
            IsExpanded = true;
        }

        if (_selectedSegment is { } previous)
        {
            previous.IsSelected = false;
            previous.PreviewColor = null;
        }

        _selectedSegment = segment;
        segment.IsSelected = true;
        OnPropertyChanged(nameof(SelectedSegment));
        SelectSwatchCore(AllSwatches.First(s => s.Color == (segment.RuleColor ?? segment.AutomaticColor)));
    }

    /// <summary>Picks <paramref name="swatch"/>; the selected segment previews it.</summary>
    public void SelectSwatch(TabColorSwatchViewModel swatch)
    {
        ArgumentNullException.ThrowIfNull(swatch);
        if (!AllSwatches.Contains(swatch))
        {
            throw new ArgumentException("The swatch is not part of this dialog.", nameof(swatch));
        }

        SelectSwatchCore(swatch);
    }

    /// <summary>Moves the selected segment by <paramref name="delta"/> among the visible ones (arrow keys), clamped at the ends.</summary>
    public void MoveSegment(int delta)
    {
        TabColorSegmentViewModel[] visible = [.. Segments.Where(s => !s.IsHidden)];
        if (visible.Length == 0 || _selectedSegment is null)
        {
            return;
        }

        int index = Array.IndexOf(visible, _selectedSegment);
        int next = Math.Clamp(index + delta, 0, visible.Length - 1);
        if (next == index && delta < 0 && CanExpand)
        {
            // Left from the first visible level opens the "…" and steps onto the level above.
            Expand();
            MoveSegment(delta);
            return;
        }

        if (next != index)
        {
            SelectSegment(visible[next]);
        }
    }

    /// <summary>
    /// Moves the picked swatch by <paramref name="delta"/> among the swatches on show (arrow keys), clamped at the ends. When the
    /// pick is in the other set, it starts from None.
    /// </summary>
    public void MoveSwatch(int delta)
    {
        IReadOnlyList<TabColorSwatchViewModel> shown = Swatches;
        int index = Math.Max(0, shown.ToList().IndexOf(_selectedSwatch));
        SelectSwatchCore(shown[Math.Clamp(index + delta, 0, shown.Count - 1)]);
    }

    /// <summary>
    /// Applies the pick: for a file tab, sets the rule on the selected segment (replacing one there) or, with None, removes that
    /// segment's rule; rules on other levels are untouched. For an untitled tab, sets its own color.
    /// </summary>
    public void Apply()
    {
        TabColor? color = _selectedSwatch.Color;
        if (_selectedSegment is not { } segment)
        {
            _tab.OwnColor = color;
            return;
        }

        if (_service is null)
        {
            return;
        }

        if (color is { } c)
        {
            _service.Store.SetRule(segment.Path, c);
        }
        else
        {
            _service.Store.RemoveRule(segment.Path);
        }

        RefreshRuleColors();
        OnPropertyChanged(nameof(Summary));
    }

    private void SelectSwatchCore(TabColorSwatchViewModel swatch)
    {
        _selectedSwatch.IsSelected = false;
        _selectedSwatch = swatch;
        swatch.IsSelected = true;
        if (_selectedSegment is { } segment)
        {
            segment.PreviewColor = swatch.Color;
        }

        OnPropertyChanged(nameof(SelectedSwatch));
        OnPropertyChanged(nameof(Summary));
    }

    private void RefreshRuleColors()
    {
        foreach (TabColorSegmentViewModel segment in Segments)
        {
            segment.RuleColor = _service?.Store.RuleAt(segment.Path)?.Color;
            segment.AutomaticColor = segment.IsRepositoryRoot ? _service?.AutomaticColorOf(segment.Path) : null;
        }
    }

    private void ApplyHidden()
    {
        for (int i = 0; i < Segments.Count; i++)
        {
            Segments[i].IsHidden = !_isExpanded && i < AnchorIndex;
        }
    }

    private string LabelOf(string path) =>
        Segments.FirstOrDefault(s => string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase)) is { } segment
            ? segment.IsFile ? "this file's own color" : segment.Label
            : path;

    private static bool IsDeeper(string rulePath, string segmentPath) => TabColorRules.Contains(segmentPath, rulePath);

    private TabColorResolution ResolveAfterApply()
    {
        if (_service is null || _selectedSegment is not { } segment || _tab.FilePath is not { } file)
        {
            return TabColorResolution.None;
        }

        List<TabColorRule> rules = [.. _service.Store.Rules.Where(r => !string.Equals(r.Path, segment.Path, StringComparison.OrdinalIgnoreCase))];
        if (_selectedSwatch.Color is { } c)
        {
            rules.Add(new TabColorRule(segment.Path, c));
        }

        TabColorResolution after = TabColorRules.Resolve(null, file, rules);
        return after.Color is null && RepositoryRoot is { } repo && _service.AutomaticColorOf(repo) is { } automatic
            ? new TabColorResolution(automatic, TabColorSource.Automatic, repo)
            : after;
    }
}
