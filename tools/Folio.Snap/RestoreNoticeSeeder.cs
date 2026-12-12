using System.Text;
using System.Text.Json.Nodes;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;

namespace Folio.Snap;

/// <summary>
/// Writes the previous session of a <see cref="SnapRestoreNotice"/> shot into its data directory, through Core's own
/// <see cref="SessionStore"/> (the real file formats), then damages it the way a crash or a cleanup would, so that
/// Folio's restore has something to tell the user: a file that is gone, a hot-exit buffer that cannot be read, a file
/// that changed while Folio was closed. Nothing outside <c>dataDirectory</c> and <c>workFolder</c> is touched, and
/// fixtures are only read (each input is copied into <c>workFolder</c> first).
/// </summary>
internal static class RestoreNoticeSeeder
{
    private const string UnsavedLine = "A line typed before Folio closed.\n";

    /// <exception cref="SnapException">The seed could not be written.</exception>
    public static async Task SeedAsync(SnapShot shot, string dataDirectory, string workFolder, CancellationToken cancellationToken)
    {
        SnapRestoreNotice notice = shot.RestoreNotice!;
        Directory.CreateDirectory(workFolder);
        AppPaths paths = AppPaths.FromEnvironment(dataDirectory);

        var tabs = new List<TabSnapshot>();
        var missingPaths = new List<string>();
        var lostTabIds = new List<string>();
        var changedPaths = new List<string>();

        foreach (string name in notice.MissingFiles)
        {
            // A real file for the session to remember (its disk state), removed again before Folio starts.
            string path = Path.Combine(workFolder, name);
            await File.WriteAllTextAsync(path, "# Written only so the session could remember this file.\n", cancellationToken).ConfigureAwait(false);
            tabs.Add(new TabSnapshot(NewTabId(tabs.Count), await LoadAsync(path, shot, cancellationToken).ConfigureAwait(false), false) { Path = path });
            missingPaths.Add(path);
        }

        foreach (SnapInput input in notice.LostBuffers)
        {
            string path = Materialize(input, workFolder);
            TextDocument edited = Edit(await LoadAsync(path, shot, cancellationToken).ConfigureAwait(false));
            string id = NewTabId(tabs.Count);
            tabs.Add(new TabSnapshot(id, edited, true) { Path = path });
            lostTabIds.Add(id);
        }

        foreach (SnapInput input in notice.ChangedFiles)
        {
            string path = Materialize(input, workFolder);
            TextDocument edited = Edit(await LoadAsync(path, shot, cancellationToken).ConfigureAwait(false));
            tabs.Add(new TabSnapshot(NewTabId(tabs.Count), edited, true) { Path = path });
            changedPaths.Add(path);
        }

        var snapshot = new SessionSnapshot([new WindowSnapshot(null, tabs, 0)]);
        using (var store = new SessionStore(paths))
        {
            // ExitAsync writes the session and every buffer now, like a quit with hot exit on.
            await store.ExitAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }

        DamageBuffers(paths, lostTabIds);
        foreach (string path in changedPaths)
        {
            await File.AppendAllTextAsync(path, "\nAdded by another program while Folio was closed.\n", cancellationToken).ConfigureAwait(false);
        }

        foreach (string path in missingPaths)
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Leaves <paramref name="dataDirectory"/> as a crashed run would (ADR 0800): a session whose tabs hold unsaved changes in
    /// intact hot-exit buffers, the run marker of a process that never exited, and a crash report written after it started.
    /// All through Core's own types, so the formats are the real ones.
    /// </summary>
    /// <exception cref="SnapException">The seed could not be written.</exception>
    public static async Task SeedCrashedRunAsync(SnapShot shot, string dataDirectory, string workFolder, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(workFolder);
        AppPaths paths = AppPaths.FromEnvironment(dataDirectory);
        var tabs = new List<TabSnapshot>();
        foreach (SnapInput input in shot.CrashedRunUnsaved!)
        {
            string path = Materialize(input, workFolder);
            tabs.Add(new TabSnapshot(NewTabId(tabs.Count), Edit(await LoadAsync(path, shot, cancellationToken).ConfigureAwait(false)), true) { Path = path });
        }

        using (var store = new SessionStore(paths))
        {
            await store.ExitAsync(new SessionSnapshot([new WindowSnapshot(null, tabs, 0)]), cancellationToken).ConfigureAwait(false);
        }

        DateTimeOffset started = DateTimeOffset.Now.AddMinutes(-20);
        new Folio.Core.Diagnostics.RunMarker(paths).Begin(4242, "snap", started); // never ended: the next start finds it
        if (Folio.Core.Diagnostics.CrashReport.Write(paths.CrashDirectory, new Folio.Core.Diagnostics.CrashReportInfo(
                "AppDomain.UnhandledException", new InvalidOperationException("A crash seeded by Folio.Snap."), true, "snap", started, DateTimeOffset.Now,
                null, "Written", [])) is null)
        {
            throw new SnapException($"shot '{shot.Name}': the seeded crash report could not be written.");
        }
    }

    private static string NewTabId(int index) => (index + 1).ToString("x32", System.Globalization.CultureInfo.InvariantCulture);

    private static string Materialize(SnapInput input, string workFolder)
    {
        string target = Path.Combine(workFolder, input.FileName);
        if (input.SourcePath is { } source)
        {
            File.Copy(source, target);
            File.SetAttributes(target, FileAttributes.Normal);
        }
        else
        {
            File.WriteAllBytes(target, input.Bytes!);
        }

        return target;
    }

    private static async Task<TextDocument> LoadAsync(string path, SnapShot shot, CancellationToken cancellationToken)
    {
        DocumentLoadResult result = await DocumentFile.LoadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);
        return result.Document ?? throw new SnapException($"shot '{shot.Name}': '{path}' cannot be used for the session seed ({result.Status}).");
    }

    private static TextDocument Edit(TextDocument document) => document.ApplyEdits([TextEdit.Insert(1, 1, UnsavedLine)]);

    /// <summary>Flips the last byte of each listed tab's buffer file: the checksum no longer matches, which Folio reports as
    /// unreadable (the same damage a torn write leaves).</summary>
    private static void DamageBuffers(AppPaths paths, IReadOnlyList<string> tabIds)
    {
        if (tabIds.Count == 0)
        {
            return;
        }

        JsonObject session = JsonNode.Parse(File.ReadAllText(paths.SessionFile, Encoding.UTF8))!.AsObject();
        foreach (JsonNode? window in session["windows"]!.AsArray())
        {
            foreach (JsonNode? tab in window!["tabs"]!.AsArray())
            {
                if (tab!["id"]?.GetValue<string>() is { } id && tabIds.Contains(id, StringComparer.Ordinal))
                {
                    string file = Path.Combine(paths.HotExitDirectory, tab["buffer"]!["file"]!.GetValue<string>());
                    byte[] bytes = File.ReadAllBytes(file);
                    bytes[^1] ^= 0xFF;
                    File.WriteAllBytes(file, bytes);
                }
            }
        }
    }
}
