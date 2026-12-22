using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>Answers the link prompt with <see cref="Answer"/>, or when <see cref="Pending"/> completes.</summary>
internal sealed class FakeLinkPrompt : IExternalLinkPrompt
{
    public List<ExternalLinkRequest> Asked { get; } = [];

    public ExternalLinkChoice Answer { get; set; }

    public Task<ExternalLinkChoice>? Pending { get; set; }

    public Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request)
    {
        Asked.Add(request);
        return Pending ?? Task.FromResult(Answer);
    }
}

internal sealed class RecordingLauncher : IExternalLauncher
{
    public List<Uri> Opened { get; } = [];

    public bool TryOpen(Uri uri)
    {
        Opened.Add(uri);
        return true;
    }
}
