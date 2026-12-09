using System.Text;
using Folio.Core.Text;
using Xunit;

namespace Folio.Core.Tests;

public class ContentHashTests
{
    private const string EmptySha256 = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string AbcSha256 = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    [Fact]
    public void Compute_EmptyInput_ReturnsKnownEmptyDigest()
    {
        Assert.Equal(EmptySha256, ContentHash.Compute(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void Compute_KnownVector_MatchesFips180Digest()
    {
        Assert.Equal(AbcSha256, ContentHash.Compute("abc"u8));
    }

    [Fact]
    public void Compute_IsLowercaseHexOf64Characters()
    {
        string hash = ContentHash.Compute("Folio"u8);

        Assert.Equal(64, hash.Length);
        Assert.Equal(hash.ToLowerInvariant(), hash);
        Assert.All(hash, c => Assert.True(Uri.IsHexDigit(c)));
    }

    [Fact]
    public void Compute_SingleByteDifference_ChangesHash()
    {
        Assert.NotEqual(ContentHash.Compute("line\n"u8), ContentHash.Compute("line\r\n"u8));
    }

    [Fact]
    public async Task ComputeAsync_EmptyStream_ReturnsKnownEmptyDigest()
    {
        using var stream = new MemoryStream();

        Assert.Equal(EmptySha256, await ContentHash.ComputeAsync(stream, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ComputeAsync_MatchesSpanOverload()
    {
        byte[] data = Encoding.UTF8.GetBytes(new string('x', 100_000));
        using var stream = new MemoryStream(data);

        string streamed = await ContentHash.ComputeAsync(stream, TestContext.Current.CancellationToken);

        Assert.Equal(ContentHash.Compute(data), streamed);
    }

    [Fact]
    public async Task ComputeAsync_NullStream_Throws()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => ContentHash.ComputeAsync(null!, TestContext.Current.CancellationToken));
    }
}
