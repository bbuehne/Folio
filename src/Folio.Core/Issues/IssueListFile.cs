using System.Security;
using System.Text;
using System.Text.Json;
using Folio.Core.Git;
using Folio.Core.IO;

namespace Folio.Core.Issues;

/// <summary>What <see cref="IssueListFile.Read"/> found.</summary>
/// <param name="Folder">The folder the file is in, to watch for changes.</param>
/// <param name="Issues">The issues, or null when the file cannot be read now.</param>
public sealed record IssueListFileContent(string Folder, IssueList? Issues);

/// <summary>
/// Reads the issue list the beads tracker exports into a repository, <c>.beads/issues.jsonl</c> (ADR 0880). Only read: no program is
/// started, nothing is written and nothing is sent. The file is as untrusted as any other of the repository.
/// </summary>
public sealed class IssueListFile
{
    internal const string FolderName = ".beads";
    internal const string FileName = "issues.jsonl";

    internal const int MaxBytes = 64 * 1024 * 1024;
    internal const int MaxIssues = 100_000;
    internal const int MaxTitleLength = 300;

    private const int MaxDepth = 256;

    private readonly Lock _gate = new();
    private (string Path, long Length, DateTime Written, IssueList Issues)? _last;

    /// <summary>
    /// The issue list of the project <paramref name="documentPath"/> is in, or null when there is none. The nearest folder upwards
    /// counts, and nothing above the top of the document's own Git working tree. Files on a server and links are not followed: opening a
    /// document must not make Folio log on somewhere. Reads the disk: call it off the UI thread. Never throws for what it finds.
    /// </summary>
    public IssueListFileContent? Read(string documentPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        try
        {
            string full = Path.GetFullPath(documentPath);
            return GitRepository.IsOnThisComputer(full) && Find(full) is { } file ? new IssueListFileContent(file.DirectoryName!, Load(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            return null;
        }
    }

    private static FileInfo? Find(string documentPath)
    {
        int depth = 0;
        for (string? folder = Path.GetDirectoryName(documentPath); folder is not null && depth < MaxDepth; folder = Path.GetDirectoryName(folder), depth++)
        {
            var beads = new DirectoryInfo(Path.Join(folder, FolderName));
            if (beads.Exists)
            {
                var file = new FileInfo(Path.Join(beads.FullName, FileName));
                return !GitRepository.IsLink(beads) && file.Exists && !GitRepository.IsLink(file) && !GitReader.IsElsewhere(file.Attributes) ? file : null;
            }

            if (Path.Exists(Path.Join(folder, ".git")))
            {
                return null;
            }
        }

        return null;
    }

    private IssueList? Load(FileInfo file)
    {
        lock (_gate)
        {
            if (_last is { } last && last.Length == file.Length && last.Written == file.LastWriteTimeUtc && string.Equals(last.Path, file.FullName, StringComparison.Ordinal))
            {
                return last.Issues;
            }
        }

        if (file.Length > MaxBytes)
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = SharedFile.ReadUpTo(file.FullName, MaxBytes + 1L);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // the tracker is writing it
        }

        if (bytes.Length > MaxBytes)
        {
            return null;
        }

        var issues = new IssueList(Parse(bytes), new DateTimeOffset(file.LastWriteTimeUtc));
        lock (_gate)
        {
            _last = (file.FullName, file.Length, file.LastWriteTimeUtc, issues);
        }

        return issues;
    }

    /// <summary>One issue per line. A line that is none (half written, damaged, a record of another kind) is left out.</summary>
    internal static IReadOnlyList<Issue> Parse(ReadOnlySpan<byte> bytes)
    {
        var issues = new List<Issue>();
        while (!bytes.IsEmpty && issues.Count < MaxIssues)
        {
            int end = bytes.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? bytes : bytes[..end];
            bytes = end < 0 ? [] : bytes[(end + 1)..];
            if (ParseLine(line.Trim("\r \t"u8)) is { } issue)
            {
                issues.Add(issue);
            }
        }

        return issues;
    }

    private static Issue? ParseLine(ReadOnlySpan<byte> line)
    {
        if (line.IsEmpty)
        {
            return null;
        }

        string? id = null;
        string? title = null;
        string? status = null;
        string? kind = null;
        try
        {
            var reader = new Utf8JsonReader(line);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                string name = reader.GetString()!;
                reader.Read();
                string? value = reader.TokenType == JsonTokenType.String && name is "id" or "title" or "status" or "_type" ? reader.GetString() : null;
                reader.Skip();
                switch (name)
                {
                    case "id":
                        id = value;
                        break;
                    case "title":
                        title = value;
                        break;
                    case "status":
                        status = value;
                        break;
                    case "_type":
                        kind = value;
                        break;
                }
            }

            if (reader.TokenType != JsonTokenType.EndObject || reader.Read())
            {
                return null;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) // the latter for text that is not valid UTF-8 or UTF-16
        {
            return null;
        }

        return kind is null or "issue" && status != "tombstone" && IssueList.IsId(id) && title is not null ? new Issue(id!, OneLine(title), StateOf(status)) : null;
    }

    private static IssueState StateOf(string? status) => status switch
    {
        "open" => IssueState.Open,
        "in_progress" => IssueState.InProgress,
        "blocked" => IssueState.Blocked,
        "deferred" => IssueState.Deferred,
        "closed" => IssueState.Closed,
        _ => IssueState.Other,
    };

    // One line; nothing that hides or reorders text.
    private static string OneLine(string title)
    {
        var builder = new StringBuilder(Math.Min(title.Length, MaxTitleLength + 1));
        foreach (Rune rune in title.EnumerateRunes())
        {
            if (builder.Length >= MaxTitleLength)
            {
                return builder.ToString().TrimEnd() + "…";
            }

            bool isHidden = Rune.IsControl(rune) || rune.Value is 0x061C or 0x200E or 0x200F or (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069) or 0x2028 or 0x2029;
            if (!isHidden)
            {
                builder.Append(rune.ToString());
            }
            else if (builder.Length > 0 && builder[^1] != ' ')
            {
                builder.Append(' ');
            }
        }

        return builder.ToString().Trim();
    }
}
