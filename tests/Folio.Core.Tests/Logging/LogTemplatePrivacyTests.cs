using System.Text;
using System.Text.RegularExpressions;
using Folio.Core.Logging;
using Xunit;

namespace Folio.Core.Tests.Logging;

/// <summary>
/// The logging privacy policy (ADR 0055) checked over the source (folio-yzu.5): a log call at Information or above that names a path or
/// an address passes it through <see cref="LogPrivacy"/>. Crash reports copy log lines, so this covers them too.
/// </summary>
public sealed class LogTemplatePrivacyTests
{
    private static readonly Regex Call = new(@"\.Log(Information|Warning|Error|Critical)\(", RegexOptions.CultureInvariant);

    private static readonly Regex Placeholder = new(@"\{(\w+)(?:[,:][^}]*)?\}", RegexOptions.CultureInvariant);

    /// <summary>Placeholders that name a place on disk or on the web.</summary>
    private static readonly Regex Place = new(
        @"^(Data|Web|Exe|Root|Source|Address|Href|DataDir|Problem)$|(?<!^On)(Path|File|Folder|Directory|Uri|Url)$", RegexOptions.CultureInvariant);

    /// <summary>Expressions that are a path or an address, whatever the placeholder is called.</summary>
    private static readonly Regex PlaceExpression = new(
        @"\b(FullPath|FilePath|RootPath|SourcePath|AbsoluteUri|SessionFilePath|ExePath)\b|^\s*(path|uri|url|target|address)\s*$|[a-z]\w*\.(Uri|Path)\s*$",
        RegexOptions.CultureInvariant);

    /// <summary>Calls that log no place although they look like it: file, argument, why.</summary>
    private static readonly (string File, string Argument, string Why)[] NotAPlace =
    [
        ("CrashHandler.cs", "Path.GetFileName(report)", "the crash report's own name, crash-<time>-p<pid>.txt"),
        ("TectonicCompiler.cs", "tag", "LogPrivacy.HashPath of the root"),
        ("VelopackStartup.cs", "result.Path", "what happened to the PATH entry (an enum)"),
        ("VelopackStartup.cs", "run.Result.Path", "what happened to the PATH entry (an enum)"),
        ("ShellIntegrationFollower.cs", "run.Result.Path", "what happened to the PATH entry (an enum)"),
        ("BridgeSession.cs", "payload.Source", "which part of Folio's own page failed"),
        ("PrimaryShell.cs", "markerProblem", "why Folio's own run marker was not written"),
        ("LatexPreviewSession.cs", "sync.Problem", "why there is no SyncTeX, in Folio's words"),

        // Not exempt for good: these three calls are changed by folio-yzu.4, which owns the files. Remove the lines when it is merged.
        ("ExternalChangeService.cs", "file.Path", "changed by folio-yzu.4"),
        ("ExternalChangeService.cs", "(change as FileChange)?.Path", "changed by folio-yzu.4"),
        ("ExternalChangeViewModel.cs", "path", "changed by folio-yzu.4"),
    ];

    private static string Source { get; } = FindSource();

    private static string FindSource()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Folio.slnx")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "src");
    }

    private static IEnumerable<string> Violations(string file, string text)
    {
        foreach (Match call in Call.Matches(text))
        {
            List<string> arguments = Arguments(text, call.Index + call.Length);
            int template = arguments.FindIndex(a => a.Contains('"') && a.TrimStart().StartsWith('"'));
            if (template < 0)
            {
                continue;
            }

            string[] names = [.. Placeholder.Matches(arguments[template]).Select(m => m.Groups[1].Value)];
            for (int i = 0; i < names.Length && template + 1 + i < arguments.Count; i++)
            {
                string argument = arguments[template + 1 + i].Trim();
                if ((Place.IsMatch(names[i]) || PlaceExpression.IsMatch(argument))
                    && !argument.Contains("LogPrivacy.", StringComparison.Ordinal)
                    && !NotAPlace.Any(n => n.File == file && n.Argument == argument))
                {
                    int line = text.AsSpan(0, call.Index).Count('\n') + 1;
                    yield return $"{file}:{line}: {{{names[i]}}} = {argument}";
                }
            }
        }
    }

    /// <summary>The top-level arguments of a call whose first argument starts at <paramref name="start"/>.</summary>
    private static List<string> Arguments(string text, int start)
    {
        var arguments = new List<string>();
        var current = new StringBuilder();
        int depth = 0;
        bool inString = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                current.Append(c);
                if (c == '\\' && i + 1 < text.Length)
                {
                    current.Append(text[++i]);
                }
                else if (c == '"')
                {
                    inString = false;
                }

                continue;
            }

            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' when depth == 0:
                    arguments.Add(current.ToString());
                    return arguments;
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    arguments.Add(current.ToString());
                    current.Clear();
                    continue;
            }

            current.Append(c);
        }

        return arguments;
    }

    [Fact]
    public void No_log_call_at_information_or_above_names_a_path_or_a_full_address()
    {
        int calls = 0;
        var found = new List<string>();
        foreach (string path in Directory.EnumerateFiles(Source, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(Source, path);
            if (relative.Split(Path.DirectorySeparatorChar).Any(p => p is "obj" or "bin" or "node_modules"))
            {
                continue;
            }

            string text = File.ReadAllText(path);
            calls += Call.Count(text);
            found.AddRange(Violations(Path.GetFileName(path), text));
        }

        Assert.True(calls > 200, $"Only {calls} log calls were found: the scan does not see the source.");
        Assert.True(found.Count == 0, "Log a path with LogPrivacy.HashPath and an address with LogPrivacy.SiteOf (ADR 0055):\n" + string.Join("\n", found));
    }

    [Theory]
    [InlineData("_log.LogInformation(\"open {Path}\", path);", true)]
    [InlineData("_log.LogWarning(ex, \"open {Name} at {Url}\", name, url);", true)]
    [InlineData("_log.LogInformation(\n    \"open {What}\",\n    document.FilePath);", true)]
    [InlineData("_log.LogError(e, \"{Count} of {File}\", Count(a, b), change?.Path);", true)]
    [InlineData("_log.LogInformation(\"open {Path}\", LogPrivacy.HashPath(path));", false)]
    [InlineData("_log.LogDebug(\"open {Path}\", path);", false)]
    [InlineData("_log.LogInformation(\"{Count} (a, b) files\", count);", false)]
    public void The_scan_sees_what_it_must(string code, bool reported) => Assert.Equal(reported, Violations("x.cs", code).Any());

    [Fact]
    public void Addresses_are_logged_as_their_site_and_own_folders_without_the_users_name()
    {
        Assert.Equal("https://example.com", LogPrivacy.SiteOf(new Uri("https://user:secret@example.com:8443/path?query=1#fragment")));
        Assert.Equal("mailto:", LogPrivacy.SiteOf(new Uri("mailto:someone@example.com?body=text")));
        Assert.Equal("file:", LogPrivacy.SiteOf(new Uri("file:///C:/Users/alice/x.md")));
        Assert.Equal("address:relative", LogPrivacy.SiteOf("data/my cars.csv"));
        Assert.Equal("address:none", LogPrivacy.SiteOf((string?)null));

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(@"%LOCALAPPDATA%\Folio\Logs", LogPrivacy.OwnPath(Path.Combine(local, "Folio", "Logs")));
        Assert.StartsWith("path:", LogPrivacy.OwnPath(Path.Combine(local, "Other", "x")), StringComparison.Ordinal);
        Assert.Equal("file not found", LogPrivacy.ReasonOf("https://example.com/a?b=1: file not found"));
        Assert.Equal("no reason given", LogPrivacy.ReasonOf("something"));
    }
}
