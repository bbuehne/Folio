using Foundation;
using UIKit;

namespace Folio.App.Maui;

/// <summary>One scene is one Folio window. Files opened from Finder arrive here.</summary>
[Register("SceneDelegate")]
public class SceneDelegate : MauiUISceneDelegate
{
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        ArgumentNullException.ThrowIfNull(connectionOptions);
        base.WillConnect(scene, session, connectionOptions);
        MacShell.Current?.OpenUrls(connectionOptions.UrlContexts);
    }

    public override bool OpenUrl(UIScene scene, NSSet<UIOpenUrlContext> urlContexts)
    {
        MacShell.Current?.OpenUrls(urlContexts);
        return true;
    }
}
