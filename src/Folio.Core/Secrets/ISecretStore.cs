namespace Folio.Core.Secrets;

/// <summary>
/// Keeps small secrets, such as a key, where only the current user can read them (ADR 0882). On Windows a file encrypted for the
/// account; the Keychain on macOS and iOS. A secret is never written to the settings, a log, a message or a crash report.
/// </summary>
public interface ISecretStore
{
    /// <summary>The secret, or null when there is none or it cannot be read (for example copied from another account).</summary>
    byte[]? Read(string name);

    /// <summary>Replaces the secret.</summary>
    /// <exception cref="IOException">It could not be kept; the one before is unchanged.</exception>
    void Write(string name, ReadOnlySpan<byte> secret);

    /// <summary>Deletes the secret. Nothing happens when there is none.</summary>
    /// <exception cref="IOException">It is still there.</exception>
    void Delete(string name);
}
