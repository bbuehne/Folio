using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>Source checks for the Inbox of the Mac shell (ADR 0903): what no test of the shared code can see.</summary>
public sealed class MacInboxRulesTests
{
    private static readonly string App = Path.Combine(ArchitectureRules.FindRepoRoot(), "src", "Folio.App.Maui");

    /// <summary>A Return or a Space meant for the document must never let a session in, and neither may the second click of a double click.</summary>
    [Fact]
    public void The_question_about_a_session_takes_no_keyboard_and_no_early_click()
    {
        string bar = Read("Views", "SessionQuestionBar.cs");

        Assert.DoesNotMatch(new Regex(@"BecomeFirstResponder|\.Focus\(|TakeKeyboard|KeyCommand"), bar);
        Match press = Regex.Match(bar, @"MakeButton\(title, \(\) =>\s*\{(?<body>.*?)\}\);", RegexOptions.Singleline);
        Assert.Contains("_shownAt >= TooSoon && command.CanExecute(null)) command.Execute(null)", press.Groups["body"].Value, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(bar, @"\.Execute\("));
    }

    /// <summary>macOS asks the user when the first notification is due, not when Folio starts or the settings open.</summary>
    [Fact]
    public void Permission_for_notifications_is_asked_for_only_to_show_one()
    {
        string source = Read("Services", "MacNotifications.cs");
        string show = Regex.Match(source, @"async void Show\(.*?\n    \}", RegexOptions.Singleline).Value;

        Assert.Single(Regex.Matches(source, "RequestAuthorizationAsync"));
        // Asked without the badge, macOS also hides the number on the Dock icon, which showed before.
        Assert.Contains("RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Badge)", show, StringComparison.Ordinal);
        Assert.DoesNotContain("Sound", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// UIKit reports no change when a program sets the text of a box, as dictation and text snippets may. The answer was then sent without it.
    /// </summary>
    [Fact]
    public void A_text_that_a_program_puts_into_a_box_counts_as_typed()
    {
        string setter = Regex.Match(Read("Views", "CommentParts.cs"), @"override string\? Text\s*\{.*?\n    \}", RegexOptions.Singleline).Value;

        Assert.Contains("if (!_showing) Wrote();", setter, StringComparison.Ordinal);
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([App, .. parts]));
}
