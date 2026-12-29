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

    private const int NotFound = -25300;
    private const int Duplicate = -25299;
    private const int InvalidRecord = -67701;

    /// <summary>Runs the rule for a new try with these answers of the Keychain, in order. A call without an answer left fails the test.</summary>
    private static (int Status, string Calls) Save(int[] updates, int[] adds)
    {
        var update = new Queue<int>(updates);
        var add = new Queue<int>(adds);
        var calls = new StringBuilder();
        int status = KeychainSecretStore.Save(
            () =>
            {
                calls.Append('u');
                return update.Dequeue();
            },
            () =>
            {
                calls.Append('a');
                return add.Dequeue();
            },
            () => calls.Append('-'));
        return (status, calls.ToString());
    }

    [Fact]
    public void A_secret_is_replaced_or_else_added_in_one_try()
    {
        Assert.Equal((0, "u"), Save([0], []));
        Assert.Equal((0, "ua"), Save([NotFound], [0]));
    }

    [Fact]
    public void After_another_writer_was_in_between_it_starts_again_from_the_update()
    {
        Assert.Equal((0, "u-u"), Save([InvalidRecord, 0], []));
        Assert.Equal((0, "ua-u"), Save([NotFound, 0], [Duplicate]));
        Assert.Equal((0, "u-ua-ua"), Save([InvalidRecord, NotFound, NotFound], [Duplicate, 0]));
    }

    [Fact]
    public void It_gives_up_after_four_tries_with_the_last_status()
    {
        Assert.Equal((InvalidRecord, "u-u-u-u"), Save([.. Enumerable.Repeat(InvalidRecord, 4)], []));
        Assert.Equal((Duplicate, "ua-ua-ua-ua"), Save([.. Enumerable.Repeat(NotFound, 4)], [.. Enumerable.Repeat(Duplicate, 4)]));
        Assert.Equal((Duplicate, "u-u-u-ua"), Save([InvalidRecord, InvalidRecord, InvalidRecord, NotFound], [Duplicate]));
    }

    [Theory]
    [InlineData(-25308)] // macOS may not ask the person
    [InlineData(-25293)] // refused
    [InlineData(Duplicate)] // from an update
    public void Any_other_error_is_final(int error)
    {
        Assert.Equal((error, "u"), Save([error], []));
        if (error != Duplicate)
        {
            Assert.Equal((error, "ua"), Save([NotFound], [error]));
        }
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
