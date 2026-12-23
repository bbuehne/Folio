using System.Text.Json;
using Folio.Core.IO;
using Folio.Core.Issues.Eponine;

namespace Folio.Core.Issues;

/// <summary>The id the beads tracker gives a project, from <c>.beads/metadata.json</c> (ADR 0882). Found and read by the rules of <see cref="IssueListFile"/>.</summary>
public static class BeadsProject
{
    private const int MaxBytes = 64 * 1024;

    /// <summary>The id of the project <paramref name="documentPath"/> is in, or null. Reads the disk; never throws for what it finds.</summary>
    public static string? IdOf(string documentPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        if (IssueListFile.FindIn(documentPath, "metadata.json") is not { } file)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(SharedFile.ReadUpTo(file.FullName, MaxBytes));
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("project_id", out JsonElement id)
                && id.ValueKind == JsonValueKind.String && EponineList.IsProject(id.GetString()) ? id.GetString() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
