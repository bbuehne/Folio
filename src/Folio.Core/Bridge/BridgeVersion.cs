using Folio.Core.Bridge.Protocol;

namespace Folio.Core.Bridge;

/// <summary>Outcome of comparing the page's <c>bridge.hello</c> with the host (ARCHITECTURE 6.3).</summary>
public enum HandshakeOutcome
{
    /// <summary>Same protocol major version and same build.</summary>
    Compatible,

    /// <summary>Same major version, different build id: works, logged as a warning (stale cache or broken install).</summary>
    BuildMismatch,

    /// <summary>Different major version: the host answers <c>version_mismatch</c>; the page shows a fixed error view.</summary>
    MajorMismatch,
}

/// <summary>Protocol version negotiation.</summary>
public static class BridgeVersion
{
    /// <summary>The major version this build speaks.</summary>
    public const long Current = ProtocolConstants.ProtocolVersion;

    public static HandshakeOutcome Negotiate(HelloPayload hello, string hostBuildId)
    {
        ArgumentNullException.ThrowIfNull(hello);
        if (hello.ProtocolVersion != Current)
        {
            return HandshakeOutcome.MajorMismatch;
        }

        return string.Equals(hello.BuildId, hostBuildId, StringComparison.Ordinal)
            ? HandshakeOutcome.Compatible
            : HandshakeOutcome.BuildMismatch;
    }
}
