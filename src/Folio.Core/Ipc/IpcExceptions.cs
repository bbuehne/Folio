namespace Folio.Core.Ipc;

/// <summary>Base type for single-instance IPC failures.</summary>
public class IpcException : Exception
{
    public IpcException()
    {
    }

    public IpcException(string message)
        : base(message)
    {
    }

    public IpcException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>The peer sent bytes that violate the protocol. <see cref="Code"/> is one of
/// <see cref="IpcProtocol.ErrorCodes"/>.</summary>
public sealed class IpcProtocolException : IpcException
{
    public IpcProtocolException()
        : this(IpcProtocol.ErrorCodes.Malformed, "Malformed message.")
    {
    }

    public IpcProtocolException(string message)
        : this(IpcProtocol.ErrorCodes.Malformed, message)
    {
    }

    public IpcProtocolException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = IpcProtocol.ErrorCodes.Malformed;
    }

    public IpcProtocolException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public IpcProtocolException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>The other side answered with an <c>error</c> message.</summary>
public sealed class IpcRemoteErrorException : IpcException
{
    public IpcRemoteErrorException()
        : this(IpcProtocol.ErrorCodes.Rejected, "The peer reported an error.")
    {
    }

    public IpcRemoteErrorException(string message)
        : this(IpcProtocol.ErrorCodes.Rejected, message)
    {
    }

    public IpcRemoteErrorException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = IpcProtocol.ErrorCodes.Rejected;
    }

    public IpcRemoteErrorException(string code, string message)
        : base($"{code}: {message}")
    {
        Code = code;
        RemoteMessage = message;
    }

    /// <summary>One of <see cref="IpcProtocol.ErrorCodes"/> (or a code from a newer peer).</summary>
    public string Code { get; }

    /// <summary>The peer's human-readable message.</summary>
    public string? RemoteMessage { get; }
}

/// <summary>The pipe closed or broke before the expected message arrived.</summary>
public sealed class IpcConnectionLostException : IpcException
{
    public IpcConnectionLostException()
        : base("The connection to the other Folio process was lost.")
    {
    }

    public IpcConnectionLostException(string message)
        : base(message)
    {
    }

    public IpcConnectionLostException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The mandatory integrity label of a Folio pipe is wrong or could not be handled (folio-sp0, ADR 0041): an elevated
/// client found a pipe without a High No-Write-Up label (or could not read it), or an elevated server could not create
/// its pipe with that label. Derives from <see cref="UnauthorizedAccessException"/> so every existing fail-closed path
/// for a foreign pipe applies; <see cref="SingleInstance"/> turns it into <see cref="InstanceUnavailableException"/>
/// at once (exit 3, logged by the shell).
/// </summary>
public sealed class PipeIntegrityException : UnauthorizedAccessException
{
    public PipeIntegrityException()
        : base("The Folio pipe's integrity label is not acceptable; the pipe was not used.")
    {
    }

    public PipeIntegrityException(string message)
        : base(message)
    {
    }

    public PipeIntegrityException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Neither becoming the primary nor connecting to it succeeded before the deadline.</summary>
public sealed class InstanceUnavailableException : IpcException
{
    public InstanceUnavailableException()
        : base("No Folio instance could be reached or started.")
    {
    }

    public InstanceUnavailableException(string message)
        : base(message)
    {
    }

    public InstanceUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
