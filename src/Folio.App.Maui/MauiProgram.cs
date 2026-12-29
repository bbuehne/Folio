using Folio.App.Maui.Views;
using Folio.App.Maui.WebHost;

namespace Folio.App.Maui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        MauiAppBuilder builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<FolioApplication>()
            .ConfigureMauiHandlers(handlers =>
            {
                handlers.AddHandler<FolioPageView, FolioPageViewHandler>();
                handlers.AddHandler<HtmlContentView, HtmlContentViewHandler>();
                handlers.AddHandler<PdfContentView, PdfContentViewHandler>();
                handlers.AddHandler<PdfFindField, PdfFindFieldHandler>();
                handlers.AddHandler<ProblemList, ProblemListHandler>();
                handlers.AddHandler<FolderTree, FolderTreeHandler>();
                handlers.AddHandler<SearchField, SearchFieldHandler>();
                handlers.AddHandler<SearchList, SearchListHandler>();
                handlers.AddHandler<HistoryList, HistoryListHandler>();
                handlers.AddHandler<CommentList, CommentListHandler>();
                handlers.AddHandler<InboxList, InboxListHandler>();
                handlers.AddHandler<LinkList, LinkListHandler>();
                handlers.AddHandler<ActivityList, ActivityListHandler>();
                handlers.AddHandler<ShortcutList, ShortcutListHandler>();
            });
        return builder.Build();
    }
}

/// <summary>The MAUI application. Windows come from the shell (<see cref="Services.MacWindowManager"/>), not from MAUI.</summary>
public sealed class FolioApplication : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        MacShell shell = MacShell.Current ?? throw new InvalidOperationException("The shell is created in Main.");
        shell.Start(this);
        return shell.Windows.CreateForScene();
    }
}
