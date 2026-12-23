using Folio.Core.CommandLine;
using Folio.Core.Ipc;

namespace Folio.Core.OpenRequests;

/// <summary>
/// <c>folio --ask-open</c> (ADR 0881): reads one request line, asks the running Folio, writes one answer line. Never starts Folio, and
/// always ends within a few seconds, so that a caller is not left waiting.
/// </summary>
public static class AskOpenCommand
{
    /// <summary>How long the caller has to write its line.</summary>
    public static readonly TimeSpan InputTimeout = TimeSpan.FromSeconds(2);

    /// <summary>How long finding and asking the running Folio may take together.</summary>
    public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(2);

    // A listening pipe accepts at once; this only bridges the moment between two of its connections.
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromMilliseconds(700);

    /// <summary>Runs the command and returns the exit code.</summary>
    public static async Task<int> RunAsync(Stream input, Stream output, string pipeName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        byte[]? line = await ReadLineAsync(input, cancellationToken).ConfigureAwait(false);
        ProjectFileRequest? request = line is null ? null : OpenFileRequestFormat.TryParse(line);
        OpenFileRefusal? refusal = request is null
            ? OpenFileRefusal.Invalid
            : await AskAsync(request, pipeName, cancellationToken).ConfigureAwait(false);

        await output.WriteAsync((byte[])[.. OpenFileRequestFormat.WriteAnswer(refusal), (byte)'\n'], cancellationToken).ConfigureAwait(false);
        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        return refusal switch
        {
            null => ExitCodes.Success,
            OpenFileRefusal.Invalid => ExitCodes.UsageError,
            OpenFileRefusal.NotRunning => ExitCodes.InstanceUnavailable,
            OpenFileRefusal.Off => ExitCodes.RequestRejected,
            _ => ExitCodes.Busy,
        };
    }

    private static async Task<OpenFileRefusal?> AskAsync(ProjectFileRequest request, string pipeName, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(AnswerTimeout);
        try
        {
            InstanceClient client = await InstanceClient.ConnectAsync(pipeName, ConnectTimeout, AnswerTimeout, limit.Token).ConfigureAwait(false);
            await using (client.ConfigureAwait(false))
            {
                if (!client.ServerCapabilities.Contains(OpenRequestProtocol.Capability))
                {
                    return OpenFileRefusal.Off;
                }

                IpcMessage reply = await client.RequestAsync(
                    OpenRequestProtocol.AskOpen,
                    new OpenRequestPayload { Client = request.Client, Project = request.ProjectPath, Path = request.RelativePath, Line = request.Line },
                    IpcJsonContext.Default.OpenRequestPayload,
                    OpenRequestProtocol.Answered,
                    AnswerTimeout,
                    limit.Token).ConfigureAwait(false);
                string? code = IpcChannel.ParsePayload(reply, IpcJsonContext.Default.OpenRequestAnswerPayload).Code;

                // A code of a newer Folio that this program does not know is still a refusal.
                return code is null ? null : OpenFileRequestFormat.RefusalOf(code) ?? OpenFileRefusal.Off;
            }
        }
        catch (Exception ex) when (ex is TimeoutException or IpcException or UnauthorizedAccessException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return OpenFileRefusal.NotRunning;
        }
    }

    // The first line without its line break; null when it is too long or does not arrive in time. The end of the input ends it too.
    private static async Task<byte[]?> ReadLineAsync(Stream input, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[OpenFileRequestFormat.MaxLineBytes + 2];
        int length = 0;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task timeout = Task.Delay(InputTimeout, limit.Token);
        try
        {
            while (length < buffer.Length)
            {
                // A console or pipe read may not listen to a token, so the time limit does not rely on it.
                Task<int> read = input.ReadAsync(buffer.AsMemory(length), limit.Token).AsTask();
                if (await Task.WhenAny(read, timeout).ConfigureAwait(false) != read)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return null;
                }

                int count = await read.ConfigureAwait(false);
                int end = buffer.AsSpan(length, count).IndexOf((byte)'\n');
                if (end >= 0 || count == 0)
                {
                    length += Math.Max(end, 0);
                    if (length > 0 && buffer[length - 1] == '\r')
                    {
                        length--;
                    }

                    return buffer[..length];
                }

                length += count;
            }

            return null;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            await limit.CancelAsync().ConfigureAwait(false);
        }
    }
}
