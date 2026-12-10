using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Folio.Core.Paths;
using Folio.Core.Settings;

namespace Folio.Snap;

/// <summary>
/// The file side of a shot: the settings file written before Folio starts, and the <c>afterLoad</c> steps that change a file
/// the way another program would (an agent saving: a temporary file, then a rename over the target). Only files in the
/// shot's own temporary input folder are touched; the manifest's originals (fixtures/) are only read.
/// </summary>
internal static class SnapFiles
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Writes <paramref name="settings"/> as <c>settings.json</c> of <paramref name="dataDirectory"/> (flat dotted keys become
    /// nested objects), then loads it with Core's <see cref="SettingsStore"/> and fails if it reports anything: the file must be
    /// one Folio reads without complaint.
    /// </summary>
    /// <exception cref="SnapException">The settings file is not accepted by Folio's own loader.</exception>
    public static void WriteSettings(IReadOnlyList<KeyValuePair<string, JsonElement>> settings, string dataDirectory, string where)
    {
        if (settings.Count == 0)
        {
            return;
        }

        var root = new JsonObject();
        foreach ((string key, JsonElement value) in settings)
        {
            string[] segments = key.Split('.');
            JsonObject current = root;
            for (int i = 0; i < segments.Length - 1; i++)
            {
                current = (JsonObject)(current[segments[i]] ??= new JsonObject());
            }

            current[segments[^1]] = JsonNode.Parse(value.GetRawText());
        }

        AppPaths paths = AppPaths.FromEnvironment(dataDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.SettingsFile)!);
        File.WriteAllText(paths.SettingsFile, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

        using var store = new SettingsStore(paths);
        if (store.Diagnostics.Count > 0)
        {
            throw new SnapException(
                $"{where}: Folio's settings loader did not accept the shot's settings: " +
                string.Join("; ", store.Diagnostics.Select(d => $"{d.Key ?? "file"}: {d.Message}")));
        }
    }

    /// <summary>Applies a writeFile, editFile or deleteFile step to the shot's input folder.</summary>
    /// <exception cref="SnapException">The file is missing, not UTF-8, or the text to replace is not there exactly once.</exception>
    public static void Apply(SnapStep step, string folder)
    {
        switch (step)
        {
            case WriteFileStep write:
            {
                byte[] bytes = write.Bytes
                    ?? (write.SourcePath is { } source ? File.ReadAllBytes(source) : new UTF8Encoding(false).GetBytes(write.Text!));
                ReplaceAtomically(Path.Combine(folder, write.File), bytes);
                break;
            }

            case EditFileStep edit:
            {
                string path = Path.Combine(folder, edit.File);
                byte[] before = ReadExisting(path, step);
                int bom = before.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
                string text;
                try
                {
                    text = StrictUtf8.GetString(before, bom, before.Length - bom);
                }
                catch (DecoderFallbackException)
                {
                    throw new SnapException($"{step.Describe()}: '{edit.File}' is not valid UTF-8; editFile only edits UTF-8 text.");
                }

                int first = text.IndexOf(edit.Find, StringComparison.Ordinal);
                if (first < 0)
                {
                    throw new SnapException($"{step.Describe()}: the text to find is not in '{edit.File}'.");
                }

                if (text.IndexOf(edit.Find, first + 1, StringComparison.Ordinal) >= 0)
                {
                    throw new SnapException($"{step.Describe()}: the text to find occurs more than once in '{edit.File}'; make it longer.");
                }

                string after = string.Concat(text.AsSpan(0, first), edit.ReplaceWith, text.AsSpan(first + edit.Find.Length));
                ReplaceAtomically(path, [.. before.Take(bom), .. StrictUtf8.GetBytes(after)]);
                break;
            }

            case DeleteFileStep delete:
            {
                string path = Path.Combine(folder, delete.File);
                ReadExisting(path, step);
                File.Delete(path);
                break;
            }

            default:
                throw new ArgumentException($"{step.GetType().Name} is not a file step.", nameof(step));
        }
    }

    private static byte[] ReadExisting(string path, SnapStep step) =>
        File.Exists(path) ? File.ReadAllBytes(path) : throw new SnapException($"{step.Describe()}: '{path}' does not exist.");

    /// <summary>Writes a temporary file in the same folder and renames it over the target, as editors and agents save.</summary>
    private static void ReplaceAtomically(string target, byte[] bytes)
    {
        string temp = target + ".snap-tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, target, overwrite: true);
    }
}
