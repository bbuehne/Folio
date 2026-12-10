using Folio.Core.Documents;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>The save path arms self-save suppression before the first byte is written (folio-e33.2, ADR 0341).</summary>
public sealed class DocumentFileSelfSaveTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Records what the file held when the save announced itself, and how the registration ended.</summary>
    private sealed class RecordingRegistry : ISelfSaveRegistry
    {
        private readonly SelfSaveSuppressor _inner;

        public RecordingRegistry()
        {
            _inner = new SelfSaveSuppressor(new FakeTimeProvider(), c => Completions.Add(c));
        }

        public List<(string Path, string Sha256, string? DiskHashAtRegistration)> Registrations { get; } = [];

        public List<SelfSaveCompletion> Completions { get; } = [];

        public SelfSaveRegistration Register(string path, string sha256)
        {
            string? onDisk = File.Exists(path) ? ContentHash.Compute(File.ReadAllBytes(path)) : null;
            Registrations.Add((path, sha256, onDisk));
            return _inner.Register(path, sha256);
        }
    }

    [Fact]
    public async Task Save_RegistersTheEncodedHash_BeforeWriting_AndMarksItWritten()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(TestFiles.Fixture("markdown", "kitchen-sink.md"));
        string original = ContentHash.Compute(await File.ReadAllBytesAsync(path, Ct));
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        TextDocument edited = doc.ApplyEdits([TextEdit.Insert(1, 1, "x")]);
        var registry = new RecordingRegistry();

        SaveResult saved = await DocumentFile.SaveAsync(edited, registry, Ct);

        (string registeredPath, string sha, string? atRegistration) = Assert.Single(registry.Registrations);
        Assert.Equal(path, registeredPath);
        Assert.Equal(saved.Disk.Sha256, sha);
        Assert.Equal(original, atRegistration); // Nothing of the new content was on disk yet.
        Assert.Equal(sha, ContentHash.Compute(await File.ReadAllBytesAsync(path, Ct)));
        SelfSaveCompletion completion = Assert.Single(registry.Completions);
        Assert.True(completion.Written);
        Assert.Equal(sha, completion.Sha256);
    }

    [Fact]
    public async Task Save_WithAndWithoutRegistry_WritesIdenticalBytes()
    {
        using var temp = new TempDirectory();
        string a = temp.CopyFixture(TestFiles.Fixture("encoding", "utf16le-bom-crlf.md"));
        string b = temp.File("copy.md");
        File.Copy(a, b);
        TextDocument docA = (await DocumentFile.LoadAsync(a, cancellationToken: Ct)).Document!;
        TextDocument docB = (await DocumentFile.LoadAsync(b, cancellationToken: Ct)).Document!;

        SaveResult withRegistry = await DocumentFile.SaveAsync(docA.ApplyEdits([TextEdit.Insert(1, 1, "é\r\n")]), new RecordingRegistry(), Ct);
        SaveResult without = await DocumentFile.SaveAsync(docB.ApplyEdits([TextEdit.Insert(1, 1, "é\r\n")]), Ct);

        Assert.Equal(await File.ReadAllBytesAsync(b, Ct), await File.ReadAllBytesAsync(a, Ct));
        Assert.Equal(without.Disk.Sha256, withRegistry.Disk.Sha256);
        Assert.Equal(without.Method, withRegistry.Method);
    }

    [Fact]
    public async Task FailedSave_EndsTheRegistrationAsNotWritten()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(TestFiles.Fixture("markdown", "kitchen-sink.md"));
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var registry = new RecordingRegistry();

        DocumentSaveException ex = await Assert.ThrowsAsync<DocumentSaveException>(
            () => DocumentFile.SaveAsync(doc.ApplyEdits([TextEdit.Insert(1, 1, "x")]), registry, Ct));

        Assert.Equal(SaveFailureReason.TargetReadOnly, ex.Reason);
        Assert.Single(registry.Registrations);
        Assert.False(Assert.Single(registry.Completions).Written);
    }

    [Fact]
    public async Task SaveAs_RegistersTheNewPath()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(TestFiles.Fixture("markdown", "kitchen-sink.md"));
        string target = temp.File("saved-as.md");
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        var registry = new RecordingRegistry();

        SaveResult saved = await DocumentFile.SaveAsAsync(doc, target, overwrite: false, registry, Ct);

        (string registeredPath, string sha, string? atRegistration) = Assert.Single(registry.Registrations);
        Assert.Equal(target, registeredPath);
        Assert.Equal(saved.Disk.Sha256, sha);
        Assert.Null(atRegistration);
        Assert.True(Assert.Single(registry.Completions).Written);
    }

    [Fact]
    public async Task CancelledBeforeWriting_RegistersNothing()
    {
        using var temp = new TempDirectory();
        string path = temp.CopyFixture(TestFiles.Fixture("markdown", "kitchen-sink.md"));
        TextDocument doc = (await DocumentFile.LoadAsync(path, cancellationToken: Ct)).Document!;
        EncodedDocument encoded = DocumentCodec.Encode(doc.ApplyEdits([TextEdit.Insert(1, 1, "x")]));
        var registry = new RecordingRegistry();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DocumentFile.WriteAsync(path, encoded, true, registry, cts.Token));
        Assert.Empty(registry.Registrations);
    }
}
