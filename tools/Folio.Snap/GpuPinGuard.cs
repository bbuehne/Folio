using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Folio.GpuPin;

// Shared by source: this one file is compiled into Folio.Snap and linked into Folio.UiTests and Folio.App.Wpf.Tests
// (the same pattern as WindowSizing.cs), so the three places that start a real WebView2 on this machine ask one guard.
// ADR 0852. Read-only: it never writes the registry.

/// <summary>What the guard looks at: the machine facts, gathered by <see cref="GpuPinGuard.ReadMachine"/> or faked in tests.</summary>
/// <param name="IsCi">Running on CI (CI or GITHUB_ACTIONS set).</param>
/// <param name="SkipOverride">FOLIO_SKIP_GPU_PIN_CHECK=1.</param>
/// <param name="RuntimeFolderNames">Names of the folders under EdgeWebView\Application (only the ones that parse as versions matter).</param>
/// <param name="RuntimeRoot">The Application folder, used to build the path the message tells the person to add.</param>
/// <param name="Preferences">HKCU\Software\Microsoft\DirectX\UserGpuPreferences: value name to string data.</param>
internal sealed record GpuPinInputs(
    bool IsCi,
    bool SkipOverride,
    IReadOnlyList<string> RuntimeFolderNames,
    string RuntimeRoot,
    IReadOnlyDictionary<string, string> Preferences);

/// <summary>The verdict. <see cref="Message"/> is set when the run is refused (and may carry a note when allowed).</summary>
internal sealed record GpuPinDecision(bool Allowed, string? Message);

/// <summary>
/// The owner pins msedgewebview2.exe to the integrated GPU in Windows Graphics settings; the entry is per runtime version
/// folder, and WebView2 auto-updates into a new folder, so the pin silently lapses (folio-wax; the discrete AMD driver
/// blue-screened this machine three times with msedgewebview2 running on it). Local runs that start a real WebView2
/// refuse to start when that has happened.
/// </summary>
internal static class GpuPinGuard
{
    public const string SkipVariable = "FOLIO_SKIP_GPU_PIN_CHECK";

    internal const string PreferencesKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    internal const string DefaultRuntimeRoot = @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application";

    private const string ExeName = "msedgewebview2.exe";

    /// <summary>The pure decision (no I/O).</summary>
    public static GpuPinDecision Evaluate(GpuPinInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);

        if (inputs.IsCi || inputs.SkipOverride)
        {
            return new GpuPinDecision(true, null);
        }

        List<PinEntry> entries = inputs.Preferences
            .Where(p => p.Key.EndsWith(ExeName, StringComparison.OrdinalIgnoreCase))
            .Select(p => PinEntry.From(p.Key, p.Value))
            .ToList();
        if (entries.Count == 0)
        {
            return new GpuPinDecision(true, null); // a machine without the mitigation: nothing to check
        }

        Version? newest = inputs.RuntimeFolderNames
            .Select(n => Version.TryParse(n, out Version? v) ? v : null)
            .OfType<Version>()
            .DefaultIfEmpty()
            .Max();
        if (newest is null)
        {
            return new GpuPinDecision(true, null); // no versioned runtime folder to compare with (a fixed-version runtime)
        }

        string newestPath = Path.Combine(inputs.RuntimeRoot, newest.ToString(), ExeName);
        List<PinEntry> forNewest = entries.Where(e => e.Version == newest).ToList();
        List<PinEntry> older = entries.Where(e => e.Version != newest).OrderByDescending(e => e.Version).ToList();
        string howToFix =
            $"Fix: Settings > System > Display > Graphics > Add desktop app > {newestPath} > Options > the same GPU as the existing entry. " +
            $"({SkipVariable}=1 skips this check.)";

        if (forNewest.Count == 0)
        {
            string had = older[0].Version is { } oldVersion ? $"version {oldVersion}" : $"'{older[0].Path}'";
            return new GpuPinDecision(false,
                $"The newest installed WebView2 runtime ({newest}) has no integrated-GPU preference, but {had} had one. " +
                "WebView2 updated and the pin lapsed; running WebView2 on the discrete GPU blue-screened this machine. " +
                howToFix);
        }

        PinEntry current = forNewest[0];
        PinEntry? reference = older.FirstOrDefault();
        if (reference is not null && !string.Equals(current.Adapter, reference.Adapter, StringComparison.OrdinalIgnoreCase))
        {
            return new GpuPinDecision(false,
                $"The GPU preference for WebView2 runtime {newest} (SpecificAdapter={current.Adapter ?? "none"}) differs from the one for " +
                $"{reference.Version?.ToString() ?? reference.Path} (SpecificAdapter={reference.Adapter ?? "none"}). It looks like the wrong GPU was chosen. " +
                howToFix);
        }

        return new GpuPinDecision(true, null);
    }

    /// <summary>Gathers the real machine facts: environment, runtime folders and the registry (opened read-only).</summary>
    public static GpuPinInputs ReadMachine()
    {
        string root = DefaultRuntimeRoot;
        string[] folders = Directory.Exists(root)
            ? Directory.GetDirectories(root).Select(d => Path.GetFileName(d)).ToArray()
            : [];

        var preferences = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(PreferencesKey, writable: false))
        {
            if (key is not null)
            {
                foreach (string name in key.GetValueNames())
                {
                    if (key.GetValue(name) is string data)
                    {
                        preferences[name] = data;
                    }
                }
            }
        }

        return new GpuPinInputs(
            IsCi: IsSet("CI") || IsSet("GITHUB_ACTIONS"),
            SkipOverride: Environment.GetEnvironmentVariable(SkipVariable) == "1",
            RuntimeFolderNames: folders,
            RuntimeRoot: root,
            Preferences: preferences);
    }

    /// <summary>The verdict for this machine right now.</summary>
    public static GpuPinDecision CheckThisMachine() => Evaluate(ReadMachine());

    /// <summary>Throws with the guard's message when this machine must not run WebView2 now (test fixtures: the run stops, it is not skipped).</summary>
    public static void ThrowIfRefused()
    {
        GpuPinDecision decision = CheckThisMachine();
        if (!decision.Allowed)
        {
            throw new InvalidOperationException("Integrated-GPU pin check failed (folio-wax, ADR 0852). " + decision.Message);
        }
    }

    private static bool IsSet(string name) => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name));

    private sealed record PinEntry(string Path, Version? Version, string? Adapter)
    {
        public static PinEntry From(string path, string data)
        {
            string? folder = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path));
            Version? version = folder is not null && Version.TryParse(folder, out Version? v) ? v : null;
            string? adapter = data.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(part => part.Split('=', 2))
                .Where(kv => kv.Length == 2 && kv[0].Equals("SpecificAdapter", StringComparison.OrdinalIgnoreCase))
                .Select(kv => kv[1])
                .FirstOrDefault();
            return new PinEntry(path, version, adapter);
        }
    }
}
