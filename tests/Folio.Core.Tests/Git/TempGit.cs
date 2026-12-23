using Xunit;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Folio.Core.Git;

namespace Folio.Core.Tests.Git;

/// <summary>
/// A throwaway folder for repositories made with the real git, which reads no configuration but the one of the test: the user's and the
/// computer's are switched off by environment variables and never written.
/// </summary>
internal sealed class TempGit : IDisposable
{
    public TempGit()
    {
        Root = Path.Join(RealTempPath, "folio-git-tests-" + Guid.NewGuid().ToString("N"));
        Repo = Path.Join(Root, "repo");
        Home = Path.Join(Root, "home");
        Directory.CreateDirectory(Repo);
        Directory.CreateDirectory(Home);
    }

    /// <summary>The temporary folder as git names it: on a Mac <c>/var</c> is a link to <c>/private/var</c>.</summary>
    public static string RealTempPath { get; } =
        OperatingSystem.IsMacOS() && Path.GetTempPath().StartsWith("/var/", StringComparison.Ordinal) ? "/private" + Path.GetTempPath() : Path.GetTempPath();

    public string Root { get; }

    public string Repo { get; }

    /// <summary>An empty home folder: git's and, through <see cref="Options"/>, Folio's.</summary>
    public string Home { get; }

    public GitReaderOptions Options => new() { UserExcludesFile = () => null };

    public string P(string relative) => Path.GetFullPath(Path.Join(Repo, relative));

    public string Write(string relative, string text) => Write(relative, new UTF8Encoding(false).GetBytes(text));

    public string Write(string relative, byte[] bytes)
    {
        string path = P(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public GitReader Reader(GitReaderOptions? options = null) =>
        new(GitRepository.Find(Repo) ?? throw new InvalidOperationException("No repository was found."), options ?? Options);

    public void Init(params string[] options) => Git(["init", "-q", "-b", "main", .. options, "."]);

    public void Commit(string message = "commit")
    {
        Git("add", "-A");
        Git("commit", "-q", "--allow-empty", "-m", message);
    }

    /// <summary>Every index entry looks older than the index, as after a moment's rest: the state in which size and time are enough.</summary>
    public void Settle()
    {
        foreach (string file in Directory.EnumerateFiles(Repo, "*", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}.git", StringComparison.Ordinal)))
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-5));
        }

        Git("update-index", "-q", "--refresh");
    }

    public string Git(params string[] args) => GitIn(Repo, args);

    public string GitIn(string folder, params string[] args)
    {
        (int code, string output, string error) = Run(folder, args);
        return code == 0 ? output : throw new InvalidOperationException($"git {string.Join(' ', args)}: {code} {error}");
    }

    public (int ExitCode, string Output, string Error) Run(string folder, params string[] args)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = folder,
            RedirectStandardInput = true, // its own, closed below: one shared with the test runner can hold git up
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string key in start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            start.Environment.Remove(key);
        }

        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Join(Home, "no-such-config");
        start.Environment["GIT_CEILING_DIRECTORIES"] = Root;
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["HOME"] = Home;
        start.Environment["XDG_CONFIG_HOME"] = Home;
        string[] fixedOptions =
        [
            "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "-c", "gc.auto=0", "-c", "maintenance.auto=false",
            "-c", "protocol.file.allow=always", "-c", "core.longpaths=true",
        ];
        foreach (string arg in fixedOptions.Concat(args))
        {
            start.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Task<string> error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("git did not end.");
        }

        Task.WaitAll([output, error], TestContext.Current.CancellationToken);
        return (process.ExitCode, output.Result, error.Result);
    }

    /// <summary>Every file and folder below a folder with its time and content.</summary>
    public static string Fingerprint(string folder)
    {
        var lines = new StringBuilder();
        foreach (FileSystemInfo info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).OrderBy(i => i.FullName, StringComparer.Ordinal))
        {
            info.Refresh(); // the listing of the folder above can hold older times than the file system has
            lines.Append(info.FullName).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('|').Append(info.CreationTimeUtc.Ticks);
            if (info is FileInfo file)
            {
                lines.Append('|').Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName))));
            }

            lines.Append('\n');
        }

        return lines.ToString();
    }

    public void Dispose()
    {
        // Git makes its object files read-only.
        foreach (string file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }
}
