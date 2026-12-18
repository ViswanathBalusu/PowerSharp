// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The content of the parts that a save writes from the model instead of copying them from the source (spec 21 section 3.3 step 3): the area
/// writers behind the element hand-off table for XML parts, the blob store for binary parts.
/// </summary>
/// <remarks>
/// The PPTX writer asks for the content of a part only when the plan writes that part from the model, once per save, in the order of the archive,
/// and never for a part that is copied verbatim, the content types or a relationships part, which it writes itself.
/// </remarks>
internal interface IPptxPartContent
{
    /// <summary>Writes the content of a part that is not a blob (<see cref="PartPlanEntry.IsBlob"/> is <see langword="false"/>): normally its XML.</summary>
    /// <param name="entry">The part, as the plan keeps it.</param>
    /// <param name="output">The stream of the ZIP entry. The method writes the whole content and neither closes nor disposes the stream.</param>
    void WritePart(PartPlanEntry entry, Stream output);

    /// <summary>Gets the bytes of a blob part (<see cref="PartPlanEntry.IsBlob"/> is <see langword="true"/>), which the writer streams into the entry.</summary>
    /// <param name="entry">The part, as the plan keeps it.</param>
    /// <returns>The source of the bytes; the writer opens it once and reads it to its end.</returns>
    IBlobSource GetBlob(PartPlanEntry entry);
}

/// <summary>What a PPTX-family save wrote.</summary>
/// <param name="Entries">The number of ZIP entries of the archive.</param>
/// <param name="CopiedEntries">How many of them were copied verbatim from the source, with their compressed bytes (FR-PPTX-067).</param>
/// <param name="BytesWritten">The length of the archive in bytes.</param>
internal readonly record struct PptxWriteResult(int Entries, int CopiedEntries, long BytesWritten)
{
    /// <summary>Gets how many entries were written from the model: serialized parts, streamed blobs, content types and relationships parts.</summary>
    public int WrittenEntries => Entries - CopiedEntries;
}

/// <summary>
/// Writes the ZIP archive of a PPTX-family package from a <see cref="PartPlan"/>: streaming, deterministic, with progress per part, and atomic when the
/// target is a path (spec 21 section 3.3 steps 3 and 4; FR-PPTX-005, FR-PPTX-007, FR-PPTX-072, FR-PPTX-073, FR-PPTX-224).
/// </summary>
/// <remarks>
/// <para>
/// <b>Entries.</b> The entries are written in the order of <see cref="PartPlan.Order"/> (section 6.7). For each the decision of
/// <see cref="PartPlan.Dirty"/> says whether it is copied from the source with <see cref="VerbatimCopier"/> (compressed bytes, method and CRC-32 as
/// the source has them, FR-PPTX-067) or written: <c>[Content_Types].xml</c> from the content types of the parts of the plan
/// (<see cref="ContentTypesBuilder"/>, FR-PPTX-065), a relationships part from the relationships of the plan (<see cref="RelationshipPartWriter"/>),
/// a blob part from <see cref="IPptxPartContent.GetBlob"/> and any other part from <see cref="IPptxPartContent.WritePart"/>. Every entry gets the
/// content type of its part as the compression hint, so media that is already compressed is stored (FR-PKG-056).
/// </para>
/// <para>
/// <b>Streaming (FR-PPTX-072).</b> Content goes into <see cref="DeterministicZipWriter"/> as it is produced: a blob is copied through one rented
/// buffer of 64 KiB, an XML part is written by its writer into the entry stream, and a verbatim entry is copied from the source in steps. One entry
/// is open at a time and the writer holds no entry after it is closed, so the whole package is never in memory; how an open entry is buffered is the
/// concern of the ZIP writer's options (<see cref="ZipWriteOptions.Mode"/>, <see cref="ZipWriteOptions.TemporaryStorage"/>).
/// </para>
/// <para>
/// <b>Determinism (FR-PPTX-073).</b> The bytes depend only on the plan, the content and the options: the order is the plan's, the content types and
/// relationships parts are sorted, and every header carries the timestamp of the options (<c>ZipTimestamp</c>, which
/// <see cref="ZipEntryOrderer.CreateWriteOptions"/> puts there). The writer reads no clock, no culture and no random value, so the
/// <see cref="TimeProvider"/> of the operation affects only progress throttling and the time budget, never the output.
/// </para>
/// <para>
/// <b>Progress (FR-PPTX-007).</b> The save is one <see cref="ProgressPhase.Writing"/> phase that counts <see cref="ProgressUnit.Parts"/>: its total is
/// the number of entries of the archive, and every entry that is finished, copied or written, advances it by one with the entry's item name as the
/// current item (a part name, never document text). The reports go through the operation's throttle (FR-DIA-212). The bytes of the archive are in
/// the result (<see cref="PptxWriteResult.BytesWritten"/>): a <see cref="ProgressInfo"/> counts one unit, and the unit of a per-part report is parts.
/// The ZIP writer's own byte counts are not reported, so that the operation does not see two phases for one save.
/// </para>
/// <para>
/// <b>Failures.</b> The arguments and the plan are checked before the first byte is written: an entry that the plan copies needs a source, and a part
/// that the plan writes needs content. The cancellation and the time budget are looked at before every entry (FR-PPTX-006) and, by the ZIP writer,
/// per 64 KiB. A failure after that leaves an incomplete archive in a stream, which the caller discards; an entry that was open when its content
/// failed is abandoned, not committed. A save to a path never leaves a partial target (FR-PPTX-005, FR-PPTX-224): <see cref="Save"/> writes through
/// <see cref="AtomicFileWriter"/>, which writes a temporary file in the target's directory (named after the target and a counter, never a random value
/// or the clock), flushes it to disk and replaces the target only when the archive is complete; on a failure the temporary file is deleted and the
/// target is as it was. Saving over the file that the source is read from needs a source that lets the file be replaced while it is open, which a
/// handle that is open on Windows does not; the replacement then fails with <see cref="UnauthorizedAccessException"/> and the target is unchanged.
/// </para>
/// <para>
/// <b>Dropped parts.</b> The parts and relationships that the plan dropped (<see cref="PartPlan.DroppedParts"/>,
/// <see cref="PartPlan.DroppedRelationships"/>) are not reported as diagnostics: the only code for them, PS2113, is a load-time repair, and an orphan
/// that a save leaves out is the intended result of an edit, so the plan's lists are the record (spec 21 open question 8).
/// </para>
/// <para>
/// The raw entries of the source belong to the operation scope of the reader that opened it, which must still be open (spec 21 open question 8); the
/// operation of the save is a different scope. The writer neither starts a process nor uses the network.
/// </para>
/// </remarks>
internal static class PptxWriter
{
    private const int CopyBufferLength = 64 * 1024;

    // The compression hints of the entries that the writer writes itself; neither is a type of already-compressed content.
    private const string ContentTypesContentType = "application/xml";
    private const string RelationshipsContentType = "application/vnd.openxmlformats-package.relationships+xml";

    /// <summary>Writes the archive of a planned save to a stream, from its current position; the stream is neither sought nor closed.</summary>
    /// <param name="output">The writable stream that receives the archive.</param>
    /// <param name="plan">The plan of the save.</param>
    /// <param name="content">The content of the parts that the plan writes from the model, or <see langword="null"/> when it copies every part.</param>
    /// <param name="source">The compressed entries of the source package, or <see langword="null"/> when the plan copies nothing.</param>
    /// <param name="options">The options of the ZIP archive, with <c>ZipTimestamp</c> (<see cref="ZipEntryOrderer.CreateWriteOptions"/>).</param>
    /// <param name="scope">The operation of the save: limits, diagnostics, cancellation, buffers and progress.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/>, <paramref name="plan"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> is not writable, <paramref name="options"/> are invalid, the plan copies an entry and <paramref name="source"/> is
    /// <see langword="null"/>, or it writes a part and <paramref name="content"/> is <see langword="null"/>; nothing was written.
    /// </exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    /// <exception cref="Primitives.Diagnostics.PowerSharpException">
    /// A limit or a time budget of the operation was exceeded, the archive needs Zip64 and the options forbid it (PS0620), or the CRC-32 of a source entry
    /// that is copied differs from its data (PS0606).
    /// </exception>
    /// <exception cref="IOException">The output failed, or a blob has another length than it declares.</exception>
    public static PptxWriteResult Write(Stream output, PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, ZipWriteOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(output);
        Validate(plan, content, source, options, scope);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        return WriteCore(output, plan, content, source, options, scope);
    }

    /// <summary>
    /// Saves the archive of a planned save to a file atomically (FR-PPTX-005): the archive goes to a temporary file in the target's directory, which
    /// replaces the target only when the archive is complete and flushed to disk.
    /// </summary>
    /// <param name="path">The path of the target; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="plan">The plan of the save.</param>
    /// <param name="content">The content of the parts that the plan writes from the model, or <see langword="null"/> when it copies every part.</param>
    /// <param name="source">The compressed entries of the source package, or <see langword="null"/> when the plan copies nothing.</param>
    /// <param name="options">The options of the ZIP archive, with <c>ZipTimestamp</c> (<see cref="ZipEntryOrderer.CreateWriteOptions"/>).</param>
    /// <param name="scope">The operation of the save; the temporary file is registered with its <see cref="OperationScope.TemporaryFiles"/>.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is empty or names no file, <paramref name="options"/> are invalid, or the plan needs a source or content that is
    /// missing; no file was created.
    /// </exception>
    /// <exception cref="Exception">
    /// Any failure of <see cref="Write"/> or of the file system (<see cref="IOException"/>, <see cref="UnauthorizedAccessException"/>), after the
    /// temporary file was deleted: the target is unchanged.
    /// </exception>
    public static PptxWriteResult Save(string path, PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, ZipWriteOptions options, OperationScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Validate(plan, content, source, options, scope);
        PptxWriteResult result = default;
        AtomicFileWriter.Write(scope, path, stream => result = WriteCore(stream, plan, content, source, options, scope));
        return result;
    }

    // Everything that can be known before the first byte: a failure here leaves the output, or the target directory, untouched.
    private static void Validate(PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, ZipWriteOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        options.Validate();
        foreach (ZipEntryPlan entry in plan.Order)
        {
            EntryDecision decision = plan.Dirty.GetDecision(entry);
            if (decision.IsVerbatim)
            {
                if (source is null)
                {
                    throw new ArgumentException("The plan copies " + entry.ItemName + " from the source package, but no source was given.", nameof(source));
                }
            }
            else if (entry.Kind == ZipEntryKind.Part && content is null)
            {
                throw new ArgumentException("The plan writes " + entry.ItemName + " from the model, but no part content was given.", nameof(content));
            }
        }
    }

    private static PptxWriteResult WriteCore(Stream output, PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, ZipWriteOptions options, OperationScope scope)
    {
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint(1);
        int copied = 0;
        using ProgressScope parts = scope.Progress.BeginPhase(ProgressPhase.Writing, 1, plan.Order.Length, ProgressUnit.Parts);

        // The ZIP writer counts bytes; its reports go to a reporter without a sink, so the operation sees the one phase of the save, in parts.
        using ProgressScope bytes = new ProgressReporter(null, scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        using var zip = new DeterministicZipWriter(output, options, scope, bytes);
        RentedBuffer<byte>? buffer = null;
        try
        {
            foreach (ZipEntryPlan entry in plan.Order)
            {
                checkpoint.Check();
                EntryDecision decision = plan.Dirty.GetDecision(entry);
                if (decision.IsVerbatim)
                {
                    VerbatimCopier.Copy(zip, source!, decision.SourceItemName!, entry.ItemName);
                    copied++;
                }
                else
                {
                    WriteEntry(zip, plan, content, entry, scope, ref buffer);
                }

                parts.Advance(1, entry.ItemName);
            }

            checkpoint.Check();
            zip.Finish();
        }
        finally
        {
            buffer?.Dispose();
        }

        parts.Complete();
        return new PptxWriteResult(zip.EntryCount, copied, zip.BytesWritten);
    }

    private static void WriteEntry(DeterministicZipWriter zip, PartPlan plan, IPptxPartContent? content, ZipEntryPlan entry, OperationScope scope, ref RentedBuffer<byte>? buffer)
    {
        switch (entry.Kind)
        {
            case ZipEntryKind.ContentTypes:
                var types = new ContentTypesBuilder();
                foreach (PartPlanEntry part in plan.Entries)
                {
                    types.Add(part.Name, part.Part.ContentType);
                }

                WriteContent(zip, entry.ItemName, ContentTypesContentType, types.Write);
                return;

            case ZipEntryKind.PackageRelationships:
                WriteContent(zip, entry.ItemName, RelationshipsContentType, stream => RelationshipPartWriter.Write(plan.PackageRelationships, null, stream));
                return;

            case ZipEntryKind.PartRelationships:
                PartPlanEntry owner = Planned(plan, entry);
                WriteContent(zip, entry.ItemName, RelationshipsContentType, stream => RelationshipPartWriter.Write(owner.Part.Relationships, owner.Name, stream));
                return;
        }

        PartPlanEntry planned = Planned(plan, entry);
        if (planned.IsBlob)
        {
            IBlobSource blob = content!.GetBlob(planned);
            buffer ??= scope.Buffers.Rent<byte>(CopyBufferLength);
            RentedBuffer<byte> copyBuffer = buffer;
            WriteContent(zip, entry.ItemName, planned.Part.ContentType, stream => CopyBlob(blob, stream, copyBuffer, entry.ItemName));
        }
        else
        {
            WriteContent(zip, entry.ItemName, planned.Part.ContentType, stream => content!.WritePart(planned, stream));
        }
    }

    // One entry: an exception of the content abandons the open entry (disposing the ZIP writer drops it) instead of committing what was written.
    private static void WriteContent(DeterministicZipWriter zip, string itemName, string contentType, Action<Stream> write)
    {
        Stream stream = zip.CreateEntry(itemName, EntryCompression.Default, contentType);
        try
        {
            write(stream);
        }
        catch
        {
            zip.Dispose();
            throw;
        }

        stream.Dispose();
    }

    private static void CopyBlob(IBlobSource blob, Stream output, RentedBuffer<byte> buffer, string itemName)
    {
        long expected = blob.Length;
        long total = 0;
        using Stream input = blob.OpenRead();
        Span<byte> span = buffer.Span;
        int read;
        while ((read = input.Read(span)) > 0)
        {
            total += read;
            if (total > expected)
            {
                break;
            }

            output.Write(span[..read]);
        }

        if (total != expected)
        {
            throw new IOException("The blob of " + itemName + " does not have the length it declares.");
        }
    }

    private static PartPlanEntry Planned(PartPlan plan, ZipEntryPlan entry)
    {
        return plan.TryGetEntry(entry.Part, out PartPlanEntry? planned)
            ? planned!
            : throw new InvalidOperationException("The entry " + entry.ItemName + " names a part that the plan does not keep.");
    }
}
