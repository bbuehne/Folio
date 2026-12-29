using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Folio.Core.Secrets;

/// <summary>
/// Secrets in the Keychain of macOS and iOS (ADR 0882), as generic passwords of one service: a data folder of its own gets a service of
/// its own, so a test run never sees the person's. They are not synchronized to other devices.
/// </summary>
/// <remarks>
/// In a Mac Catalyst or iOS app the system uses the app's own part of the Keychain. In a plain macOS process it uses the login keychain, where
/// macOS asks the person before a program other than the one that wrote a secret may read it.
/// </remarks>
public sealed partial class KeychainSecretStore : ISecretStore
{
    // Security/SecBase.h
    private const int Success = 0;
    private const int DuplicateItem = -25299;
    private const int ItemNotFound = -25300;
    private const int InvalidRecord = -67701; // errSecInvalidRecord

    private const int Tries = 4;
    private static readonly TimeSpan PauseBetweenTries = TimeSpan.FromMilliseconds(20);

    // One change at a time in this process, also with several stores: see Save.
    private static readonly Lock Changing = new();

    private const uint Utf8 = 0x08000100; // kCFStringEncodingUTF8

    private readonly string _service;
    private readonly nint _keychain;

    /// <param name="service">The name of the service, which the Keychain Access app shows, for example "Folio".</param>
    /// <exception cref="PlatformNotSupportedException">Not macOS or iOS.</exception>
    public KeychainSecretStore(string service)
        : this(service, 0)
    {
    }

    /// <summary>With a keychain file of its own instead of the person's, for tests on macOS.</summary>
    internal KeychainSecretStore(string service, nint keychain)
    {
        ArgumentException.ThrowIfNullOrEmpty(service);
        if (!IsSupported)
        {
            throw new PlatformNotSupportedException("The Keychain is on macOS and iOS only.");
        }

        _service = service;
        _keychain = keychain;
    }

    /// <summary>True on macOS, also for a Mac Catalyst app, and on iOS.</summary>
    public static bool IsSupported => OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS();

    public byte[]? Read(string name)
    {
        using var query = new Query();
        AddItem(query, name);
        query.Add("kSecReturnData", Constant.True);
        query.Add("kSecMatchLimit", Constant.Security("kSecMatchLimitOne"));
        if (SecItemCopyMatching(query.Handle, out nint data) != Success || data == 0)
        {
            return null;
        }

        try
        {
            byte[] secret = new byte[CFDataGetLength(data)];
            Marshal.Copy(CFDataGetBytePtr(data), secret, 0, secret.Length);
            return secret;
        }
        finally
        {
            CFRelease(data);
        }
    }

    public void Write(string name, ReadOnlySpan<byte> secret)
    {
        // Pinned and not copied, so that this copy can be cleared.
        byte[] plain = GC.AllocateUninitializedArray<byte>(Math.Max(1, secret.Length), pinned: true);
        secret.CopyTo(plain);
        nint data = 0;
        try
        {
            data = CFDataCreateWithBytesNoCopy(0, Marshal.UnsafeAddrOfPinnedArrayElement(plain, 0), secret.Length, Constant.NoDeallocator);
            int status;
            lock (Changing)
            {
                status = Save(() => Update(name, data), () => Add(name, data), () => Thread.Sleep(PauseBetweenTries));
            }

            if (status != Success)
            {
                throw new IOException($"The secret could not be kept (Keychain error {status}).");
            }
        }
        finally
        {
            if (data != 0)
            {
                CFRelease(data);
            }

            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public void Delete(string name)
    {
        using var query = new Query();
        AddItem(query, name);
        int status;
        lock (Changing)
        {
            status = SecItemDelete(query.Handle);
        }

        if (status is not (Success or ItemNotFound))
        {
            throw new IOException($"The secret could not be deleted (Keychain error {status}).");
        }
    }

    /// <summary>Replaces the secret or adds it, and gives the last status.</summary>
    /// <remarks>
    /// In a keychain file macOS finds an entry and changes it in two steps. When another writer replaces the entry in between, the update
    /// fails with <see cref="InvalidRecord"/>, or finds nothing and the add after it finds a duplicate. Inside this process
    /// <see cref="Changing"/> prevents that. Another process can still do it, so those two cases start again from the update, a fixed number of
    /// times; every other error is final. Whether this is enough between two processes that share a keychain file is not known: in a small trial
    /// the second one's updates mostly failed with <see cref="DuplicateItem"/>, which is not tried again.
    /// </remarks>
    internal static int Save(Func<int> update, Func<int> add, Action pause)
    {
        for (int tried = 1; ; tried++)
        {
            int status = update();
            bool collided = status == InvalidRecord;
            if (status == ItemNotFound)
            {
                status = add();
                collided = status == DuplicateItem;
            }

            if (!collided || tried == Tries)
            {
                return status;
            }

            pause();
        }
    }

    private int Update(string name, nint data)
    {
        using var query = new Query();
        AddItem(query, name);
        using var change = new Query();
        change.Add("kSecValueData", data);
        return SecItemUpdate(query.Handle, change.Handle);
    }

    private int Add(string name, nint data)
    {
        using var item = new Query();
        AddNames(item, name);
        item.Add("kSecValueData", data);
        // Without effect in the login keychain of a plain macOS process, which is readable while it is unlocked.
        item.Add("kSecAttrAccessible", Constant.Security("kSecAttrAccessibleWhenUnlockedThisDeviceOnly"));
        if (_keychain != 0)
        {
            item.Add("kSecUseKeychain", _keychain);
        }

        return SecItemAdd(item.Handle, 0);
    }

    private void AddItem(Query query, string name)
    {
        AddNames(query, name);
        if (_keychain != 0)
        {
            nint list = CFArrayCreateMutable(0, 1, Constant.CoreFoundation("kCFTypeArrayCallBacks"));
            CFArrayAppendValue(list, _keychain);
            query.AddOwned("kSecMatchSearchList", list);
        }
    }

    private void AddNames(Query query, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        query.Add("kSecClass", Constant.Security("kSecClassGenericPassword"));
        query.AddOwned("kSecAttrService", CFStringCreateWithCString(0, _service, Utf8));
        query.AddOwned("kSecAttrAccount", CFStringCreateWithCString(0, name, Utf8));
    }

    /// <summary>A dictionary for a Keychain call. It keeps its values alive.</summary>
    private sealed class Query : IDisposable
    {
        public nint Handle { get; private set; } = CFDictionaryCreateMutable(
            0, 0, Constant.CoreFoundation("kCFTypeDictionaryKeyCallBacks"), Constant.CoreFoundation("kCFTypeDictionaryValueCallBacks"));

        public void Add(string key, nint value) => CFDictionarySetValue(Handle, Constant.Security(key), value);

        /// <summary>Adds a value this process created, and gives up its own hold on it.</summary>
        public void AddOwned(string key, nint value)
        {
            if (value == 0)
            {
                throw new IOException("The Keychain call could not be made.");
            }

            Add(key, value);
            CFRelease(value);
        }

        public void Dispose()
        {
            if (Handle != 0)
            {
                CFRelease(Handle);
                Handle = 0;
            }
        }
    }

    /// <summary>The constants of the two frameworks, which are variables in them.</summary>
    private static class Constant
    {
        private static readonly nint SecurityLibrary = NativeLibrary.Load(SecurityPath);
        private static readonly nint CoreFoundationLibrary = NativeLibrary.Load(CoreFoundationPath);

        public static nint True { get; } = Marshal.ReadIntPtr(CoreFoundation("kCFBooleanTrue"));

        public static nint NoDeallocator { get; } = Marshal.ReadIntPtr(CoreFoundation("kCFAllocatorNull"));

        public static nint Security(string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(SecurityLibrary, name));

        /// <summary>The address of the variable: the callback tables are passed by it.</summary>
        public static nint CoreFoundation(string name) => NativeLibrary.GetExport(CoreFoundationLibrary, name);
    }

    private const string SecurityPath = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationPath = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [LibraryImport(SecurityPath)]
    private static partial int SecItemCopyMatching(nint query, out nint result);

    [LibraryImport(SecurityPath)]
    private static partial int SecItemAdd(nint attributes, nint result);

    [LibraryImport(SecurityPath)]
    private static partial int SecItemUpdate(nint query, nint attributesToUpdate);

    [LibraryImport(SecurityPath)]
    private static partial int SecItemDelete(nint query);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keyCallBacks, nint valueCallBacks);

    [LibraryImport(CoreFoundationPath)]
    private static partial void CFDictionarySetValue(nint dictionary, nint key, nint value);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFArrayCreateMutable(nint allocator, nint capacity, nint callBacks);

    [LibraryImport(CoreFoundationPath)]
    private static partial void CFArrayAppendValue(nint array, nint value);

    [LibraryImport(CoreFoundationPath, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFDataCreateWithBytesNoCopy(nint allocator, nint bytes, nint length, nint deallocator);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFDataGetLength(nint data);

    [LibraryImport(CoreFoundationPath)]
    private static partial nint CFDataGetBytePtr(nint data);

    [LibraryImport(CoreFoundationPath)]
    private static partial void CFRelease(nint value);
}
