using System.Diagnostics;
using Xunit;

namespace Folio.Core.Tests;

/// <summary>A folder entry that leads to another folder and that every user may make: a junction on Windows, a symbolic link elsewhere.</summary>
internal static class FolderLink
{
    /// <summary>Makes <paramref name="link"/> lead to <paramref name="target"/>. <c>Directory.Delete(link)</c> removes the link only.</summary>
    public static void Create(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        // mklink /J needs no elevation, unlike symbolic links.
        using Process mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
    }
}
