using Folio.Core.Issues;

namespace Folio.ViewModels.Issues;

/// <summary>The issues whose ids stand in a document.</summary>
/// <param name="Issues">In the order they first appear.</param>
/// <param name="Source">Where they come from and as of when, in words.</param>
internal sealed record DocumentIssues(IReadOnlyList<Issue> Issues, string Source)
{
    public static DocumentIssues None { get; } = new([], string.Empty);
}

/// <param name="Folder">The folder to watch for a new list; null when there is none.</param>
/// <param name="Issues">What the document names; null when the list cannot be read now, so what is shown stays.</param>
internal readonly record struct IssueAnswer(string? Folder, DocumentIssues? Issues);

/// <summary>Where <see cref="IssueMarksService"/> gets issues from (ADR 0880): one implementation per choice of <c>issues.source</c>.</summary>
internal interface IIssueSource
{
    /// <summary>The issues may be others now, though no watched folder changed: the shown documents are to be read again. Raised on any thread.</summary>
    event Action? Changed;

    /// <summary>The issues of the project the document is in that <paramref name="text"/> names. Does disk work; called on the thread pool.</summary>
    IssueAnswer Read(string documentPath, string text);
}

/// <summary>The list the beads tracker exports into the repository.</summary>
internal sealed class RepositoryIssueSource : IIssueSource
{
    private readonly IssueListFile _file = new();

    /// <summary>Never raised: the folder of the list is watched.</summary>
    public event Action? Changed
    {
        add { }
        remove { }
    }

    public IssueAnswer Read(string documentPath, string text)
    {
        if (_file.Read(documentPath) is not { } content)
        {
            return new IssueAnswer(null, DocumentIssues.None);
        }

        return new IssueAnswer(
            content.Folder,
            content.Issues is { } list ? new DocumentIssues(list.FindIn(text), $"From .beads/issues.jsonl, as of {list.AsOf.ToLocalTime():g}") : null);
    }
}
