using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Folio.Core.Links;

namespace Folio.ViewModels.Links;

/// <summary>One row of the Problems list (folio-d64.10, ADR 0845): a broken link, a missing image or anchor, or a letter-case note.</summary>
public sealed class ProblemRowViewModel
{
    internal ProblemRowViewModel(LinkProblem problem, Func<ProblemRowViewModel, Task> open)
    {
        Problem = problem ?? throw new ArgumentNullException(nameof(problem));
        ArgumentNullException.ThrowIfNull(open);
        OpenCommand = new AsyncRelayCommand(() => open(this));
    }

    /// <summary>The problem the row shows.</summary>
    public LinkProblem Problem { get; }

    /// <summary>The document's file name.</summary>
    public string FileName => LinkRowText.FileName(Problem.SourceRelativePath);

    /// <summary>The document's folder from the workspace root ('/'-separated), empty at the root.</summary>
    public string Folder => LinkRowText.Folder(Problem.SourceRelativePath);

    /// <summary>"Line 12".</summary>
    public string LineText => string.Create(CultureInfo.InvariantCulture, $"Line {Problem.Line}");

    /// <summary>What is wrong, in one sentence.</summary>
    public string Message => Problem.Message;

    /// <summary>The source line of the link, shortened.</summary>
    public string Context => Problem.Context;

    /// <summary>True for a note (letter case, or a link the preview does not open), false for a broken link.</summary>
    public bool IsNote => Problem.IsNote;

    /// <summary>The kind, as a short label: "Broken link", "Missing image", "Missing anchor", "Note".</summary>
    public string KindText => Problem.Kind switch
    {
        LinkProblemKind.MissingImage => "Missing image",
        LinkProblemKind.MissingAnchor => "Missing anchor",
        LinkProblemKind.CaseMismatch or LinkProblemKind.RootAbsoluteLink or LinkProblemKind.DrivePathLink or LinkProblemKind.NetworkLink => "Note",
        _ => "Broken link",
    };

    /// <summary>What a screen reader says for the row: "guide.md, docs, line 12, Broken link: File not found: ../a.md".</summary>
    public string AccessibleName => LinkRowText.Accessible(FileName, Folder, Problem.Line, $"{KindText}: {Message}");

    /// <summary>Opens the document (or goes to its tab) and puts the caret on the link.</summary>
    public IAsyncRelayCommand OpenCommand { get; }
}

/// <summary>One row of the Backlinks list (folio-d64.10, ADR 0845): a place in another workspace document that links to the current one.</summary>
public sealed class BacklinkRowViewModel
{
    internal BacklinkRowViewModel(Backlink backlink, Func<BacklinkRowViewModel, Task> open)
    {
        Backlink = backlink ?? throw new ArgumentNullException(nameof(backlink));
        ArgumentNullException.ThrowIfNull(open);
        OpenCommand = new AsyncRelayCommand(() => open(this));
    }

    /// <summary>The link the row shows.</summary>
    public Backlink Backlink { get; }

    /// <summary>The linking document's file name.</summary>
    public string FileName => LinkRowText.FileName(Backlink.SourceRelativePath);

    /// <summary>Its folder from the workspace root, empty at the root.</summary>
    public string Folder => LinkRowText.Folder(Backlink.SourceRelativePath);

    /// <summary>"Line 12".</summary>
    public string LineText => string.Create(CultureInfo.InvariantCulture, $"Line {Backlink.Line}");

    /// <summary>The source line of the link, shortened.</summary>
    public string Context => Backlink.Context;

    /// <summary>"#setup" when the link names a heading, else empty.</summary>
    public string FragmentText => Backlink.Fragment is { Length: > 0 } fragment ? "#" + fragment : string.Empty;

    /// <summary>What a screen reader says for the row: "index.md, line 3: See [the guide](guide.md)".</summary>
    public string AccessibleName => LinkRowText.Accessible(FileName, Folder, Backlink.Line, Context);

    /// <summary>Opens the linking document (or goes to its tab) and puts the caret on the link.</summary>
    public IAsyncRelayCommand OpenCommand { get; }
}

internal static class LinkRowText
{
    public static string FileName(string relativePath)
    {
        int slash = relativePath.LastIndexOf('/');
        return slash < 0 ? relativePath : relativePath[(slash + 1)..];
    }

    public static string Folder(string relativePath)
    {
        int slash = relativePath.LastIndexOf('/');
        return slash < 0 ? string.Empty : relativePath[..slash];
    }

    public static string Accessible(string fileName, string folder, int line, string detail) =>
        string.Create(CultureInfo.InvariantCulture, $"{fileName}{(folder.Length > 0 ? ", " + folder : string.Empty)}, line {line}: {detail}");
}
