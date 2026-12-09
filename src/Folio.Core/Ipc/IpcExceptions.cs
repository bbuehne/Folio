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
