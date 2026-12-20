using CommunityToolkit.Mvvm.Input;
using Folio.Core.Changes;
using Folio.Core.Documents;

namespace Folio.ViewModels;

/// <summary>
/// The tab's watch mode (ADR 0838): <see cref="WatchMode.Live"/>, <see cref="WatchMode.Monitored"/> or <see cref="WatchMode.Static"/>.
/// The tab owns it; its <see cref="ExternalChanges.ExternalChangeViewModel"/> follows it (state machine, file watch). A new tab
/// starts with the <c>watchMode.default</c> setting when the change service first tracks it; session restore sets the saved mode
/// before that (owner decision q50).
/// </summary>
public sealed partial class DocumentTabViewModel
{
    private WatchMode _watchMode = WatchMode.Live;
    private bool _watchModeSet;
    private RelayCommand<WatchMode>? _setWatchModeCommand;

    /// <summary>
    /// How this tab follows its file on disk. Setting it takes effect at once (ADR 0838): Static stops the watch, leaving Static
    /// watches again and re-checks the file, Live to Monitored stops pending automatic reloads.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a defined <see cref="Core.Changes.WatchMode"/>.</exception>
    public WatchMode WatchMode
    {
        get => _watchMode;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown watch mode.");
            }

            _watchModeSet = true;
            if (SetProperty(ref _watchMode, value))
            {
                OnPropertyChanged(nameof(WatchModeDescription));
                OnPropertyChanged(nameof(WatchModeLabel));
                OnPropertyChanged(nameof(TabAccessibleDescription));
                OnPropertyChanged(nameof(WatchModeAccessibleName));
            }
        }
    }

    /// <summary>
    /// The mode in words for the tab's accessible description and tooltip ("Static: not watching for changes", ADR 0838
    /// accessibility).
    /// </summary>
    public string WatchModeDescription => DescribeWatchMode(_watchMode);

    /// <summary>
    /// The tab's accessible description (UI Automation HelpText): the full path or "Unsaved document", then the watch mode in words
    /// ("C:\\notes.md. Static: not watching for changes", ADR 0838 accessibility).
    /// </summary>
    public string TabAccessibleDescription => $"{TabToolTip}. {WatchModeDescription}";

    /// <summary>The mode's name alone ("Live", "Monitored", "Static"): the status bar item's text.</summary>
    public string WatchModeLabel => LabelFor(_watchMode);

    /// <summary>"Watch mode: Live": the status bar item's accessible name (the value is part of the name, ADR 0838 accessibility).</summary>
    public string WatchModeAccessibleName => $"Watch mode: {LabelFor(_watchMode)}";

    /// <summary>Sets <see cref="WatchMode"/> to the command parameter (tab menu, status bar, Changes menu, palette).</summary>
    public IRelayCommand<WatchMode> SetWatchModeCommand => _setWatchModeCommand ??= new RelayCommand<WatchMode>(mode => WatchMode = mode);

    /// <summary>True once the mode was set (restored from the session, chosen by the user, or the default applied on first tracking).</summary>
    internal bool IsWatchModeSet => _watchModeSet;

    /// <summary>
    /// Test seam: replaces the read of the file's hash for the Static save check (default:
    /// <see cref="DocumentFile.ComputeDiskHashAsync"/>). Production code never sets it.
    /// </summary>
    internal Func<string, CancellationToken, Task<string>>? DiskHashReader { get; set; }

    /// <summary>The mode's name: "Live", "Monitored" or "Static".</summary>
    public static string LabelFor(WatchMode mode) => mode switch
    {
        WatchMode.Monitored => "Monitored",
        WatchMode.Static => "Static",
        _ => "Live",
    };

    /// <summary>"Live: …", "Monitored: …", "Static: …": the words for a mode.</summary>
    public static string DescribeWatchMode(WatchMode mode) => mode switch
    {
        WatchMode.Monitored => "Monitored: shows when a newer version is on disk",
        WatchMode.Static => "Static: not watching for changes",
        _ => "Live: changes on disk show automatically",
    };

    /// <summary>A new tab starts with <paramref name="defaultMode"/> (the setting) unless its mode was already set.</summary>
    internal void ApplyDefaultWatchMode(WatchMode defaultMode)
    {
        if (!_watchModeSet)
        {
            WatchMode = defaultMode;
        }
    }

    /// <summary>
    /// The Static save check (ADR 0838): nothing watched the file, so before writing compare the file on disk with the version the
    /// buffer was read from or last written as (<see cref="TextDocument.Disk"/>). True when they are the same bytes. A file that is
    /// gone or cannot be read counts as different: Folio cannot show it is safe to overwrite, so it asks.
    /// </summary>
    private async Task<bool> StaticDiskUnchangedAsync(string path, CancellationToken cancellationToken)
    {
        if (_document.Disk?.Sha256 is not { } known)
        {
            return false;
        }

        try
        {
            string onDisk = DiskHashReader is { } reader
                ? await reader(path, cancellationToken).ConfigureAwait(true)
                : await DocumentFile.ComputeDiskHashAsync(path, cancellationToken).ConfigureAwait(true);
            return string.Equals(onDisk, known, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false; // includes FileNotFoundException and DirectoryNotFoundException
        }
    }
}
