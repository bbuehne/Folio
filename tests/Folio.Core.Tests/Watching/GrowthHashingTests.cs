using System.Text;
using Folio.Core.Changes;
using Folio.Core.Documents;
using Folio.Core.Tests.Documents;
using Folio.Core.Text;
using Folio.Core.Watching;
using Xunit;

namespace Folio.Core.Tests.Watching;

/// <summary>
/// folio-a0n.5 (ADR 0846 addendum): a growing file is hashed only in its added bytes, and only after its first bytes were compared
/// byte for byte with the bytes the kept SHA-256 state consumed. Every event's hash must be the SHA-256 of exactly its bytes, and
/// anything but a growth (an edit in the old part, a truncation, a rotation, a self-save) must be hashed whole again. Counts are
/// bytes fed to SHA-256 (<see cref="ChangeMonitorEngine.HashedBytes"/>), never time.
/// </summary>
public sealed class GrowthHashingTests
{
    private const int LineBytes = 48;

    [Fact]
    public void A_growing_file_hashes_only_the_added_bytes_and_every_event_is_the_hash_of_exactly_its_bytes()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 2000); // 96 000 bytes
        string path = h.OpenWatched("app.log", text);
        Assert.Equal(text.Length, h.Engine.HashedBytes); // The first read is hashed whole.
        TextDocument shown = Decode(path, text);

        long expected = text.Length;
        for (int i = 0; i < 50; i++)
        {
            string previousHash = EngineHarness.Hash(text);
            int previousLength = text.Length;
            string added = Lines(2000 + (i * 20), 20);
            FileChange change = Write(h, path, text += added);

            Assert.Equal(FileChangeKind.Changed, change.Kind);
            Assert.Equal(EngineHarness.Hash(text), change.Content!.Sha256);
            Assert.Equal(previousHash, change.PreviousSha256);
            Assert.Equal(new ContentPrefix(previousLength, previousHash), change.Content.Prefix);

            // The first growth is hashed whole (nothing kept from a read that was not a growth); later ones only in their tail.
            expected += i == 0 ? text.Length : added.Length;
            Assert.Equal(expected, h.Engine.HashedBytes);

            // The reload path takes the monitor's prefix hash: the append is found without hashing the old part again.
            DiskContent content = DiskContent.Decode(path, change.Content, shown);
            Assert.NotNull(content.Append);
            Assert.Equal(text, content.Document!.Text);
            shown = content.Document;
        }

        // 240 000 bytes hashed for 50 writes growing 96 000 bytes to 144 000: every byte at most twice in all. Before folio-a0n.5
        // the monitor hashed the whole file on every write and the append check hashed the old part again: 96 000 for the first
        // read plus 6 024 000 + 6 024 000 - 48 000 (prefixes), about 12.1 MB.
        Assert.Equal(96_000 + 48_000 + 96_000, h.Engine.HashedBytes);
        Assert.True(h.Engine.HashedBytes <= 2L * text.Length);
        Assert.Equal(text.Length, h.Engine.RetainedHashBytes);
    }

    [Fact]
    public void An_edit_in_the_old_part_with_growth_is_hashed_whole_reported_with_its_true_hash_and_is_not_an_append()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 200);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(200, 5));
        FileChange grown = Write(h, path, text += Lines(205, 5)); // Now only tails are hashed.
        TextDocument shown = Decode(path, text);
        string knownHash = grown.Content!.Sha256;
        int knownLength = text.Length;

        long hashed = h.Engine.HashedBytes;
        string edited = text[..100] + "X" + text[101..] + Lines(300, 5); // One byte in the middle, plus growth.
        FileChange change = Write(h, path, edited);

        Assert.Equal(EngineHarness.Hash(edited), change.Content!.Sha256);
        Assert.Equal(hashed + edited.Length, h.Engine.HashedBytes);
        Assert.Equal(knownLength, change.Content.Prefix!.Length);
        Assert.Equal(ContentHash.Compute(Encoding.UTF8.GetBytes(edited[..knownLength])), change.Content.Prefix.Sha256);
        Assert.NotEqual(knownHash, change.Content.Prefix.Sha256);
        DiskContent content = DiskContent.Decode(path, change.Content, shown);
        Assert.Null(content.Append);
        Assert.Equal(edited, content.Document!.Text);
        Assert.Equal(0, h.Engine.RetainedHashBytes); // Not a growth: nothing kept.

        // A same-length rewrite is hashed whole too.
        string same = "Y" + edited[1..];
        hashed = h.Engine.HashedBytes;
        Assert.Equal(EngineHarness.Hash(same), Write(h, path, same).Content!.Sha256);
        Assert.Equal(hashed + same.Length, h.Engine.HashedBytes);

        // Growth resumes: one whole pass, then tails again.
        hashed = h.Engine.HashedBytes;
        string more = Lines(400, 3);
        Assert.Equal(EngineHarness.Hash(same + more), Write(h, path, same += more).Content!.Sha256);
        Assert.Equal(hashed + same.Length, h.Engine.HashedBytes);
        hashed = h.Engine.HashedBytes;
        Assert.Equal(EngineHarness.Hash(same + more), Write(h, path, same += more).Content!.Sha256);
        Assert.Equal(hashed + more.Length, h.Engine.HashedBytes);
    }

    [Fact]
    public void A_middle_edit_to_a_byte_the_kept_state_covers_is_caught_even_far_from_the_end()
    {
        // The comparison covers every old byte, not a window before the old end.
        using var h = new EngineHarness();
        string text = Lines(0, 1000);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(1000, 1));
        Write(h, path, text += Lines(1001, 1));

        char[] chars = text.ToCharArray();
        chars[5] = chars[5] == '0' ? '1' : '0';
        string edited = new string(chars) + Lines(1002, 1);
        Assert.Equal(EngineHarness.Hash(edited), Write(h, path, edited).Content!.Sha256);
    }

    [Fact]
    public void Truncation_and_rotation_are_hashed_whole_and_drop_the_kept_bytes()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 100);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(100, 10));
        Assert.Equal(text.Length, h.Engine.RetainedHashBytes);

        long hashed = h.Engine.HashedBytes;
        string truncated = text[..(LineBytes * 3)];
        Assert.Equal(EngineHarness.Hash(truncated), Write(h, path, truncated).Content!.Sha256);
        Assert.Equal(hashed + truncated.Length, h.Engine.HashedBytes);
        Assert.Equal(0, h.Engine.RetainedHashBytes);

        // Log rotation: the file is renamed away and a new one takes its name (within the delete-confirm window: one Changed).
        Write(h, path, truncated += Lines(500, 2)); // growth again
        string rotated = EngineHarness.P("app.log.1");
        h.Fs.Rename(path, rotated);
        h.Watchers.Renamed(path, rotated);
        string fresh = Lines(900, 1);
        h.Fs.Write(path, fresh);
        h.Watchers.Created(path);
        h.RunMs(500);
        FileChange change = Assert.Single(h.FileChanges);
        h.Events.Clear();
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash(fresh), change.Content!.Sha256);
        Assert.Equal(0, h.Engine.RetainedHashBytes);

        // A longer content whose first bytes differ from the kept ones: hashed whole again.
        string longer = Lines(901, 50);
        hashed = h.Engine.HashedBytes;
        Assert.Equal(EngineHarness.Hash(longer), Write(h, path, longer).Content!.Sha256);
        Assert.Equal(hashed + longer.Length, h.Engine.HashedBytes);
    }

    [Fact]
    public void Self_saves_interleaved_with_growth_are_classified_on_exact_hashes()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 100);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(100, 2));
        Write(h, path, text += Lines(102, 2));

        // Folio saves the file with a line added at the end (a growth): recognised as its own save, nothing reported.
        string mine = text + "saved by Folio\n";
        long hashed = h.Engine.HashedBytes;
        SelfSave(h, path, mine);
        Assert.Empty(h.Events);
        Assert.Equal(hashed + "saved by Folio\n".Length, h.Engine.HashedBytes);

        // An agent appends after it: reported against Folio's save, with the true hash.
        string after = mine + Lines(200, 1);
        FileChange change = Write(h, path, after);
        Assert.Equal(EngineHarness.Hash(mine), change.PreviousSha256);
        Assert.Equal(EngineHarness.Hash(after), change.Content!.Sha256);

        // Folio saves a shorter text (the user deleted lines): its own save, nothing reported, nothing kept.
        string shorter = after[..(LineBytes * 10)];
        SelfSave(h, path, shorter);
        Assert.Empty(h.Events);
        Assert.Equal(0, h.Engine.RetainedHashBytes);

        // And growth after that is reported correctly.
        string grown = shorter + Lines(300, 2);
        change = Write(h, path, grown);
        Assert.Equal(EngineHarness.Hash(shorter), change.PreviousSha256);
        Assert.Equal(EngineHarness.Hash(grown), change.Content!.Sha256);
    }

    [Fact]
    public void A_file_unreadable_in_the_middle_of_growth_is_reported_and_later_growth_still_hashes_only_new_bytes()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 100);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(100, 2));
        int lastHashedLength = text.Length;
        long hashed = h.Engine.HashedBytes;

        h.Fs.Write(path, text += Lines(102, 2));
        h.Fs.LockFor(path, 1000);
        h.Watchers.Changed(path);
        h.RunFor(TimeSpan.FromSeconds(10));
        FileChange unreadable = Assert.Single(h.FileChanges);
        h.Events.Clear();
        Assert.Equal(FileChangeKind.Unreadable, unreadable.Kind);
        Assert.Equal(hashed, h.Engine.HashedBytes); // Failed reads hash nothing.

        // It becomes readable having grown further: one event with the true hash, and only the bytes after the last hashed read
        // were hashed.
        h.Fs.Write(path, text += Lines(104, 2)); // A write clears the fake lock.
        h.Watchers.Changed(path);
        h.RunFor(TimeSpan.FromSeconds(5));
        FileChange change = Assert.Single(h.FileChanges);
        h.Events.Clear();
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        Assert.Equal(EngineHarness.Hash(text), change.Content!.Sha256);
        Assert.Equal(hashed + (text.Length - lastHashedLength), h.Engine.HashedBytes);
    }

    [Fact]
    public void A_read_that_raced_a_write_is_not_hashed()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 100);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(100, 1));
        long hashed = h.Engine.HashedBytes;
        int before = text.Length;

        string final = text + Lines(101, 1) + Lines(102, 1);
        bool raced = false;
        h.Fs.AfterRead = p =>
        {
            if (!raced)
            {
                raced = true;
                h.Fs.Write(p, final); // The writer is mid-way: the first read is torn and looked at again.
            }
        };
        FileChange change = Write(h, path, text + Lines(101, 1));
        Assert.True(raced);
        Assert.Equal(EngineHarness.Hash(final), change.Content!.Sha256);
        Assert.Equal(hashed + (final.Length - before), h.Engine.HashedBytes);
    }

    [Fact]
    public void Kept_bytes_are_released_once_the_file_stops_growing_and_the_next_change_is_hashed_whole()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 100);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(100, 1));
        Assert.Equal(text.Length, h.Engine.RetainedHashBytes);

        h.RunFor(h.Options.GrowthHashRetention + h.Options.LocalPollInterval);
        Assert.Equal(0, h.Engine.RetainedHashBytes);
        Assert.Empty(h.Events);

        long hashed = h.Engine.HashedBytes;
        Assert.Equal(EngineHarness.Hash(text + Lines(101, 1)), Write(h, path, text += Lines(101, 1)).Content!.Sha256);
        Assert.Equal(hashed + text.Length, h.Engine.HashedBytes);

        h.Engine.RemoveFile(path);
        Assert.Equal(0, h.Engine.RetainedHashBytes);
    }

    [Fact]
    public void A_deleted_file_drops_the_kept_bytes_and_a_reappearing_one_is_hashed_whole()
    {
        using var h = new EngineHarness();
        string text = Lines(0, 100);
        string path = h.OpenWatched("app.log", text);
        Write(h, path, text += Lines(100, 1));

        h.Fs.Delete(path);
        h.Watchers.Deleted(path);
        h.RunMs(1000);
        Assert.Equal(FileChangeKind.Deleted, Assert.Single(h.FileChanges).Kind);
        h.Events.Clear();
        Assert.Equal(0, h.Engine.RetainedHashBytes);

        string back = text + Lines(200, 1);
        h.Fs.Write(path, back);
        h.Watchers.Created(path);
        h.RunMs(500);
        FileChange change = Assert.Single(h.FileChanges);
        Assert.Equal(FileChangeKind.Reappeared, change.Kind);
        Assert.Equal(EngineHarness.Hash(back), change.Content!.Sha256);
    }

    [Fact]
    public void Real_temp_file_appended_and_then_edited_in_the_middle_is_hashed_exactly()
    {
        // The physical read (folio-53e single read) with the engine's hashing: small, about 400 KB written in all.
        using var temp = new TempDirectory();
        using var h = new EngineHarness(fileSystem: PhysicalFileSystemAccess.Instance);
        string path = temp.File("app.log");
        byte[] initial = Encoding.UTF8.GetBytes(Lines(0, 5000)); // 240 000 bytes
        File.WriteAllBytes(path, initial);
        h.Engine.AddFile(path, ContentHash.Compute(initial));
        h.Pump();
        h.Events.Clear();
        Assert.Equal(initial.Length, h.Engine.HashedBytes);

        long expected = initial.Length;
        for (int i = 0; i < 20; i++)
        {
            byte[] added = Encoding.UTF8.GetBytes(Lines(5000 + (i * 50), 50)); // 2 400 bytes
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                stream.Write(added);
            }

            FileChange change = Fire(h, path);
            Assert.Equal(ContentHash.Compute(File.ReadAllBytes(path)), change.Content!.Sha256);
            expected += i == 0 ? new FileInfo(path).Length : added.Length;
            Assert.Equal(expected, h.Engine.HashedBytes);
        }

        // One byte near the start changes in place and the file grows: hashed whole, true hash.
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
        {
            stream.Position = 10;
            stream.WriteByte((byte)'#');
            stream.Seek(0, SeekOrigin.End);
            stream.Write(Encoding.UTF8.GetBytes(Lines(9000, 1)));
        }

        FileChange edited = Fire(h, path);
        byte[] now = File.ReadAllBytes(path);
        Assert.Equal(ContentHash.Compute(now), edited.Content!.Sha256);
        Assert.Equal(expected + now.Length, h.Engine.HashedBytes);
    }

    private static FileChange Fire(EngineHarness h, string path)
    {
        h.Watchers.Changed(path);
        h.RunMs(500);
        FileChange change = Assert.Single(h.FileChanges);
        h.Events.Clear();
        Assert.Equal(FileChangeKind.Changed, change.Kind);
        return change;
    }

    private static FileChange Write(EngineHarness h, string path, string text)
    {
        h.Fs.Write(path, text);
        return Fire(h, path);
    }

    private static void SelfSave(EngineHarness h, string path, string text)
    {
        using (SelfSaveRegistration save = h.SelfSaves.Register(path, EngineHarness.Hash(text)))
        {
            h.Fs.Write(path, text);
            h.Watchers.Changed(path);
            save.MarkWritten();
        }

        h.RunMs(500);
    }

    private static TextDocument Decode(string path, string text) => DiskContent.FromBytes(path, Encoding.UTF8.GetBytes(text)).Document!;

    /// <summary><paramref name="count"/> ASCII lines of exactly <see cref="LineBytes"/> bytes each.</summary>
    private static string Lines(int first, int count)
    {
        var builder = new StringBuilder(count * LineBytes);
        for (int i = first; i < first + count; i++)
        {
            builder.Append(i.ToString("D8", System.Globalization.CultureInfo.InvariantCulture))
                .Append(" INFO quick brown fox jumps over a dog.\n");
        }

        return builder.ToString();
    }
}
