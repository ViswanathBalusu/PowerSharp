// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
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
/// <b>Save options (FR-PPTX-221).</b> <see cref="WritePackage"/> and <see cref="SavePackage"/>, which take <see cref="PptxSaveSettings"/>, and <see cref="CreateScope"/> are how the members of
/// <see cref="SaveOptions"/> reach a save, so that no part writer reads the options on its own. <see cref="CreateScope"/> turns the shared members of
/// the operation into its scope: <c>Diagnostics</c> (the reporter and its sink), <c>Progress</c>, <c>TimeProvider</c> (the progress throttle and
/// the time budget) and <c>Limits</c>. <see cref="PptxSaveSettings"/> carries the rest, resolved once for the presentation that is saved: the
/// properties with <c>UpdateModifiedTime</c>, <c>IncrementRevision</c> and <c>Statistics</c> applied, the comment storage of the presentation, the
/// selected <c>Slides</c>, the <c>Layout</c> services and the <c>Fonts</c> (whose default regular font is the one the layout services use), and the
/// options of the ZIP container that <c>Pptx</c> maps (<see cref="CreateZipOptions"/>).
/// </para>
/// <para>
/// <b>Variants (FR-PPTX-002, FR-PPTX-003, FR-PPTX-160).</b> <see cref="ResolveTargetFormat"/> chooses the format of a save to a path from its extension
/// and <see cref="ResolveVariant"/> the variant behind a format; <see cref="ApplyVariant"/> then sets the content type of the presentation part, the only
/// thing in a package that depends on the variant. The save of a variant is the same save with that one content type, so the plan rewrites the content
/// types and copies every other entry verbatim from a source. Which variant a flat OPC save writes is chosen there too (spec 21 open question 28).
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

    /// <summary>
    /// Writes the archive of a planned save to a stream with the ZIP options that <paramref name="settings"/> resolved from
    /// <see cref="SaveOptions.Pptx"/> (FR-PPTX-221, FR-PPTX-225).
    /// </summary>
    /// <param name="output">The writable stream that receives the archive.</param>
    /// <param name="plan">The plan of the save.</param>
    /// <param name="content">The content of the parts that the plan writes from the model, or <see langword="null"/> when it copies every part.</param>
    /// <param name="source">The compressed entries of the source package, or <see langword="null"/> when the plan copies nothing.</param>
    /// <param name="settings">The settings of the save.</param>
    /// <param name="scope">The operation of the save, usually made by <see cref="CreateScope"/>.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>, or as <see cref="Write"/>.</exception>
    /// <exception cref="ArgumentException">As <see cref="Write"/>.</exception>
    public static PptxWriteResult WritePackage(Stream output, PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, PptxSaveSettings settings, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Write(output, plan, content, source, settings.Zip, scope);
    }

    /// <summary>
    /// Saves the archive of a planned save to a file atomically (FR-PPTX-005) with the ZIP options that <paramref name="settings"/> resolved from
    /// <see cref="SaveOptions.Pptx"/> (FR-PPTX-221, FR-PPTX-225).
    /// </summary>
    /// <param name="path">The path of the target; relative paths are resolved against the current directory. Its directory must exist.</param>
    /// <param name="plan">The plan of the save.</param>
    /// <param name="content">The content of the parts that the plan writes from the model, or <see langword="null"/> when it copies every part.</param>
    /// <param name="source">The compressed entries of the source package, or <see langword="null"/> when the plan copies nothing.</param>
    /// <param name="settings">The settings of the save.</param>
    /// <param name="scope">The operation of the save, usually made by <see cref="CreateScope"/>.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>, or as <see cref="Save"/>.</exception>
    /// <exception cref="Exception">As <see cref="Save"/>.</exception>
    public static PptxWriteResult SavePackage(string path, PartPlan plan, IPptxPartContent? content, IRawEntrySource? source, PptxSaveSettings settings, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Save(path, plan, content, source, settings.Zip, scope);
    }

    /// <summary>
    /// Creates the operation of a save from the shared members of <paramref name="options"/> (FR-PPTX-221): the reporter of
    /// <see cref="SaveOptions.Diagnostics"/>, the handler of <see cref="SaveOptions.Progress"/>, the clock of <see cref="SaveOptions.TimeProvider"/>
    /// and the budget of <see cref="SaveOptions.Limits"/>, with the cancellation token of the caller (a token is a parameter, never an option).
    /// </summary>
    /// <param name="options">The options of the save; they are validated.</param>
    /// <param name="cancellationToken">The token that cancels the save.</param>
    /// <returns>The scope, which the caller completes or fails and disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> are invalid; <see cref="ArgumentException.ParamName"/> is the name of the member.</exception>
    public static OperationScope CreateScope(SaveOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        return new OperationScope(options.Limits, options.Diagnostics.CreateReporter(), options.Progress, options.TimeProvider, cancellation: cancellationToken);
    }

    /// <summary>
    /// Gives the options of the ZIP writer for the container members of <paramref name="options"/>: <see cref="PptxSaveOptions.Zip64"/> and
    /// <see cref="PptxSaveOptions.Compression"/> (as <see cref="ToZlibLevel"/> maps it) and <see cref="PptxSaveOptions.ZipTimestamp"/> on every entry
    /// (FR-PPTX-066, FR-PPTX-225). The other members of the ZIP options keep the defaults of chapter 06.
    /// </summary>
    /// <param name="options">The PPTX options of the save.</param>
    /// <returns>The options, validated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> are invalid; <see cref="ArgumentException.ParamName"/> is the name of the member.</exception>
    public static ZipWriteOptions CreateZipOptions(PptxSaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        var template = new ZipWriteOptions { CompressionLevel = ToZlibLevel(options.Compression), Zip64 = options.Zip64 };
        return ZipEntryOrderer.CreateWriteOptions(options.ZipTimestamp, template);
    }

    /// <summary>
    /// Maps a <see cref="CompressionLevel"/> to the zlib level of the ZIP writer (spec 21 open question 12; spec 06 FR-PKG-055):
    /// <see cref="CompressionLevel.Optimal"/> is 6, the zlib default; <see cref="CompressionLevel.Fastest"/> is 1; <see cref="CompressionLevel.SmallestSize"/>
    /// is 9; <see cref="CompressionLevel.NoCompression"/> is 0, which stores the entries.
    /// </summary>
    /// <param name="level">The level of the options.</param>
    /// <returns>The zlib level, from 0 to 9.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a member of <see cref="CompressionLevel"/>.</exception>
    public static int ToZlibLevel(CompressionLevel level)
    {
        return level switch
        {
            CompressionLevel.Optimal => ZipWriteOptions.DefaultCompressionLevel,
            CompressionLevel.Fastest => 1,
            CompressionLevel.SmallestSize => ZipWriteOptions.MaxCompressionLevel,
            CompressionLevel.NoCompression => ZipWriteOptions.MinCompressionLevel,
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, "The compression level is not a member of CompressionLevel."),
        };
    }

    /// <summary>
    /// Chooses the format of a save to a path from its extension, compared without regard to case (FR-PPTX-003): <c>.pptx</c>, <c>.pptm</c>,
    /// <c>.ppsx</c>, <c>.ppsm</c>, <c>.potx</c>, <c>.potm</c> and <c>.xml</c> (<see cref="DocumentFormat.PptxFlatXml"/>). The file is not opened.
    /// </summary>
    /// <param name="path">The path of the target.</param>
    /// <param name="diagnostics">The reporter of the save, which receives the failure before it is thrown (FR-DIA-112).</param>
    /// <returns>One of the six variants or <see cref="DocumentFormat.PptxFlatXml"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="diagnostics"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or white space.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// The extension is missing, unknown, or names a format outside the PPTX family (<c>.ppt</c> or <c>.odp</c>, for example, which another writer saves);
    /// the code is <see cref="FormatErrorCodes.Write"/>.
    /// </exception>
    internal static DocumentFormat ResolveTargetFormat(string path, DiagnosticsReporter diagnostics)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(diagnostics);
        DocumentFormat format = FormatTable.FromExtension(path);
        if (!PptxVariants.IsPptxFamily(format))
        {
            string extension = Path.GetExtension(path);
            string message = extension.Length == 0
                ? "Cannot save '" + MessageText.Sanitize(Path.GetFileName(path)) + "' as a PPTX-family file: it has no extension. Use .pptx, .pptm, .ppsx, .ppsm, .potx, .potm or .xml."
                : "Cannot save '" + MessageText.Sanitize(Path.GetFileName(path)) + "' as a PPTX-family file: the extension " + MessageText.Sanitize(extension)
                    + " is not .pptx, .pptm, .ppsx, .ppsm, .potx, .potm or .xml.";
            ThrowUnsupportedTarget(diagnostics, message);
        }

        return format;
    }

    /// <summary>
    /// Finds the variant whose main content type a save writes (section 5.1; FR-PPTX-002, FR-PPTX-160, FR-PPTX-202). A variant names itself. A flat
    /// save writes the presentation variant whatever the source: PowerPoint 16.0 writes only that one and refuses a flat document of a template, a
    /// show or a macro-enabled deck (spec 21 open question 28).
    /// </summary>
    /// <param name="target">The format of the save: one of the six variants or <see cref="DocumentFormat.PptxFlatXml"/>.</param>
    /// <param name="source">The format the presentation was loaded from, or <see cref="DocumentFormat.Unknown"/> for a new one; a source that is flat OPC XML names no variant.</param>
    /// <returns>The variant of the table.</returns>
    /// <exception cref="ArgumentException"><paramref name="target"/> is not a PPTX-family format.</exception>
    internal static PptxVariant ResolveVariant(DocumentFormat target, DocumentFormat source)
    {
        if (PptxVariants.TryGetByFormat(target, out PptxVariant? variant))
        {
            return variant;
        }

        if (target != DocumentFormat.PptxFlatXml)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The format {target} is not a PPTX-family format; the formats are Pptx, Pptm, Ppsx, Ppsm, Potx, Potm and PptxFlatXml."),
                nameof(target));
        }

        return PptxVariants.All[0];
    }

    /// <summary>
    /// Sets the main content type of the target variant on the planned parts and nothing else (FR-PPTX-160): the presentation part gets
    /// <see cref="PptxVariant.MainContentType"/>, and every other part, relationship and name is as given. The plan then writes the content types
    /// again, and only them, when the type differs from the source's (section 6.6).
    /// </summary>
    /// <param name="candidates">The parts the save would write.</param>
    /// <param name="variant">The variant of the save, from <see cref="ResolveVariant"/>.</param>
    /// <returns>The candidates in the same order; a part that already has the content type is the same instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="candidates"/> or <paramref name="variant"/> is <see langword="null"/>, or <paramref name="candidates"/> holds <see langword="null"/>.</exception>
    internal static List<PartPlanEntry> ApplyVariant(IReadOnlyList<PartPlanEntry> candidates, PptxVariant variant)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(variant);
        var result = new List<PartPlanEntry>(candidates.Count);
        foreach (PartPlanEntry candidate in candidates)
        {
            ArgumentNullException.ThrowIfNull(candidate, nameof(candidates));
            bool isMain = candidate.Kind == PartKind.Presentation
                && !string.Equals(candidate.Part.ContentType, variant.MainContentType, StringComparison.Ordinal);
            result.Add(isMain ? candidate with { Part = candidate.Part with { ContentType = variant.MainContentType } } : candidate);
        }

        return result;
    }

    [DoesNotReturn]
    private static void ThrowUnsupportedTarget(DiagnosticsReporter diagnostics, string message)
    {
        var exception = new UnsupportedFormatException(FormatErrorCodes.Write, message);
        diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
            },
            exception);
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
                WriteContent(zip, entry.ItemName, RelationshipsContentType, stream => RelationshipPartWriter.Write(plan.PackageRelationships, null, stream, plan.Conformance));
                return;

            case ZipEntryKind.PartRelationships:
                PartPlanEntry owner = Planned(plan, entry);
                WriteContent(zip, entry.ItemName, RelationshipsContentType, stream => RelationshipPartWriter.Write(owner.Part.Relationships, owner.Name, stream, plan.Conformance));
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

/// <summary>
/// What the members of <see cref="SaveOptions"/> resolve to for the save of one presentation to the PPTX family (spec 21 FR-PPTX-221, FR-PPTX-225):
/// the one place where the options are read, so that the planner, the part writers and the archive writer all see the same values.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> validates the options, then resolves each member that is not a plain setting of the operation (<see cref="PptxWriter.CreateScope"/>
/// carries diagnostics, progress, the clock and the limits). Nothing here changes the presentation: the properties are a copy, and the slides are
/// only looked up. The settings belong to one save; a new save makes new settings.
/// </para>
/// </remarks>
internal sealed class PptxSaveSettings
{
    private PptxSaveSettings(
        SaveOptions options,
        ZipWriteOptions zip,
        DocumentProperties properties,
        CommentStorage commentStorage,
        bool discardsImageEditingData,
        ImmutableArray<Slide> slides)
    {
        Options = options;
        Zip = zip;
        Properties = properties;
        CommentStorage = commentStorage;
        DiscardsImageEditingData = discardsImageEditingData;
        SelectedSlides = slides;
    }

    /// <summary>Gets the validated options of the save.</summary>
    public SaveOptions Options { get; }

    /// <summary>Gets the PPTX options of the save (<see cref="SaveOptions.Pptx"/>).</summary>
    public PptxSaveOptions Pptx => Options.Pptx;

    /// <summary>Gets the options of the ZIP writer: the compression level, the Zip64 mode and the timestamp of <see cref="Pptx"/> (<see cref="PptxWriter.CreateZipOptions"/>).</summary>
    public ZipWriteOptions Zip { get; }

    /// <summary>Gets what the planner reads: the conformance class and <see cref="PptxSaveOptions.ForceRewrite"/> (FR-PPTX-067, FR-ARC-050).</summary>
    public DirtyPartPlanOptions DirtyPlan => new(Pptx.Conformance, Pptx.ForceRewrite);

    /// <summary>
    /// Gets the document properties to serialize: a copy of the properties of the presentation with <see cref="SaveOptions.UpdateModifiedTime"/>,
    /// <see cref="SaveOptions.LastModifiedBy"/>, <see cref="SaveOptions.IncrementRevision"/> and <see cref="SaveOptions.Statistics"/> applied, with the
    /// clock of <see cref="SaveOptions.TimeProvider"/> (FR-DOM-182, FR-DOM-188, IR-ARC-009). The properties of the presentation are not changed.
    /// </summary>
    public DocumentProperties Properties { get; }

    /// <summary>Gets the comment storage of the presentation: <see cref="CommentStorage.Legacy"/> or <see cref="CommentStorage.Modern"/> asks the comment writers to convert, <see cref="CommentStorage.AsLoaded"/> to keep each comment's storage (FR-DOM-170).</summary>
    public CommentStorage CommentStorage { get; }

    /// <summary>
    /// Gets a value indicating whether the save leaves out the image layers of pictures: <see cref="PptxSaveOptions.DiscardImageEditingData"/> or <see cref="ImageSettings.DiscardEditingData"/> of the
    /// presentation asks for it (spec 14 SR-IMG-016).
    /// </summary>
    public bool DiscardsImageEditingData { get; }

    /// <summary>
    /// Gets the slides to save in the order of the presentation, or the empty array with <see cref="SavesAllSlides"/> when <see cref="SaveOptions.Slides"/>
    /// is <see langword="null"/> (FR-PPTX-009).
    /// </summary>
    public ImmutableArray<Slide> SelectedSlides { get; }

    /// <summary>Gets a value indicating whether every slide is saved, that is, <see cref="SaveOptions.Slides"/> is <see langword="null"/>.</summary>
    public bool SavesAllSlides => Options.Slides is null;

    /// <summary>Gets the save-time layout services (<see cref="SaveOptions.Layout"/>, IR-ARC-008).</summary>
    public LayoutServices Layout => Options.Layout;

    /// <summary>Gets the font settings of the save (<see cref="SaveOptions.Fonts"/>).</summary>
    public FontOptions Fonts => Options.Fonts;

    /// <summary>Gets the regular font that the layout services use for text that names none: <see cref="FontOptions.DefaultRegularFont"/> of <see cref="Fonts"/>.</summary>
    public string DefaultRegularFont => Options.Fonts.DefaultRegularFont;

    /// <summary>Gets the clock of the save (<see cref="SaveOptions.TimeProvider"/>).</summary>
    public TimeProvider TimeProvider => Options.TimeProvider;

    /// <summary>Resolves the options of a save of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that is saved. It is not changed.</param>
    /// <param name="options">The options of the save, or <see langword="null"/> for the defaults.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> are invalid (<see cref="ArgumentException.ParamName"/> is the name of the member), or a slide of
    /// <see cref="SaveOptions.Slides"/> is not a slide of <paramref name="presentation"/> (<see cref="ArgumentException.ParamName"/> is <c>options</c>).
    /// </exception>
    public static PptxSaveSettings Create(Presentation presentation, SaveOptions? options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        SaveOptions effective = options ?? new SaveOptions();
        effective.Validate();
        ZipWriteOptions zip = PptxWriter.CreateZipOptions(effective.Pptx) with { TemporaryStorage = presentation.Blobs.Options };
        ImmutableArray<Slide> slides = SelectSlides(presentation, effective);
        DocumentProperties properties = PropertyUpdatePolicy.Prepare(presentation, effective);
        bool discardsImageEditingData = effective.Pptx.DiscardImageEditingData || presentation.ImageSettings.DiscardEditingData;
        return new PptxSaveSettings(effective, zip, properties, presentation.CommentStorage, discardsImageEditingData, slides);
    }

    // The slides in the order of the presentation, so that the order of the list does not matter; a slide that is not one of the presentation's fails the save before it starts.
    private static ImmutableArray<Slide> SelectSlides(Presentation presentation, SaveOptions options)
    {
        if (options.Slides is not { } requested)
        {
            return [];
        }

        var indexes = new List<int>(requested.Count);
        foreach (Slide slide in requested)
        {
            int index = slide.Index;
            if (index < 0 || index >= presentation.Slides.Count || !ReferenceEquals(presentation.Slides[index], slide))
            {
                throw new ArgumentException("SaveOptions.Slides holds a slide that is not a slide of the presentation that is saved.", nameof(options));
            }

            indexes.Add(index);
        }

        indexes.Sort();
        ImmutableArray<Slide>.Builder selected = ImmutableArray.CreateBuilder<Slide>(indexes.Count);
        foreach (int index in indexes)
        {
            selected.Add(presentation.Slides[index]);
        }

        return selected.ToImmutable();
    }
}
