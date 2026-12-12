using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Pages the .NET and WPF framework images into memory off the UI thread, once, after startup (folio-8gx.11, ADR 0816).
/// <para>
/// Framework assemblies are ReadyToRun images that Windows maps and reads in page by page on first touch. Where they are
/// not in memory yet (a cold boot, a fresh CI runner on a slow disk) each WPF code path used for the first time, such as
/// the first layout of the Find in Files panel, takes hard page faults on the UI thread, each a synchronous disk read:
/// 273 ms of kernel waits with 17 ms of CPU on a GitHub runner. On a warm machine the same pages are in memory and cost
/// nothing.
/// </para>
/// <para>
/// This reads one byte of every readable page of the framework images loaded in the process, on a background-mode thread
/// (low CPU, I/O and memory priority). The faults, and the disk reads, then happen on that thread; the pages join the
/// process's working set as shared image pages (no private memory), and if Windows trims them later they stay in its
/// standby cache, where a touch is a soft fault. <c>PrefetchVirtualMemory</c> was tried first and measured not to help
/// for image mappings: touching the images after it still took as many hard faults (ADR 0816).
/// </para>
/// </summary>
internal static partial class FrameworkImageWarmup
{
    /// <summary>Upper bound on the image bytes touched in one run.</summary>
    public const long MaxBytes = 128L * 1024 * 1024;

    private const int PageSize = 4096;

    /// <summary>
    /// The WPF assemblies the shell uses, loaded first so they are warmed even if no window used them yet (the app's windows
    /// use all of them by the time this runs; a test process may not have).
    /// </summary>
    private static readonly string[] ShellAssemblies =
        ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml", "PresentationFramework.Fluent"];

    /// <summary>What one run did.</summary>
    /// <param name="Modules">Images warmed, largest first.</param>
    /// <param name="Bytes">Readable image bytes touched.</param>
    /// <param name="Elapsed">Time the run took.</param>
    public sealed record Result(IReadOnlyList<string> Modules, long Bytes, TimeSpan Elapsed);

    /// <summary>Starts a run on a thread of its own. Never faults.</summary>
    public static Task<Result> StartAsync() =>
        Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    /// <summary>Runs on the calling thread, which must not be the UI thread (its point is to take the page faults elsewhere).</summary>
    public static Result Run()
    {
        long start = Stopwatch.GetTimestamp();
        List<(string Name, nint Base, long Size)> modules;
        try
        {
            foreach (string name in ShellAssemblies)
            {
                try
                {
                    Assembly.Load(name);
                }
                catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
                {
                    // Not in this runtime: nothing to warm for it.
                }
            }

            modules = FrameworkModules();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return new Result([], 0, Stopwatch.GetElapsedTime(start));
        }

        bool background = SetThreadPriority(GetCurrentThread(), ThreadModeBackgroundBegin);
        long bytes = 0;
        int sink = 0;
        try
        {
            foreach ((_, nint imageBase, long imageSize) in modules)
            {
                foreach ((nint regionBase, long regionSize) in ReadableRegions(imageBase, imageSize))
                {
                    for (long offset = 0; offset < regionSize; offset += PageSize)
                    {
                        sink += Marshal.ReadByte(regionBase + (nint)offset);
                    }

                    bytes += regionSize;
                }
            }
        }
        finally
        {
            if (background) SetThreadPriority(GetCurrentThread(), ThreadModeBackgroundEnd);
        }

        GC.KeepAlive(sink);
        return new Result(modules.ConvertAll(m => m.Name), bytes, Stopwatch.GetElapsedTime(start));
    }

    /// <summary>
    /// The images loaded in this process from the .NET and WPF framework folders (the app folder when self-contained),
    /// largest first, up to <see cref="MaxBytes"/> in total. Framework images are never unloaded, so their ranges stay valid.
    /// </summary>
    internal static List<(string Name, nint Base, long Size)> FrameworkModules()
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Type anchor in new[] { typeof(object), typeof(System.Windows.Window) })
        {
            if (Path.GetDirectoryName(anchor.Assembly.Location) is { Length: > 0 } folder) folders.Add(folder);
        }

        var found = new List<(string Name, nint Base, long Size)>();
        using Process self = Process.GetCurrentProcess();
        foreach (ProcessModule module in self.Modules)
        {
            using (module)
            {
                if (module.FileName is { } file && Path.GetDirectoryName(file) is { } folder && folders.Contains(folder))
                {
                    found.Add((module.ModuleName, module.BaseAddress, module.ModuleMemorySize));
                }
            }
        }

        found.Sort((a, b) => b.Size.CompareTo(a.Size));
        long total = 0;
        return found.TakeWhile(m => (total += m.Size) <= MaxBytes).ToList();
    }

    /// <summary>
    /// The committed, readable regions of an image. An image's range can hold pages that must not be touched (reading every
    /// page of the whole range hit an access violation), so only these are read.
    /// </summary>
    internal static List<(nint Base, long Size)> ReadableRegions(nint imageBase, long imageSize)
    {
        var regions = new List<(nint Base, long Size)>();
        long end = imageBase + imageSize;
        for (long at = imageBase; at < end;)
        {
            if (VirtualQuery((nint)at, out MemoryBasicInformation info, (nuint)Marshal.SizeOf<MemoryBasicInformation>()) == 0) break;
            long regionEnd = Math.Min(end, (long)info.BaseAddress + (long)info.RegionSize);
            if (regionEnd <= at) break;
            if (info.State == MemCommit && info.Protect != 0 && (info.Protect & (PageNoAccess | PageGuard)) == 0)
            {
                regions.Add(((nint)at, regionEnd - at));
            }

            at = regionEnd;
        }

        return regions;
    }

    private const int ThreadModeBackgroundBegin = 0x00010000;
    private const int ThreadModeBackgroundEnd = 0x00020000;
    private const uint MemCommit = 0x1000;
    private const uint PageNoAccess = 0x01;
    private const uint PageGuard = 0x100;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nuint VirtualQuery(nint address, out MemoryBasicInformation buffer, nuint length);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadPriority(nint thread, int priority);
}
