using System.Runtime.InteropServices;
using System.Text;

namespace Folio.Cli.TestEditor;

/// <summary>
/// Stands in for Folio.exe: records its raw command line (FOLIO_TEST_EDITOR_LOG), writes a marker to stdout and stderr,
/// and with <c>--wait &lt;file&gt;</c> writes a commit message into the file the way an editor would. Exits with
/// FOLIO_TEST_EDITOR_EXIT (default 0).
/// </summary>
internal static partial class Program
{
    public const string Message = "Commit from the test editor";

    public static int Main(string[] args)
    {
        string? log = Environment.GetEnvironmentVariable("FOLIO_TEST_EDITOR_LOG");
        if (!string.IsNullOrEmpty(log))
        {
            File.WriteAllText(log, Marshal.PtrToStringUni(GetCommandLineW()) ?? string.Empty, new UTF8Encoding(false));
        }

        Console.Out.WriteLine("test-editor stdout");
        Console.Error.WriteLine("test-editor stderr");

        if (args.Length == 2 && args[0] == "--wait")
        {
            File.WriteAllText(args[1], Message + "\n", new UTF8Encoding(false));
        }

        return int.TryParse(Environment.GetEnvironmentVariable("FOLIO_TEST_EDITOR_EXIT"), out int code) ? code : 0;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCommandLineW();
}
