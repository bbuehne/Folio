using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Architecture.Tests;

/// <summary>
/// Source check for the sharing rule of SPEC 5.3 / 9.9 (ADR 0031, 0375, 0813 amendment, folio-kmr): code in <c>src/</c> reads a
/// file on a path only through <c>SharedFile</c> / <c>DocumentFolderFiles</c> (or an open that spells out
/// <c>FileShare.ReadWrite | FileShare.Delete</c>), so a read never makes an agent's write, rename-over or delete fail while it
/// runs. The convenience readers (<c>File.ReadAllBytes</c> and friends, <c>File.OpenRead</c>) open with <c>FileShare.Read</c>
/// and are refused everywhere; an open that names <c>FileShare.Read</c> or <c>FileShare.None</c>, or names no sharing at all
/// (the default refuses writers), is refused outside the files listed below.
/// </summary>
public class SharedReadRulesTests
{
    private static readonly Regex ConvenienceReaders = new(
        @"\bFile\s*\.\s*(ReadAll(Bytes|Text|Lines)(Async)?|ReadLines|ReadLinesAsync|OpenRead|OpenText)\s*\(", RegexOptions.CultureInvariant);

    private static readonly Regex RefusingShare = new(@"\bFileShare\s*\.\s*(Read|None)\b", RegexOptions.CultureInvariant);

    private static readonly Regex Opens = new(@"(\bnew\s+FileStream\s*\(|\bFile\s*\.\s*(OpenHandle|Open)\s*\()", RegexOptions.CultureInvariant);

    /// <summary>
    /// Files that may use a refusing share, each with the reason. All are Folio's own data or a file Folio is creating, never
    /// a user document being read.
    /// </summary>
    private static readonly Dictionary<string, string> RefusingShareAllowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["src/Folio.Core/IO/AtomicFile.cs"] = "creates a new app-data file exclusively (CreateNew, write)",
        ["src/Folio.Core/Logging/RollingFileLoggerProvider.cs"] = "Folio's own log file, created and written by Folio",
        ["src/Folio.Core/Workspace/WorkspaceFileOperations.cs"] = "creates a new file the user asked for (CreateNew, write); nothing is read",
        ["src/Folio.Setup/Payload.cs"] = "the installer's own payload files (write, and a guard on the installed copy)",
        ["src/Folio.Core/Latex/CacheFileLock.cs"] = "an exclusive lock file in Folio's Tectonic cache (install and build locks, ADR 0202); never a user file",
        ["src/Folio.Core/Ipc/PrimaryLockFile.cs"] = "the running Folio's exclusive lock file in its own State folder on macOS (ADR 0041 amendment); never a user file",
        ["src/Folio.Core/History/HistoryStoreLock.cs"] = "the history store's reader-writer lock file in Folio's History folder (ADR 0833 addendum); never a user file",
    };

    [Fact]
    public void No_convenience_reader_opens_a_path_in_src()
    {
        string[] offenders = SourceFiles()
            .SelectMany(f => ConvenienceReaders.Matches(f.Code).Select(m => $"{f.Relative}:{f.LineOf(m.Index)}: {m.Value.Trim()}"))
            .ToArray();

        Assert.True(offenders.Length == 0, "These read with FileShare.Read, which refuses an agent's write or delete during the read. "
            + "Use SharedFile.ReadAllBytes / ReadUpTo(Async) (or DocumentFolderFiles):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void No_open_refuses_writers_outside_the_listed_app_data_files()
    {
        List<string> offenders = [];
        foreach (SourceFile f in SourceFiles())
        {
            if (RefusingShareAllowed.ContainsKey(f.Relative))
            {
                continue;
            }

            foreach (Match m in RefusingShare.Matches(f.Code))
            {
                offenders.Add($"{f.Relative}:{f.LineOf(m.Index)}: {m.Value}");
            }

            foreach (Match m in Opens.Matches(f.Code))
            {
                int end = f.Code.IndexOf(';', m.Index);
                string statement = end < 0 ? f.Code[m.Index..] : f.Code[m.Index..end];
                if (!statement.Contains("FileShare", StringComparison.Ordinal) && !statement.Contains("Sharing", StringComparison.Ordinal)
                    && !Regex.IsMatch(statement, @"\bShare\s*="))
                {
                    offenders.Add($"{f.Relative}:{f.LineOf(m.Index)}: open without a sharing mode (the default refuses writers)");
                }
            }
        }

        Assert.True(offenders.Count == 0, "Open user files with SharedFile.Sharing (FileShare.ReadWrite | FileShare.Delete), or add an app-data file to "
            + "RefusingShareAllowed with its reason:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// folio-s67, folio-jj3 (ADR 0832): an awaited read keeps the file open until a thread-pool thread is free to run its
    /// completion, which under load held a document open for over a second and refused an agent's rename-over all that time.
    /// Reads open synchronously and run off the caller's thread instead (<c>SharedFile.ReadUpToAsync</c> on the pool,
    /// <c>DocumentFile.LoadAsync</c> on a thread of its own).
    /// Writes of files Folio creates may still be asynchronous (the Tectonic download).
    /// </summary>
    [Fact]
    public void No_file_is_read_through_an_asynchronous_handle_in_src()
    {
        List<string> offenders = [];
        foreach (SourceFile f in SourceFiles())
        {
            foreach (Match m in Regex.Matches(f.Code, @"\bRandomAccess\s*\.\s*ReadAsync\s*\(", RegexOptions.CultureInvariant))
            {
                offenders.Add($"{f.Relative}:{f.LineOf(m.Index)}: {m.Value.Trim()}");
            }

            foreach (Match m in Opens.Matches(f.Code))
            {
                int end = f.Code.IndexOf(';', m.Index);
                string statement = end < 0 ? f.Code[m.Index..] : f.Code[m.Index..end];
                bool asynchronous = Regex.IsMatch(statement, @"FileOptions\s*\.\s*Asynchronous|useAsync\s*:\s*true", RegexOptions.CultureInvariant);
                bool reads = Regex.IsMatch(statement, @"FileAccess\s*\.\s*Read\b(?!Write)", RegexOptions.CultureInvariant);
                if (asynchronous && reads)
                {
                    offenders.Add($"{f.Relative}:{f.LineOf(m.Index)}: asynchronous open for reading");
                }
            }
        }

        Assert.True(offenders.Count == 0, "Read synchronously off the caller's thread (Task.Run around open, read, close), as SharedFile.ReadUpToAsync "
            + "does: an asynchronous read holds the file open while its completion waits for the pool:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Every_allowed_file_exists_so_the_list_cannot_go_stale()
    {
        string root = ArchitectureRules.FindRepoRoot();
        foreach (string relative in RefusingShareAllowed.Keys)
        {
            Assert.True(File.Exists(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))), relative);
        }
    }

    private sealed record SourceFile(string Relative, string Code)
    {
        public int LineOf(int index) => Code.AsSpan(0, index).Count('\n') + 1;
    }

    private static IEnumerable<SourceFile> SourceFiles()
    {
        string root = ArchitectureRules.FindRepoRoot();
        string src = Path.Combine(root, "src");
        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal)
                || relative.Contains("/node_modules/", StringComparison.Ordinal) || relative.EndsWith(".g.cs", StringComparison.Ordinal))
            {
                continue;
            }

            yield return new SourceFile(relative, StripComments(File.ReadAllText(path)));
        }
    }

    /// <summary>Blanks comments (keeping newlines) so prose that names an API is not an offender.</summary>
    private static string StripComments(string code) =>
        Regex.Replace(code, @"//[^\n]*|/\*.*?\*/", m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline);
}
