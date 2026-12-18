using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.History;
using Folio.ViewModels.History;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Settings;

/// <summary>The "Stored history" card of the Local history group (ADR 0833): where history lives, the space it uses, Clear history.</summary>
public sealed partial class SettingsViewModel
{
    private AsyncRelayCommand _clearHistoryCommand = null!;
    private AsyncRelayCommand _openHistoryFolderCommand = null!;
    private string _historySpaceText = string.Empty;
    private string _historyStatusText = string.Empty;
    private Task _historyIdle = Task.CompletedTask;

    /// <summary>
    /// The built-in names local history never records (ADR 0833 secret files addendum), one line per group, for the read-only
    /// "Files history never keeps" card: "Environment: .env, .env.*, *.env".
    /// </summary>
    public string HistoryExcludedPatternsText { get; } = FormatExclusions();

    /// <summary>The local history folder, or empty when the window has no history service.</summary>
    public string HistoryFolderText => _services.HistoryFolder ?? string.Empty;

    /// <summary>True when the window can show and clear local history (the running app; not tests or Snap without services).</summary>
    public bool HasHistoryService => _services.HistoryFolder is not null;

    /// <summary>"12.3 MB for 14 files", "Nothing stored yet", "Measuring...", or empty without a history service.</summary>
    public string HistorySpaceText
    {
        get => _historySpaceText;
        private set => SetProperty(ref _historySpaceText, value);
    }

    /// <summary>The outcome of the last "Clear history" (announced), or empty.</summary>
    public string HistoryStatusText
    {
        get => _historyStatusText;
        private set => SetProperty(ref _historyStatusText, value);
    }

    /// <summary>"Clear history...": asks, then removes every version of every file. Settings and the files themselves are not changed.</summary>
    public IAsyncRelayCommand ClearHistoryCommand => _clearHistoryCommand;

    /// <summary>Shows the history folder in File Explorer.</summary>
    public IAsyncRelayCommand OpenHistoryFolderCommand => _openHistoryFolderCommand;

    /// <summary>Completes when the last space measurement or clear has finished (tests).</summary>
    internal Task HistoryIdle => _historyIdle;

    /// <summary>Measures the space history uses again (the window shows; after Clear history).</summary>
    public Task RefreshHistorySpaceAsync()
    {
        Task task = MeasureHistoryAsync();
        _historyIdle = Task.WhenAll(_historyIdle, task);
        return task;
    }

    private void InitializeHistory()
    {
        _clearHistoryCommand = new AsyncRelayCommand(ClearHistoryAsync, () => !_disposed && _services.ClearHistory is not null);
        _openHistoryFolderCommand = new AsyncRelayCommand(
            () => _services.RevealInExplorer!(_services.HistoryFolder!),
            () => !_disposed && _services.RevealInExplorer is not null && _services.HistoryFolder is not null);
        if (_services.GetHistorySpaceUsed is not null)
        {
            _ = RefreshHistorySpaceAsync();
        }
    }

    private async Task MeasureHistoryAsync()
    {
        if (_services.GetHistorySpaceUsed is not { } measure)
        {
            return;
        }

        HistorySpaceText = "Measuring...";
        try
        {
            HistorySpaceUsed used = await measure().ConfigureAwait(true);
            HistorySpaceText = FormatSpace(used);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            HistorySpaceText = "The space used could not be measured.";
        }
    }

    internal static string FormatExclusions() =>
        string.Join(
            Environment.NewLine,
            HistoryExclusions.BuiltIn
                .GroupBy(p => p.Group)
                .Select(g => GroupLabel(g.Key) + ": " + string.Join(", ", g.Select(p => p.Pattern))));

    private static string GroupLabel(HistoryExclusionGroup group) => group switch
    {
        HistoryExclusionGroup.Environment => "Environment files",
        HistoryExclusionGroup.Keys => "Keys and certificates",
        HistoryExclusionGroup.Credentials => "Passwords and tokens",
        HistoryExclusionGroup.Infrastructure => "Infrastructure",
        _ => group.ToString(),
    };

    /// <summary>"12.3 MB for 14 files" (all blobs and indexes), "Nothing stored yet".</summary>
    internal static string FormatSpace(HistorySpaceUsed used)
    {
        ArgumentNullException.ThrowIfNull(used);
        if (used.FileCount == 0 && used.BlobCount == 0)
        {
            return "Nothing stored yet.";
        }

        string files = used.FileCount == 1 ? "1 file" : used.FileCount.ToString(CultureInfo.CurrentCulture) + " files";
        return $"{HistoryItemViewModel.FormatBytes(used.TotalBytes)} used, for {files}.";
    }

    private async Task ClearHistoryAsync()
    {
        if (_services.ClearHistory is not { } clear)
        {
            return;
        }

        bool confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest(
            "Clear all local history?",
            "Removes every version of every file that Folio kept on this computer. Your files and settings are not changed. This cannot be undone.",
            "Clear history")).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        HistoryStatusText = string.Empty;
        HistoryMaintenanceResult result = await clear().ConfigureAwait(true);
        HistoryStatusText = result.Status switch
        {
            HistoryMaintenanceStatus.Done when result.Failures == 0 => "History cleared.",
            HistoryMaintenanceStatus.Done => "History cleared; some stored copies could not be removed yet and will be removed later.",
            HistoryMaintenanceStatus.Busy => "History is busy; nothing was cleared. Try again.",
            _ => "The history folder could not be changed; nothing was cleared.",
        };
        await RefreshHistorySpaceAsync().ConfigureAwait(true);
    }
}
