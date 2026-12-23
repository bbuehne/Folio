using System.Xml.Linq;
using Xunit;

namespace Folio.App.Wpf.Tests;

/// <summary>
/// Every live text of the app announces its changes (folio-927.1, ADR 0860). WPF raises no live-region event by itself, so
/// <c>AutomationProperties.LiveSetting</c> on a text is silent unless something raises the event: <c>LiveAnnounce.Setting</c> is
/// that something. This reads the XAML and the C# of the shell and fails when a live text does not use it, except for the short
/// list below of elements that raise the event by hand because the whole banner or bar is one announcement.
/// </summary>
public sealed class LiveTextGuardTests
{
    private static readonly XNamespace Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    /// <summary>
    /// Raise the event by hand on purpose: each is a pane (UserControl) announced once when its notice changes, with a name
    /// that is the message. File names relative to src/Folio.App.Wpf.
    /// </summary>
    private static readonly string[] HandRaisedBanners =
    [
        "Controls/DefaultAppBanner",
        "Controls/ExternalChangeBanner",
        "Controls/OpenRequestBar",
        "Controls/RecoveryBanner",
        "Controls/ScreenshotPermissionBar",
        "Controls/SessionPermissionBar",
        "Controls/UpdateDownloadBar",
    ];

    /// <summary>C# files that may mention the live-region event: the mechanism itself, the Region and the banners above.</summary>
    private static readonly string[] MayRaiseTheEvent =
    [
        "Controls/LiveAnnounce.cs",
        "Controls/Region.cs",
        .. HandRaisedBanners.Select(b => b + ".xaml.cs"),
    ];

    private static string AppRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Folio.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return Path.Combine(dir ?? throw new InvalidOperationException("Folio.slnx not found above the test folder."), "src", "Folio.App.Wpf");
    }

    private static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static IEnumerable<string> Files(string root, string pattern) =>
        Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string? Attr(XElement e, string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == name)?.Value;

    private static bool IsLiveSettingAttribute(XAttribute a) => a.Name.LocalName == "AutomationProperties.LiveSetting";

    private static bool IsMechanismAttribute(XAttribute a) => a.Name.LocalName == "LiveAnnounce.Setting";

    [Fact]
    public void No_text_marks_a_live_setting_without_the_mechanism_but_the_listed_banners_and_regions()
    {
        string root = AppRoot();
        var problems = new List<string>();
        foreach (string file in Files(root, "*.xaml"))
        {
            string rel = Rel(root, file);
            XDocument doc = XDocument.Load(file);
            foreach (XElement e in doc.Descendants())
            {
                if (e.Name == Wpf + "Setter" && Attr(e, "Property") is "AutomationProperties.LiveSetting")
                {
                    problems.Add($"{rel}: a Setter of AutomationProperties.LiveSetting (use LiveAnnounce.Setting)");
                }

                if (!e.Attributes().Any(IsLiveSettingAttribute))
                {
                    continue;
                }

                bool isRoot = e == doc.Root;
                bool bannerRoot = isRoot && HandRaisedBanners.Contains(rel[..^".xaml".Length]);
                bool announcedRegion = e.Name.LocalName == "Region" && Attr(e, "AnnounceWhen") is not null;
                if (!bannerRoot && !announcedRegion)
                {
                    problems.Add($"{rel}: <{e.Name.LocalName} {Attr(e, "AutomationProperties.AutomationId")}> has AutomationProperties.LiveSetting; use controls:LiveAnnounce.Setting on a TextBlock, or Region.AnnounceWhen");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Only_the_mechanism_the_region_and_the_banners_raise_the_live_region_event_or_set_the_setting_in_code()
    {
        string root = AppRoot();
        var problems = new List<string>();
        foreach (string file in Files(root, "*.cs"))
        {
            string rel = Rel(root, file);
            if (MayRaiseTheEvent.Contains(rel))
            {
                continue;
            }

            string text = File.ReadAllText(file);
            foreach (string needle in new[] { "LiveRegionChanged", "SetLiveSetting" })
            {
                if (text.Contains(needle, StringComparison.Ordinal))
                {
                    problems.Add($"{rel}: mentions {needle}; use LiveAnnounce.SetSetting for a TextBlock");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_hand_raised_list_names_files_that_exist_and_still_raise_the_event()
    {
        string root = AppRoot();
        foreach (string banner in HandRaisedBanners)
        {
            Assert.True(File.Exists(Path.Combine(root, banner + ".xaml")), banner + ".xaml is on the list but gone");
            Assert.Contains("LiveRegionChanged", File.ReadAllText(Path.Combine(root, banner + ".xaml.cs")));
        }

        Assert.True(File.Exists(Path.Combine(root, "Controls/Region.cs")));
    }

    [Fact]
    public void A_live_text_has_no_fixed_name_that_hides_its_text_and_is_a_TextBlock()
    {
        string root = AppRoot();
        var problems = new List<string>();
        foreach (string file in Files(root, "*.xaml"))
        {
            string rel = Rel(root, file);
            XDocument doc = XDocument.Load(file);

            // Styles that make a text live (a Setter of the mechanism) and the texts that use them by key.
            HashSet<string> liveStyles = [.. doc.Descendants(Wpf + "Style")
                .Where(s => s.Descendants(Wpf + "Setter").Any(t => Attr(t, "Property") == "controls:LiveAnnounce.Setting"))
                .Select(s => s.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value)
                .OfType<string>()];

            foreach (XElement e in doc.Descendants())
            {
                bool live = e.Attributes().Any(IsMechanismAttribute)
                    || (Attr(e, "Style") is { } style && liveStyles.Any(k => style.Contains(k, StringComparison.Ordinal)));
                if (!live)
                {
                    continue;
                }

                if (e.Name.LocalName != "TextBlock")
                {
                    problems.Add($"{rel}: <{e.Name.LocalName}> uses LiveAnnounce.Setting, which supports a TextBlock only");
                }

                // The reader hears the name; a literal one replaces the message. A bound name is the message itself.
                if (Attr(e, "AutomationProperties.Name") is { } name && !name.StartsWith('{'))
                {
                    problems.Add($"{rel}: live <TextBlock {Attr(e, "AutomationProperties.AutomationId")}> has the fixed name \"{name}\", which hides its text");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_scan_finds_the_live_texts_it_is_meant_to_guard()
    {
        // Guards the guard: if the folder layout or the attribute spelling changes, the scans above would pass by seeing nothing.
        string root = AppRoot();
        int mechanism = Files(root, "*.xaml").Sum(f => XDocument.Load(f).Descendants().Count(e => e.Attributes().Any(IsMechanismAttribute)));
        Assert.True(mechanism >= 25, $"only {mechanism} texts use LiveAnnounce.Setting in XAML");
    }
}
