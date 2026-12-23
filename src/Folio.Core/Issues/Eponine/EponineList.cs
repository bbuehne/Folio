using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace Folio.Core.Issues.Eponine;

/// <summary>One of the lists a server has.</summary>
/// <param name="Project">The id the tracker and Folio share, such as the <c>project_id</c> of beads.</param>
/// <param name="Name">For the person; one line, untrusted.</param>
public sealed record EponineListName(string Project, string Name);

/// <summary>A project's issue list, format 1 of Eponine (ADR 0882). All of it is untrusted.</summary>
/// <param name="Name">For the person; one line.</param>
/// <param name="Issues">The issues, with the time the publisher last knew them to be right.</param>
public sealed record EponineList(string Name, IssueList Issues)
{
    internal const int MaxLists = 100;
    internal const int MaxIssues = 5000;
    internal const int MaxNameLength = 200;
    private const int Format = 1;

    /// <summary>True for an id that can stand in a request.</summary>
    public static bool IsProject([NotNullWhen(true)] string? project) =>
        project is { Length: > 0 and <= 100 } && project.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-') && project.Trim('.').Length > 0;

    /// <summary>Fields it does not know are ignored; damaged issues are left out.</summary>
    /// <exception cref="JsonException">It is not a list of this format.</exception>
    internal static EponineList Parse(JsonElement root)
    {
        try
        {
            if (root.GetProperty("format").GetInt32() != Format)
            {
                throw new JsonException("The list has a format this version of Folio does not know.");
            }

            var issues = new List<Issue>();
            foreach (JsonElement item in root.GetProperty("issues").EnumerateArray().Take(MaxIssues))
            {
                if (item.ValueKind == JsonValueKind.Object && Text(item, "id") is { } id && Text(item, "title") is { } title)
                {
                    string? state = Text(item, "state");
                    IssueState known = IssueText.StateOf(state);
                    issues.Add(new Issue(id, IssueText.OneLine(title), known)
                    {
                        StateText = known == IssueState.Other && !string.IsNullOrWhiteSpace(state) ? IssueText.OneLine(state, IssueText.MaxStateLength) : null,
                    });
                }
            }

            return new EponineList(NameOf(root), new IssueList(issues, Time(root)));
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new JsonException("Not an issue list.", ex);
        }
    }

    /// <exception cref="JsonException">It is something else.</exception>
    internal static IReadOnlyList<EponineListName> ParseNames(JsonElement root)
    {
        try
        {
            return
            [
                .. root.GetProperty("lists").EnumerateArray().Take(MaxLists)
                    .Where(l => l.ValueKind == JsonValueKind.Object && IsProject(Text(l, "project")))
                    .Select(l => new EponineListName(Text(l, "project")!, NameOf(l))),
            ];
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException)
        {
            throw new JsonException("Not a list of issue lists.", ex);
        }
    }

    private static string NameOf(JsonElement item) =>
        IssueText.OneLine(Text(item, "name") ?? string.Empty, MaxNameLength) is { Length: > 0 } name ? name : "Unnamed list";

    private static DateTimeOffset Time(JsonElement root) =>
        DateTimeOffset.Parse(root.GetProperty("asOf").GetString() ?? string.Empty, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static string? Text(JsonElement item, string name)
    {
        try
        {
            return item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException) // not valid Unicode
        {
            return null;
        }
    }
}
