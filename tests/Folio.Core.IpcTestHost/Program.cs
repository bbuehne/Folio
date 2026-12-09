using System.Collections.Concurrent;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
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
