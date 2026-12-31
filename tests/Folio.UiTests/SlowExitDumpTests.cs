using System.Diagnostics;
using System.Text;
using Xunit;

namespace Folio.UiTests;

/// <summary>The memory snapshot of a Folio that closes slowly (folio-pvb0), taken here of another program.</summary>
public sealed class SlowExitDumpTests
{
    [Fact]
    public void A_snapshot_of_a_running_process_is_written()
    {
        using var workspace = new TestWorkspace();
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/k") { RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true })!;
        try
        {
            string result = AppExit.SaveDump(process, Path.Combine(workspace.Root, "dumps"));

            Assert.StartsWith("snapshot: ", result, StringComparison.Ordinal);
            using FileStream file = File.OpenRead(result["snapshot: ".Length..]);
            byte[] signature = new byte[4];
            file.ReadExactly(signature);
            Assert.Equal("MDMP", Encoding.ASCII.GetString(signature));
        }
        finally
        {
            process.Kill();
        }
    }
}
