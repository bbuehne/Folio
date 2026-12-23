using System.Security.Cryptography;
using Folio.Core.Secrets;

namespace Folio.App.Wpf.Services;

/// <summary>Secrets that Windows encrypts for the current account (DPAPI, ADR 0882).</summary>
internal static class ProtectedSecrets
{
    // Not a secret: it keeps data of another program, or of a later format, from being taken for one of these.
    private static readonly byte[] Purpose = "Folio.Secret.v1"u8.ToArray();

    public static ISecretStore In(string folder) => new FileSecretStore(
        folder,
        plain => ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser),
        encrypted => ProtectedData.Unprotect(encrypted, Purpose, DataProtectionScope.CurrentUser));
}
