using Folio.Core.Bridge.Protocol;
using Folio.Core.Issues;

namespace Folio.ViewModels.Editor;

/// <summary>Tells the page which issue ids to mark (<c>issues.marks</c>, ADR 0880).</summary>
public sealed partial class BridgeSession
{
    /// <summary>False while the tab's issues are not what the page has.</summary>
    private bool _issuesSent;

    private bool _pageHasIssues;

    // No places are sent, so the version of the text does not matter; the page looks for the ids in what it shows.
    private void SendIssues()
    {
        if (_issuesSent || _disposed || !_documentOpen)
        {
            return;
        }

        _issuesSent = true;
        Issues.DocumentIssues issues = _tab.Issues;
        if (issues.Issues.Count == 0 && !_pageHasIssues)
        {
            return;
        }

        _pageHasIssues = issues.Issues.Count > 0;
        Send(BridgeMessages.IssuesMarks, new IssuesMarksPayload
        {
            DocId = DocId,
            Source = issues.Source,
            Issues = [.. issues.Issues.Select(i => new IssueInfo { Id = i.Id, Title = i.Title, State = ToWire(i.State), StateText = i.StateText })],
        });
    }

    private static IssueInfoState ToWire(IssueState state) => state switch
    {
        IssueState.Open => IssueInfoState.Open,
        IssueState.InProgress => IssueInfoState.InProgress,
        IssueState.Blocked => IssueInfoState.Blocked,
        IssueState.Deferred => IssueInfoState.Deferred,
        IssueState.Closed => IssueInfoState.Closed,
        _ => IssueInfoState.Other,
    };
}
