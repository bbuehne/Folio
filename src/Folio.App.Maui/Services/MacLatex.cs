using Folio.Core.Latex;
using Folio.Core.Paths;
using Folio.ViewModels.Latex;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Maui.Services;

/// <summary>
/// The LaTeX engine and compiles of this Folio (ADR 0202, 0894): Tectonic in Folio's cache, downloaded only after the user's yes in a PDF
/// view. Nothing runs until a <c>.tex</c> tab shows its rendered view.
/// </summary>
internal sealed class MacLatex
{
    /// <summary>
    /// .NET's own handler, as on Windows and in the tests: the Mac's would keep a copy of the download in its cache. The installer watches
    /// for a transfer that stalls, so there is no limit here.
    /// </summary>
    private readonly HttpClient _http = new(new SocketsHttpHandler()) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly LatexEngineViewModel _engine;
    private readonly LatexBuildService _builds;
    private readonly LatexBuildFolderPruner _pruner;
    private readonly CancellationTokenSource _ending = new();
    private Task _pruning = Task.CompletedTask;

    public MacLatex(AppPaths paths, IUiDispatcher dispatcher, ILoggerFactory logs)
    {
        TectonicLayout layout = TectonicLayout.From(paths);
        var tectonic = new TectonicInstaller(layout, _http, loggerFactory: logs);
        var compiler = new TectonicCompiler(tectonic, layout, loggerFactory: logs);
        _builds = new LatexBuildService(compiler, loggerFactory: logs);
        _engine = new LatexEngineViewModel(tectonic, dispatcher, logs.CreateLogger("Folio.Latex"));
        _pruner = new LatexBuildFolderPruner(layout, () => _builds.OpenRootPaths().Select(compiler.BuildDirectoryFor), loggerFactory: logs);
        Services = new LatexServices(_engine, _builds);
    }

    public LatexServices Services { get; }

    /// <summary>Old build folders go, never one that is in use (ADR 0829).</summary>
    public void StartPruning() => _pruning = _pruner.StartAsync(_ending.Token);

    /// <summary>Ends a download and every compile with its process.</summary>
    public async Task EndAsync()
    {
        _engine.Dispose();
        await _ending.CancelAsync().ConfigureAwait(false);
        await _builds.DisposeAsync().ConfigureAwait(false);
        await _pruning.ConfigureAwait(false);
        _http.Dispose();
    }
}
