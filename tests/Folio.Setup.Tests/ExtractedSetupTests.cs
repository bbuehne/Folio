using System.Security.Cryptography;
using Xunit;

namespace Folio.Setup.Tests;

/// <summary>Writing the embedded installer to a private temp folder, verifying it, guarding it, and cleaning up.</summary>
public sealed class ExtractedSetupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("folio-setup-tests-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void The_payload_is_written_verified_and_removed_on_dispose()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(300_000);
        string folder;
        using (ExtractedSetup setup = ExtractedSetup.Extract(new BytesPayload(bytes), _root))
        {
            folder = setup.Folder;
            Assert.Equal(_root, Path.GetDirectoryName(folder));
            Assert.Equal("FolioApp-win-Setup.exe", Path.GetFileName(setup.Path));
            Assert.Equal(bytes.Length, setup.Length);
            Assert.Equal(bytes, File.ReadAllBytes(setup.Path)); // readers are allowed
        }

        Assert.False(Directory.Exists(folder));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void While_held_nobody_can_write_rename_or_delete_it()
    {
        using ExtractedSetup setup = ExtractedSetup.Extract(new BytesPayload([1, 2, 3]), _root);

        Assert.Throws<IOException>(() => new FileStream(setup.Path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite).Dispose());
        Assert.Throws<IOException>(() => File.Move(setup.Path, setup.Path + ".moved"));
        Assert.Throws<IOException>(() => File.Delete(setup.Path));
        Assert.True(File.Exists(setup.Path));
    }

    [Fact]
    public void A_damaged_payload_is_refused_and_nothing_is_left()
    {
        var damaged = new BytesPayload([1, 2, 3], expectedSha256: Convert.ToHexStringLower(SHA256.HashData(new byte[] { 1, 2, 4 })));

        PayloadException ex = Assert.Throws<PayloadException>(() => ExtractedSetup.Extract(damaged, _root));
        Assert.Contains("damaged", ex.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void A_build_without_payload_says_so_and_writes_nothing()
    {
        PayloadException ex = Assert.Throws<PayloadException>(() => ExtractedSetup.Extract(new BytesPayload(null), _root));
        Assert.Contains("does not contain the Folio installer", ex.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void The_hash_comparison_ignores_letter_case()
    {
        byte[] bytes = [9, 8, 7];
        var upper = new BytesPayload(bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        using ExtractedSetup setup = ExtractedSetup.Extract(upper, _root);
        Assert.True(File.Exists(setup.Path));
    }

    [Fact]
    public void Dispose_twice_is_harmless()
    {
        ExtractedSetup setup = ExtractedSetup.Extract(new BytesPayload([1]), _root);
        setup.Dispose();
        setup.Dispose();
        Assert.True(setup.Removed);
    }

    [Fact]
    public void The_default_temp_folder_is_a_new_one_under_the_users_temp()
    {
        using ExtractedSetup setup = ExtractedSetup.Extract(new BytesPayload([1]));
        Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), setup.Folder, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("Folio-Setup-", Path.GetFileName(setup.Folder), StringComparison.Ordinal);
    }

    [Fact]
    public void The_embedded_payload_of_a_development_build_is_absent()
    {
        // Only Pack-Folio.ps1 embeds Velopack's Setup; the tests run against a build without it.
        var embedded = new EmbeddedPayload();
        Assert.Null(embedded.ExpectedSha256);
        Assert.Null(embedded.Open());
    }
}

/// <summary>A payload from bytes; the expected hash defaults to the real one.</summary>
internal sealed class BytesPayload(byte[]? bytes, string? expectedSha256 = null) : IPayloadSource
{
    public Stream? Open() => bytes is null ? null : new MemoryStream(bytes, writable: false);

    public string? ExpectedSha256 { get; } = expectedSha256 ?? (bytes is null ? null : Convert.ToHexStringLower(SHA256.HashData(bytes)));
}
