using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Folio.Core.IO;
using Folio.Core.Paths;

namespace Folio.Core.Diagnostics;

/// <summary>Everything a crash report holds (ADR 0800). Never document text.</summary>
/// <param name="Kind">Which handler saw it, for example <c>AppDomain.UnhandledException</c>.</param>
/// <param name="Exception">The exception, or null when the runtime handed over a non-exception object.</param>
/// <param name="IsTerminating">True when the process is about to end.</param>
/// <param name="Version">Folio's informational version.</param>
/// <param name="StartedAt">When this process started.</param>
/// <param name="Now">When the crash was handled.</param>
/// <param name="WebView2Version">The WebView2 Runtime version in use, or null when no WebView2 environment was created yet.</param>
/// <param name="SessionFlush">One line on what the crash flush of unsaved buffers did.</param>
/// <param name="RecentLogLines">The last lines this process logged (the same text the log file has).</param>
public sealed record CrashReportInfo(
    string Kind,
    Exception? Exception,
    bool IsTerminating,
    string Version,
    DateTimeOffset StartedAt,
    DateTimeOffset Now,
    string? WebView2Version,
    string SessionFlush,
    IReadOnlyList<string> RecentLogLines)
{
    /// <summary>What the runtime handed over when it was not an <see cref="System.Exception"/>.</summary>
    public string? NonExceptionObject { get; init; }
}

/// <summary>
/// Writes a crash report to <c>%LOCALAPPDATA%\Folio\Crash</c> (ADR 0800): a small UTF-8 text file with the exception
/// (type, message, stack, every inner exception), Folio's version, the Windows build, the .NET runtime, the WebView2
/// Runtime version, what the crash flush did, and the last log lines. Privacy: it contains nothing the log does not
/// already contain (no document text; exception messages can name a file, as in the log). Only the newest
/// <see cref="MaxReports"/> reports are kept.
/// </summary>
public static class CrashReport
{
    /// <summary>File name pattern of crash reports.</summary>
    public const string FilePattern = "crash-*.txt";

    /// <summary>How many reports are kept.</summary>
    public const int MaxReports = 10;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Formats the report text.</summary>
    public static string Format(CrashReportInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var text = new StringBuilder(4096);
        text.Append("Folio crash report").Append("\r\n");
        text.Append("==================").Append("\r\n");
        Line(text, "When", info.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture));
        Line(text, "Handler", info.Kind);
        Line(text, "Terminating", info.IsTerminating ? "yes" : "no (Folio kept running)");
        Line(text, "Folio", info.Version);
        Line(text, "Process", $"pid {Environment.ProcessId}, {RuntimeInformation.ProcessArchitecture}, started {info.StartedAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}, up {(info.Now - info.StartedAt).ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture)}");
        Line(text, "Windows", $"{RuntimeInformation.OSDescription} ({Environment.OSVersion.Version}, {RuntimeInformation.OSArchitecture})");
        Line(text, ".NET", RuntimeInformation.FrameworkDescription);
        Line(text, "WebView2", info.WebView2Version ?? "not started");
        Line(text, "Unsaved buffers", info.SessionFlush);
        text.Append("\r\n").Append("Exception").Append("\r\n").Append("---------").Append("\r\n");
        if (info.Exception is { } ex)
        {
            // ToString covers type, message, stack and every inner exception (all of an AggregateException's).
            text.Append(ex.ToString().ReplaceLineEndings("\r\n")).Append("\r\n");
        }
        else
        {
            text.Append("(not an exception) ").Append(info.NonExceptionObject ?? "null").Append("\r\n");
        }

        text.Append("\r\n").Append("Recent log lines").Append("\r\n").Append("----------------").Append("\r\n");
        if (info.RecentLogLines.Count == 0)
        {
            text.Append("(none)").Append("\r\n");
        }

        foreach (string line in info.RecentLogLines)
        {
            text.Append(line.ReplaceLineEndings("\r\n")).Append("\r\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// Writes the report atomically to <paramref name="crashDirectory"/> and prunes old reports. Returns the path, or null
    /// when it could not be written (the caller has already logged the exception). Never throws.
    /// </summary>
    public static string? Write(string crashDirectory, CrashReportInfo info)
    {
        try
        {
            Directory.CreateDirectory(crashDirectory);
            string stem = $"crash-{info.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}-p{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}";
            string path = Path.Combine(crashDirectory, stem + ".txt");
            for (int i = 1; File.Exists(path) && i < 100; i++)
            {
                path = Path.Combine(crashDirectory, $"{stem}-{i.ToString(CultureInfo.InvariantCulture)}.txt");
            }

            AtomicFile.WriteAllBytes(path, Utf8NoBom.GetBytes(Format(info)));
            Prune(crashDirectory, path);
            return path;
        }
        catch (Exception)
        {
            // The crash path never throws; a report that cannot be written leaves the log entry as the record.
            return null;
        }
    }

    private static void Prune(string crashDirectory, string keep)
    {
        try
        {
            foreach (FileInfo old in new DirectoryInfo(crashDirectory)
                .EnumerateFiles(FilePattern)
                .Where(f => !string.Equals(f.FullName, keep, PathIdentity.Comparison))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.Ordinal)
                .Skip(MaxReports - 1))
            {
                AtomicFile.TryDelete(old.FullName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    private static void Line(StringBuilder text, string label, string value) =>
        text.Append(label.PadRight(16)).Append(": ").Append(value).Append("\r\n");
}
