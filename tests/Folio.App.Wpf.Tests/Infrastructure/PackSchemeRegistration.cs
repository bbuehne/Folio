using System.Runtime.CompilerServices;

namespace Folio.App.Wpf.Tests.Infrastructure;

/// <summary>
/// Registers the pack:// scheme for web requests before any test runs. The "brushes exist in every Fluent theme" tests load
/// <c>pack://application:,,,/PresentationFramework.Fluent;...</c> into a <see cref="System.Windows.ResourceDictionary"/> without an
/// Application; that works only once WPF has registered the scheme's request factory, which another test's first WPF object
/// used to do by accident (so a test class that ran first, or alone, failed with "The URI prefix is not recognized").
/// </summary>
internal static class PackSchemeRegistration
{
    [ModuleInitializer]
    internal static void Register()
    {
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
        _ = System.Windows.Application.Current; // Application's static initialisation registers the pack request factory
    }
}
