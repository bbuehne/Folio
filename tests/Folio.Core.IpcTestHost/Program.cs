using System.Collections.Concurrent;
using System.Diagnostics;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Latex;
using Folio.Core.Paths;

// Real-process participant for the single-instance tests (Folio.Core.Tests/Ipc/ProcessSingleInstanceTests).
//
// Usage: Folio.Core.IpcTestHost <dataDir> <targetPath> [--wait]
//
// Runs SingleInstance.StartAsync for the identity of <dataDir> and reports on stdout, one line each:
//   ROLE primary | ROLE secondary
//   primary:   OPEN <requestId> wait=<true|false> <targetPath>   for each request received
//              stdin "complete <requestId>" completes a wait; stdin "exit" or end of input shuts down.
//   secondary: forwards an open request for <targetPath> (with --wait if given), then
//              FORWARD <exitCode>, and exits with that code.

//
// Also the parent and the children for ExternalProcessRunnerTests:
//   run-child       runs this program as "linger-tree" through ExternalProcessRunner and passes its lines on
//   linger-tree     prints "PID <id>", starts "linger" and waits
//   linger          prints "PID <id>" and waits
//   run-two         as run-child, and once that runs also starts "linger-other", which has nothing to do with the runner
//   linger-other    prints "OTHER <id>" and waits
//   leave           starts "linger", prints its line and ends without it
//   tell <args>     prints "ARG <text>" for each argument, "INPUT <n>" (characters read until the end of input), and "ERR" on
//                   standard error, and exits with 7
// The waiting ones end by themselves after a minute, so a failing test leaves nothing behind.

if (args is ["run-child"])
{
    await ExternalProcessRunner.Instance.RunAsync(
        new ExternalProcessStart(Environment.ProcessPath!, ["linger-tree"], AppContext.BaseDirectory, new Dictionary<string, string>()),
        (line, _) => Console.Out.WriteLine(line),
        CancellationToken.None);
    return ExitCodes.Success;
}

if (args is ["run-two"])
{
    Process? other = null;
    await ExternalProcessRunner.Instance.RunAsync(
        new ExternalProcessStart(Environment.ProcessPath!, ["linger-tree"], AppContext.BaseDirectory, new Dictionary<string, string>()),
        (line, _) =>
        {
            Console.Out.WriteLine(line);
            other ??= Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["linger-other"]) { UseShellExecute = false });
        },
        CancellationToken.None);
    other?.Dispose();
    return ExitCodes.Success;
}

if (args is ["leave"])
{
    var info = new ProcessStartInfo(Environment.ProcessPath!, ["linger"])
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    using Process left = Process.Start(info)!;
    Console.Out.WriteLine(await left.StandardOutput.ReadLineAsync());
    return ExitCodes.Success;
}

if (args is ["tell", .. string[] told])
{
    // As Tectonic writes and the runner reads. On Windows the console's own code page is the default.
    Console.OutputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    foreach (string text in told)
    {
        Console.Out.WriteLine($"ARG {text}");
    }

    Console.Out.WriteLine($"INPUT {(await Console.In.ReadToEndAsync()).Length}");
    Console.Error.WriteLine("ERR");
    return 7;
}

if (args is ["linger-tree"] or ["linger"] or ["linger-other"])
{
    Console.Out.WriteLine($"{(args[0] == "linger-other" ? "OTHER" : "PID")} {Environment.ProcessId}");
    if (args[0] == "linger-tree")
    {
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["linger"]) { UseShellExecute = false });
    }

    await Task.Delay(TimeSpan.FromMinutes(1));
    return ExitCodes.Success;
}

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: Folio.Core.IpcTestHost <dataDir> <targetPath> [--wait]");
    return ExitCodes.UsageError;
}

string dataDir = args[0];
string target = args[1];
bool wait = args.Length > 2 && args[2] == "--wait";

var pending = new ConcurrentDictionary<string, WaitCompletion>();
// OPEN lines must come after the ROLE line, but a client can reach the server before StartAsync returns.
var roleAnnounced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(dataDir));

async Task OnOpen(OpenRequest request, CancellationToken cancellationToken)
{
    await roleAnnounced.Task.WaitAsync(cancellationToken);
    if (request.Completion is { } completion)
    {
        pending[request.RequestId] = completion;
    }

    Console.Out.WriteLine(
        $"OPEN {request.RequestId} wait={(request.Wait ? "true" : "false")} {string.Join('|', request.Targets.Select(t => t.Path))}");
}

var options = new SingleInstanceOptions { StartupTimeout = TimeSpan.FromSeconds(60) };
await using InstanceLaunch launch = await SingleInstance.StartAsync(identity, OnOpen, options, CancellationToken.None);

if (launch.IsPrimary)
{
    Console.Out.WriteLine("ROLE primary");
    roleAnnounced.SetResult();
    while (Console.In.ReadLine() is { } line && line != "exit")
    {
        if (line.StartsWith("complete ", StringComparison.Ordinal) && pending.TryRemove(line["complete ".Length..], out WaitCompletion? completion))
        {
            completion.Complete();
        }
    }

    return ExitCodes.Success;
}

Console.Out.WriteLine("ROLE secondary");
var launchOptions = new LaunchOptions(
    Environment.CurrentDirectory, [new OpenTarget(Path.GetFullPath(target), null)], newWindow: false, wait, dataDir);
int code = await launch.ForwardAsync(launchOptions, CancellationToken.None);
Console.Out.WriteLine($"FORWARD {code}");
return code;
