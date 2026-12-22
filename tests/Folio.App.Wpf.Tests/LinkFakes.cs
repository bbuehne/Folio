using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Tests;

/// <summary>The link prompt answered with Open; the real dialog has its own tests (ExternalLinkPromptTests).</summary>
internal sealed class AgreeingPrompt : IExternalLinkPrompt
{
    public List<ExternalLinkRequest> Asked { get; } = [];

    public Task<ExternalLinkChoice> AskAsync(ExternalLinkRequest request)
    {
        Asked.Add(request);
        return Task.FromResult(ExternalLinkChoice.Open);
    }
}

internal sealed class RecordingLauncher : IExternalLauncher
{
    private readonly List<Uri> _opened = [];

    public IReadOnlyList<Uri> Opened
    {
        get
        {
            lock (_opened) return [.. _opened];
        }
    }

    public bool TryOpen(Uri uri)
    {
        lock (_opened) _opened.Add(uri);
        return true;
    }
}
