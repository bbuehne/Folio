using System.Text;
using Folio.Core.Documents;
using Folio.Core.Text;

namespace Folio.Core.Search;

/// <summary>
/// Writes the replacements the user confirmed into files on disk (Replace in Files, folio-5al, ADR 0825), one file at a time,
/// with Folio's exact-preservation save (SPEC 5.3, ADR 0031).
/// </summary>
/// <remarks>
/// <para><b>Only the matched bytes change.</b> The new file is built from the original bytes: every byte outside a confirmed
/// match is copied, and each match's bytes (checked to be exactly the strict encoding of the matched text) are swapped for the
/// strict encoding of its replacement in the file's own encoding. The BOM, every line ending, the trailing-newline state and
/// every unticked match are therefore copied byte for byte. The result is decoded again and compared with the expected text
/// before anything is written.</para>
/// <para><b>Stale files are refused.</b> Right before each write the file is read again and its hash, length and last write
/// time must equal the plan's (<see cref="FileReplacePlan.Fingerprint"/>); an agent's rewrite after the search makes the file
/// "changed since the search". A write by another program in the moment between that check and the replace cannot be
/// excluded on Windows (there is no compare-and-swap on a path), but it is not lost: the save guard keeps that version and the
/// outcome says where (ADR 0853).</para>
/// <para>One file's failure never stops the others. Nothing here throws for a file; every outcome is reported.</para>
/// </remarks>
public static class ReplaceInFilesApplier
{
    /// <summary>
    /// Applies <paramref name="selected"/> (a subset of <see cref="FileReplacePlan.Edits"/>, in any order) to the file of
    /// <paramref name="plan"/>. With <paramref name="undo"/>, the original bytes are kept in the run before the write, so
    /// Undo Replace in Files can restore them. Synchronous: call it on the thread pool.
    /// </summary>
    public static FileReplaceOutcome Apply(FileReplacePlan plan, IReadOnlyList<ReplaceEdit> selected, ReplaceUndoRun? undo)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(selected);
        FileReplaceOutcome Skip(string reason) => new(plan.FullPath, plan.RelativePath, FileReplaceResult.Skipped, 0, reason);
        FileReplaceOutcome Fail(string reason) => new(plan.FullPath, plan.RelativePath, FileReplaceResult.Failed, 0, reason);

        if (plan.Status != ReplaceFileStatus.Ready || plan.Fingerprint is not { } expected || plan.Encoding is null)
        {
            return Skip(plan.Reason ?? "Not ready to change.");
        }

        if (selected.Count == 0)
        {
            return Skip("No replacement was ticked.");
        }

        ReplaceEdit[] edits = [.. selected];
        Array.Sort(edits, static (a, b) => a.Index.CompareTo(b.Index));
        for (int i = 1; i < edits.Length; i++)
        {
            if (edits[i].Index < edits[i - 1].Index + edits[i - 1].Length)
            {
                return Fail("Two replacements overlap; nothing was changed.");
            }
        }

        // 1. The file must be exactly what was planned (and previewed).
        ReplacePlanner.FileSnapshot? snapshot;
        try
        {
            snapshot = ReplacePlanner.FileSnapshot.Read(plan.FullPath, expected.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex is FileNotFoundException or DirectoryNotFoundException
                ? Skip(ReplacePlanner.ChangedSinceSearchReason + " (It no longer exists.)")
                : Fail(ReplacePlanner.UnreadableReason(ex));
        }

        if (snapshot is null || !snapshot.Fingerprint.Equals(expected))
        {
            return Skip(ReplacePlanner.ChangedSinceSearchReason);
        }

        if (snapshot.ReadOnly)
        {
            return Skip(ReplacePlanner.ReadOnlyReasonText);
        }

        // 2. The same bytes decode to the same text as when planned; build the new bytes from the original ones.
        DocumentLoadResult decoded = DocumentCodec.Decode(snapshot.Bytes);
        if (decoded.Document is not { IsReadOnly: false } document || !document.Encoding.Equals(plan.Encoding))
        {
            return Skip(ReplacePlanner.ChangedSinceSearchReason);
        }

        byte[] output;
        try
        {
            output = Splice(snapshot.Bytes, document.Text, document.Encoding, edits);
        }
        catch (ReplaceSpliceException ex)
        {
            return Skip(ex.Message);
        }

        // 3. Keep the original for Undo, then check once more right before the write.
        ReplaceUndoRun.Entry? kept = null;
        if (undo is not null)
        {
            try
            {
                kept = undo.Keep(plan.FullPath, snapshot.Bytes, expected);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail($"Could not keep a copy for Undo, so it was not changed: {ex.Message}");
            }
        }

        try
        {
            ReplacePlanner.FileSnapshot? again = ReplacePlanner.FileSnapshot.Read(plan.FullPath, expected.Length);
            if (again is null || !again.Fingerprint.Equals(expected))
            {
                undo?.Discard(kept);
                return Skip(ReplacePlanner.ChangedSinceSearchReason);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            undo?.Discard(kept);
            return ex is FileNotFoundException or DirectoryNotFoundException
                ? Skip(ReplacePlanner.ChangedSinceSearchReason + " (It no longer exists.)")
                : Fail(ReplacePlanner.UnreadableReason(ex));
        }

        // 4. Write with the ADR 0031 strategy (temp file + File.Replace, or a guarded in-place write).
        WriteResult written;
        try
        {
            written = AtomicWriter.Write(plan.FullPath, new EncodedDocument(output, ContentHash.Compute(output)), overwrite: true, new SaveGuard([expected.Sha256], undo?.KeptVersions), CancellationToken.None);
        }
        catch (DocumentSaveException ex) when (ex.Reason == SaveFailureReason.ChangedOnDisk)
        {
            undo?.Discard(kept);
            return Skip(ReplacePlanner.ChangedSinceSearchReason);
        }
        catch (DocumentSaveException ex)
        {
            undo?.Discard(kept);
            return ex.Reason == SaveFailureReason.TargetReadOnly ? Skip(ReplacePlanner.ReadOnlyReasonText) : Fail(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            undo?.Discard(kept);
            return Fail(ex.Message);
        }

        if (kept is not null)
        {
            undo!.MarkWritten(kept, written.Disk);
        }

        return new FileReplaceOutcome(plan.FullPath, plan.RelativePath, FileReplaceResult.Replaced, edits.Length, DisplacedReason(written));
    }

    /// <summary>The sentence for the user when a write displaced another program's version, or null.</summary>
    internal static string? DisplacedReason(WriteResult written) => written.Displaced is { } other
        ? $"Another program wrote this file at the same moment. Its version was kept: {other.Path}"
        : null;

    /// <summary>
    /// The new bytes: <paramref name="original"/> with the bytes of each edit's span swapped for the encoded replacement.
    /// <paramref name="edits"/> are sorted and do not overlap. Every byte outside the spans is copied from
    /// <paramref name="original"/>, never re-encoded.
    /// </summary>
    /// <exception cref="ReplaceSpliceException">A span or replacement cannot be encoded exactly; nothing may be written.</exception>
    internal static byte[] Splice(ReadOnlySpan<byte> original, string text, DocumentEncoding encoding, IReadOnlyList<ReplaceEdit> edits)
    {
        Encoding strict = encoding.CreateStrict();
        int preamble = encoding.Preamble.Length;
        if (!original.StartsWith(encoding.Preamble))
        {
            throw new ReplaceSpliceException("The file's start does not match its encoding; nothing was changed.");
        }

        using var output = new MemoryStream(original.Length + 64);
        output.Write(original[..preamble]);
        var expectedText = new StringBuilder(text.Length);
        int charPosition = 0;
        int bytePosition = preamble;
        foreach (ReplaceEdit edit in edits)
        {
            if (edit.Index < charPosition || edit.Index + edit.Length > text.Length)
            {
                throw new ReplaceSpliceException("A match is outside the file's text; nothing was changed.");
            }

            byte[] matched;
            byte[] replacement;
            int unchangedBytes;
            try
            {
                unchangedBytes = strict.GetByteCount(text.AsSpan(charPosition, edit.Index - charPosition));
                matched = strict.GetBytes(text, edit.Index, edit.Length);
            }
            catch (EncoderFallbackException)
            {
                throw new ReplaceSpliceException("A match starts or ends inside a character; nothing was changed.");
            }

            try
            {
                replacement = strict.GetBytes(edit.Replacement);
            }
            catch (EncoderFallbackException)
            {
                throw new ReplaceSpliceException($"The replacement has characters that {encoding.DisplayName} cannot represent; nothing was changed.");
            }

            int matchStart = bytePosition + unchangedBytes;
            if (matchStart + matched.Length > original.Length || !original.Slice(matchStart, matched.Length).SequenceEqual(matched))
            {
                throw new ReplaceSpliceException("The file's bytes do not line up with its text; nothing was changed.");
            }

            output.Write(original[bytePosition..matchStart]);
            output.Write(replacement);
            expectedText.Append(text, charPosition, edit.Index - charPosition).Append(edit.Replacement);
            bytePosition = matchStart + matched.Length;
            charPosition = edit.Index + edit.Length;
        }

        output.Write(original[bytePosition..]);
        expectedText.Append(text, charPosition, text.Length - charPosition);
        byte[] result = output.ToArray();

        // The proof before writing: the new bytes decode (strictly, in the same encoding) to exactly the expected text.
        string check;
        try
        {
            check = strict.GetString(result, preamble, result.Length - preamble);
        }
        catch (DecoderFallbackException)
        {
            throw new ReplaceSpliceException("The changed file would not decode; nothing was changed.");
        }

        if (!string.Equals(check, expectedText.ToString(), StringComparison.Ordinal))
        {
            throw new ReplaceSpliceException("The changed file would not hold the expected text; nothing was changed.");
        }

        return result;
    }
}

/// <summary>The replacement cannot be written exactly; the message says why, for the user.</summary>
internal sealed class ReplaceSpliceException(string message) : Exception(message);
