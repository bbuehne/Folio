using System.Runtime.InteropServices;
using System.Text;
using Folio.Core.Secrets;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Secrets;

/// <summary>
/// Secrets in the Keychain (ADR 0882), against a keychain file made for the test: the person's own keychain is never opened.
/// Never delete that file before the last call on a store: macOS then uses the person's own instead. Never lock it: macOS then asks for its
/// password on the screen. So what a refused write does is not covered either. What an app's own
/// part of the Keychain does (Mac Catalyst, iOS) needs a signed app and is not covered.
/// </summary>
public sealed class KeychainSecretStoreTests : IDisposable
{
    private const string MacOnly = "The Keychain is on macOS and iOS only.";

    private readonly TempDirectory _temp = new();
    private nint _keychain;

    public void Dispose()
    {
        if (_keychain != 0)
        {
            SecKeychainDelete(_keychain);
            CFRelease(_keychain);
        }

        _temp.Dispose();
    }

    private KeychainSecretStore Store(string service = "Folio test")
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), MacOnly);
        if (_keychain == 0)
        {
            // A keychain that is locked or gone makes a call fail then, instead of asking whoever sits at the Mac for a password nobody knows.
            Assert.Equal(0, SecKeychainSetUserInteractionAllowed(0));
            byte[] password = Encoding.UTF8.GetBytes(Guid.NewGuid().ToString());
            Assert.Equal(0, SecKeychainCreate(Encoding.UTF8.GetBytes(_temp.File("test.keychain-db") + "\0"), (uint)password.Length, password, 0, 0, out _keychain));
        }

        return new KeychainSecretStore(service, _keychain);
    }

    [Fact]
    public void A_secret_is_read_replaced_and_deleted()
    {
        KeychainSecretStore store = Store();
        Assert.Null(store.Read("eponine"));

        store.Write("eponine", "first"u8);
        Assert.Equal("first"u8.ToArray(), store.Read("eponine"));

        store.Write("eponine", "the second, longer"u8);
        Assert.Equal("the second, longer"u8.ToArray(), Store().Read("eponine"));

        store.Delete("eponine");
        Assert.Null(store.Read("eponine"));
        store.Delete("eponine"); // nothing there
    }

    [Fact]
    public void Any_bytes_come_back_as_they_were()
    {
        KeychainSecretStore store = Store();
        byte[] all = [.. Enumerable.Range(0, 1024).Select(i => (byte)i)];
        store.Write("all", all);
        Assert.Equal(all, store.Read("all"));
    }

    [Fact]
    public void Names_and_services_do_not_see_each_other()
    {
        KeychainSecretStore one = Store("Folio one");
        KeychainSecretStore two = Store("Folio two");
        one.Write("a", "1a"u8);
        one.Write("ä 😀", "1b"u8);
        two.Write("a", "2a"u8);
        one.Delete("a");

        Assert.Null(one.Read("a"));
        Assert.Equal("1b"u8.ToArray(), one.Read("ä 😀"));
        Assert.Equal("2a"u8.ToArray(), two.Read("a"));
    }

    [Fact]
    public void Writers_at_the_same_time_leave_one_whole_secret()
    {
        KeychainSecretStore store = Store();
        byte[][] secrets = [.. Enumerable.Range(0, 16).Select(i => Encoding.UTF8.GetBytes(new string((char)('a' + i), 50 + i)))];
        Parallel.ForEach(secrets, s => store.Write("shared", s));
        Assert.Contains(store.Read("shared"), secrets);
        store.Delete("shared");
        Assert.Null(store.Read("shared"));
    }

    [Fact]
    public void Elsewhere_it_cannot_be_made()
    {
        Assert.SkipWhen(KeychainSecretStore.IsSupported, "For systems without the Keychain.");
        Assert.Throws<PlatformNotSupportedException>(() => new KeychainSecretStore("Folio"));
    }

    private const string Security = "/System/Library/Frameworks/Security.framework/Security";

    [DllImport(Security)]
    private static extern int SecKeychainCreate(byte[] path, uint passwordLength, byte[] password, byte promptUser, nint access, out nint keychain);

    [DllImport(Security)]
    private static extern int SecKeychainDelete(nint keychain);

    [DllImport(Security)]
    private static extern int SecKeychainSetUserInteractionAllowed(byte allowed);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint value);
}
