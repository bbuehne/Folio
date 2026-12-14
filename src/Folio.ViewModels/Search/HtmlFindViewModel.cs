using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Folio.ViewModels.Search;

/// <summary>What the HTML view does for its find bar (folio-6ov, ADR 0824).</summary>
public enum HtmlFindOperation
{
    /// <summary>Start a new find session with <see cref="HtmlFindCommand.Query"/> and the options (WebView2 <c>Find.StartAsync</c>).</summary>
    Start = 0,

    /// <summary>Go to the next match (<c>Find.FindNext</c>).</summary>
    Next,

    /// <summary>Go to the previous match (<c>Find.FindPrevious</c>).</summary>
    Previous,

    /// <summary>End the session and remove the highlights (<c>Find.Stop</c>).</summary>
    Stop,

    /// <summary>Give the bar's text box the keyboard.</summary>
    FocusInput,
}

/// <summary>One request from the find bar to the HTML view.</summary>
/// <param name="Operation">What to do.</param>
/// <param name="Query">The text to find (for <see cref="HtmlFindOperation.Start"/>).</param>
/// <param name="MatchCase">Case-sensitive.</param>
/// <param name="WholeWord">Whole words only.</param>
public sealed record HtmlFindCommand(HtmlFindOperation Operation, string Query, bool MatchCase, bool WholeWord);

/// <summary>
/// The find bar of an HTML tab's isolated rendered view (folio-6ov, ADR 0824). The view has no bridge and runs no script of
/// Folio's in the user's document (ADR 0407, 0820), so finding is WebView2's own Find API, run by the view
/// (<see cref="CommandRequested"/>); the view reports the counts back (<see cref="ReportMatches"/>). The bar is the host's (WPF),
/// with WebView2's own find dialog suppressed, so it looks and works like the find bar over the Markdown preview: text box, "3 of
/// 12", Next, Previous, Match case, Whole word, Esc closes. UI thread.
/// </summary>
public sealed partial class HtmlFindViewModel : ObservableObject
{
    /// <summary>What the bar says when the WebView2 Runtime has no Find API (it was added in Runtime 139).</summary>
    public const string UnavailableText = "Find is not available in the rendered HTML view with this WebView2 Runtime. Raw and Split view can search the source.";

    public HtmlFindViewModel()
    {
        NextCommand = new RelayCommand(Next);
        PreviousCommand = new RelayCommand(Previous);
        CloseCommand = new RelayCommand(Close);
    }

    /// <summary>Raised for every request the view must carry out.</summary>
    public event EventHandler<HtmlFindCommand>? CommandRequested;

    /// <summary>True while the bar is shown.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    /// <summary>The text to find. Changing it while the bar is open starts a new search.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string Query { get; set; } = string.Empty;

    /// <summary>Match case. Changing it searches again.</summary>
    [ObservableProperty]
    public partial bool MatchCase { get; set; }

    /// <summary>Whole words only. Changing it searches again.</summary>
    [ObservableProperty]
    public partial bool WholeWord { get; set; }

    /// <summary>Matches of the current search, as the view last reported.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial int MatchCount { get; private set; }

    /// <summary>The 1-based position of the current match, or 0 when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial int ActiveMatch { get; private set; }

    /// <summary>Set when the view cannot find (no Find API in the WebView2 Runtime); the bar shows it instead of a count.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? UnavailableMessage { get; private set; }

    /// <summary>The count the bar shows and reads out: "3 of 12", "No results", or nothing before a query is typed.</summary>
    public string StatusText => UnavailableMessage ?? FormatStatus(Query, MatchCount, ActiveMatch);

    /// <summary>Next match (Enter, F3, the Next button).</summary>
    public IRelayCommand NextCommand { get; }

    /// <summary>Previous match (Shift+Enter, Shift+F3, the Previous button).</summary>
    public IRelayCommand PreviousCommand { get; }

    /// <summary>Close the bar (Esc, the Close button).</summary>
    public IRelayCommand CloseCommand { get; }

    /// <summary>The count text for a query, a match count and the 1-based current match (0: none yet).</summary>
    public static string FormatStatus(string query, int count, int active)
    {
        if (string.IsNullOrEmpty(query))
        {
            return string.Empty;
        }

        if (count <= 0)
        {
            return "No results";
        }

        return active > 0 ? $"{active} of {count}" : $"{count} found";
    }

    /// <summary>
    /// Carries out a find command for this view (Find, Find Next, Find Previous). Find opens the bar and gives it the keyboard
    /// (with <see cref="FindRequest.Query"/>, searching for it); Next and Previous move through the matches, or open the bar when
    /// there is nothing to search for yet.
    /// </summary>
    public void Handle(FindRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        switch (request.Action)
        {
            case FindAction.FindNext when IsOpen && Query.Length > 0 && request.Query is null:
                Next();
                break;
            case FindAction.FindPrevious when IsOpen && Query.Length > 0 && request.Query is null:
                Previous();
                break;
            default:
                Open(request.Query);
                break;
        }
    }

    /// <summary>Shows the bar and gives it the keyboard; with <paramref name="query"/>, searches for it.</summary>
    public void Open(string? query = null)
    {
        bool wasOpen = IsOpen;
        IsOpen = true;
        if (query is not null && query != Query)
        {
            Query = query; // OnQueryChanged searches
        }
        else if (!wasOpen && Query.Length > 0)
        {
            Search();
        }

        Raise(HtmlFindOperation.FocusInput);
    }

    /// <summary>Next match; with nothing to search for, opens the bar.</summary>
    public void Next() => Move(HtmlFindOperation.Next);

    /// <summary>Previous match; with nothing to search for, opens the bar.</summary>
    public void Previous() => Move(HtmlFindOperation.Previous);

    /// <summary>Hides the bar and ends the session; the query is kept for the next Find.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        MatchCount = 0;
        ActiveMatch = 0;
        Raise(HtmlFindOperation.Stop);
    }

    /// <summary>The view's count changed (<c>MatchCountChanged</c>, <c>ActiveMatchIndexChanged</c>). <paramref name="active"/> is 1-based, or -1 or 0 for none.</summary>
    public void ReportMatches(int count, int active)
    {
        MatchCount = Math.Max(0, count);
        ActiveMatch = count > 0 && active > 0 ? Math.Min(active, count) : 0;
    }

    /// <summary>The view cannot find (no Find API in this WebView2 Runtime): the bar says so instead of counting.</summary>
    public void ReportUnavailable() => UnavailableMessage = UnavailableText;

    /// <summary>The document loaded again (an agent rewrote it, Reload): an open bar searches the new page with the same query.</summary>
    public void OnDocumentReloaded()
    {
        if (IsOpen && Query.Length > 0)
        {
            Search();
        }
    }

    partial void OnQueryChanged(string value)
    {
        if (!IsOpen)
        {
            return;
        }

        if (value.Length == 0)
        {
            MatchCount = 0;
            ActiveMatch = 0;
            Raise(HtmlFindOperation.Stop);
            return;
        }

        Search();
    }

    partial void OnMatchCaseChanged(bool value) => SearchIfOpen();

    partial void OnWholeWordChanged(bool value) => SearchIfOpen();

    private void SearchIfOpen()
    {
        if (IsOpen && Query.Length > 0)
        {
            Search();
        }
    }

    private void Search() => Raise(HtmlFindOperation.Start);

    private void Move(HtmlFindOperation operation)
    {
        if (!IsOpen || Query.Length == 0)
        {
            Open();
            return;
        }

        Raise(operation);
    }

    private void Raise(HtmlFindOperation operation) =>
        CommandRequested?.Invoke(this, new HtmlFindCommand(operation, Query, MatchCase, WholeWord));
}
