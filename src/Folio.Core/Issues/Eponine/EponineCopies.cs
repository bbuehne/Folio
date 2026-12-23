using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Folio.Core.IO;

namespace Folio.Core.Issues.Eponine;

/// <summary>A list as it is kept here.</summary>
/// <param name="CheckedAt">When the server last said that this is the list.</param>
public sealed record EponineCopy(EponineList List, string? Tag, DateTimeOffset CheckedAt);

/// <summary>
/// The copies of issue lists on this computer (ADR 0882), one file for each project, so that ids also work offline. A copy that cannot
/// be written or read is only missing: it comes again from the server. Thread-safe.
/// </summary>
public sealed class EponineCopies(string folder, TimeProvider time)
{
    /// <summary>Eponine's own limit for a list nobody refreshes.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private const int Version = 1;
    private const string Extension = ".json";
    private readonly Lock _gate = new();
    private readonly Dictionary<string, EponineCopy?> _read = new(StringComparer.Ordinal);

    public EponineCopy? Get(string project)
    {
        lock (_gate)
        {
            if (!_read.TryGetValue(project, out EponineCopy? copy))
            {
                _read[project] = copy = Load(project);
            }

            if (copy is not null && time.GetUtcNow() - copy.CheckedAt > MaxAge)
            {
                Remove(project);
                return null;
            }

            return copy;
        }
    }

    /// <summary>Keeps <paramref name="content"/>, a list as the server sent it.</summary>
    /// <exception cref="JsonException">It is not a list.</exception>
    public void Put(string project, byte[] content, string? tag)
    {
        using JsonDocument document = JsonDocument.Parse(content);
        var copy = new EponineCopy(EponineList.Parse(document.RootElement), tag, time.GetUtcNow());
        lock (_gate)
        {
            _read[project] = copy;
            Save(project, copy, document.RootElement);
        }
    }

    /// <summary>The server said that the copy is still right.</summary>
    public void Confirm(string project)
    {
        lock (_gate)
        {
            if (Get(project) is not { } copy)
            {
                return;
            }

            _read[project] = copy = copy with { CheckedAt = time.GetUtcNow() };
            try
            {
                using JsonDocument file = JsonDocument.Parse(SharedFile.ReadUpTo(PathOf(project), MaxFileBytes));
                Save(project, copy, file.RootElement.GetProperty("list"));
            }
            catch (Exception ex) when (IsDamage(ex))
            {
                // The file keeps the older time; it is only deleted sooner.
            }
        }
    }

    public void Remove(string project)
    {
        lock (_gate)
        {
            _read[project] = null;
            AtomicFile.TryDelete(PathOf(project));
        }
    }

    /// <summary>Deletes every copy. False when a file is still there.</summary>
    public bool Clear()
    {
        lock (_gate)
        {
            _read.Clear();
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>Deletes the copies that are too old, also of projects nobody opens any more.</summary>
    public void Prune()
    {
        lock (_gate)
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    return;
                }

                foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles("*" + Extension).ToArray())
                {
                    if (time.GetUtcNow() - new DateTimeOffset(file.LastWriteTimeUtc) > MaxAge)
                    {
                        AtomicFile.TryDelete(file.FullName);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The next start tries again.
            }
        }
    }

    // The list, and as much again for its tag, times and escaping.
    private const int MaxFileBytes = 2 * EponineClient.MaxBytes;

    internal string PathOf(string project) => Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(project)))[..32] + Extension);

    private EponineCopy? Load(string project)
    {
        try
        {
            string path = PathOf(project);
            if (!File.Exists(path))
            {
                return null;
            }

            using JsonDocument document = JsonDocument.Parse(SharedFile.ReadUpTo(path, MaxFileBytes));
            JsonElement root = document.RootElement;
            return root.GetProperty("version").GetInt32() == Version && root.GetProperty("project").GetString() == project
                ? new EponineCopy(EponineList.Parse(root.GetProperty("list")), root.GetProperty("tag").GetString(), root.GetProperty("checkedAt").GetDateTimeOffset())
                : null;
        }
        catch (Exception ex) when (IsDamage(ex))
        {
            return null;
        }
    }

    private void Save(string project, EponineCopy copy, JsonElement list)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            writer.WriteString("project", project);
            writer.WriteString("tag", copy.Tag);
            writer.WriteString("checkedAt", copy.CheckedAt.UtcDateTime);
            writer.WritePropertyName("list");
            list.WriteTo(writer);
            writer.WriteEndObject();
        }

        try
        {
            Directory.CreateDirectory(folder);
            AtomicFile.WriteAllBytes(PathOf(project), stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the file the list still works until Folio closes.
        }
    }

    private static bool IsDamage(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or SecurityException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException;
}
