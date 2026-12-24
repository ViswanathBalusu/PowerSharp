// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Rc4;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// The streams of a PPT file that the save pipeline has produced and that <see cref="PptPackageWriter"/> puts into the compound file
/// (spec 22 section 6.8 steps 4 to 7, FR-PPT-310).
/// </summary>
/// <param name="PowerPointDocument">
/// The <c>PowerPoint Document</c> stream: the persist objects, the persist directory and the user edit, with every preserved record
/// already written at its anchor by the record writer (FR-PPT-339). It is read once, through a small buffer, when the file is written, so
/// it may be a blob of a spill file.
/// </param>
/// <param name="CurrentUser">The <c>Current User</c> stream, as <see cref="PersistWriter.BuildCurrentUser"/> builds it.</param>
/// <param name="Pictures">The <c>Pictures</c> stream, or <see langword="null"/> when the presentation has no blip (FR-PPT-310).</param>
/// <param name="SummaryInformation">The <c>\u0005SummaryInformation</c> property set, or <see langword="null"/> when there is none.</param>
/// <param name="DocumentSummaryInformation">The <c>\u0005DocumentSummaryInformation</c> property set, or <see langword="null"/> when there is none.</param>
/// <param name="PreservedParts">
/// The root streams and storages that chapter 22 does not map, as <see cref="PptStreamSet.PreservedParts"/> lists them for a file that was
/// read (FR-PPT-004); empty for a presentation that was not read from a PPT file. Their compound file must stay open until the package is
/// written.
/// </param>
/// <param name="EncryptedSummary">The <c>EncryptedSummary</c> stream of an encrypted presentation, or <see langword="null"/> (FR-SEC-078).</param>
internal sealed record PptPackageParts(
    IBlobSource PowerPointDocument,
    ReadOnlyMemory<byte> CurrentUser,
    IBlobSource? Pictures = null,
    ReadOnlyMemory<byte>? SummaryInformation = null,
    ReadOnlyMemory<byte>? DocumentSummaryInformation = null,
    IReadOnlyList<PptPreservedPart>? PreservedParts = null,
    ReadOnlyMemory<byte>? EncryptedSummary = null);

/// <summary>
/// Assembles the compound file of a PowerPoint 97-2003 presentation from the streams of the save pipeline, through the deterministic
/// compound-file writer of spec 06 (FR-PPT-005, FR-PPT-310, FR-PPT-338, FR-PPT-339).
/// </summary>
/// <remarks>
/// <para>
/// The root storage gets the class identifier the caller passes (<see cref="DefaultRootClassId"/>, <c>PptSaveOptions.RootStorageClassId</c>,
/// when the options do not say otherwise; <see cref="Guid.Empty"/> writes none). Below it go <c>Current User</c>, <c>PowerPoint Document</c>,
/// <c>Pictures</c> when there is one, the two property sets when there are any, and every preserved root part with its name, class
/// identifier, state bits and times, a storage with its whole subtree, as it was read. Streams of preserved parts are not copied into
/// memory: the file reads them from the compound file they came from while it is written. The compound-file writer puts the entries in
/// name order, links them as a balanced tree and zero-fills what carries no information, and the root and the streams of a new file carry no
/// time, so the same parts give the same bytes in any process, on any machine and at any time (FR-PPT-314).
/// </para>
/// <para>
/// The anchors of FR-PPT-339 are positions inside the persist objects of the <c>PowerPoint Document</c> stream; the writers of the persist
/// objects re-emit the preserved records there while they serialize, so the stream reaches this class complete. What this class places
/// "at their anchors" are the root parts, whose anchor is the root storage.
/// </para>
/// <para>
/// <c>.pps</c> and <c>.pot</c> files use the same structures as <c>.ppt</c> (FR-PPT-338): the format is checked to be one of the three and
/// otherwise has no influence on the bytes. A preserved part whose name is also the name of a stream that is written, or that a compound file
/// cannot hold (a name of a file that was damaged), is dropped and PS0102 is reported with its name; the written stream wins.
/// </para>
/// </remarks>
internal static class PptPackageWriter
{
    /// <summary>The class identifier of the root storage of a PowerPoint 97-2003 presentation, <c>{64818D10-4F9B-11CF-86EA-00AA00B929E8}</c> (FR-PPT-005).</summary>
    internal static readonly Guid DefaultRootClassId = PptClassIds.Presentation;

    /// <summary>Writes the compound file of a presentation.</summary>
    /// <param name="parts">The streams and preserved parts.</param>
    /// <param name="format">The format of the presentation: <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/>; the bytes are the same for all three (FR-PPT-338).</param>
    /// <param name="rootClassId">The class identifier of the root storage; <see cref="Guid.Empty"/> for none.</param>
    /// <param name="output">A writable stream; the file is written from its current position and the stream is not sought.</param>
    /// <param name="scope">The operation scope: diagnostics, limits and cancellation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not one of the three PPT formats.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    /// <exception cref="ResourceLimitExceededException">The file has more entries than <c>MaxCfbDirectoryEntries</c> or a stream is larger than <c>MaxCfbStreamBytes</c> (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">A preserved stream cannot be read (PS0671), or a source changed its length while it was written (PS0553).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Write(PptPackageParts parts, DocumentFormat format, Guid rootClassId, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(parts.PowerPointDocument);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        if (!PptFormatDetection.IsPptFamily(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not a PowerPoint 97-2003 binary format.");
        }

        using CompoundFile file = Build(parts, rootClassId, scope.Diagnostics);
        file.Save(output, new CfbWriteOptions(), scope);
    }

    private static CompoundFile Build(PptPackageParts parts, Guid rootClassId, DiagnosticsReporter reporter)
    {
        var file = CompoundFile.Create();
        CfbStorage root = file.Root;
        root.ClassId = rootClassId;

        root.AddStream(PptStreamSet.CurrentUserName).SetContent(parts.CurrentUser);
        root.AddStream(PptStreamSet.PowerPointDocumentName).SetContent(parts.PowerPointDocument);
        if (parts.Pictures is { } pictures)
        {
            root.AddStream(PptStreamSet.PicturesName).SetContent(pictures);
        }

        if (parts.SummaryInformation is { } summary)
        {
            root.AddStream(PptStreamSet.SummaryInformationName).SetContent(summary);
        }

        if (parts.DocumentSummaryInformation is { } documentSummary)
        {
            root.AddStream(PptStreamSet.DocumentSummaryInformationName).SetContent(documentSummary);
        }

        if (parts.EncryptedSummary is { } encryptedSummary)
        {
            root.AddStream(EncryptedSummaryStream.StreamName).SetContent(encryptedSummary);
        }

        if (parts.PreservedParts is { } preserved)
        {
            AddPreserved(root, preserved, reporter);
        }

        return file;
    }

    // The subtrees are copied with an explicit stack: a damaged file may nest storages as deep as its directory allows.
    private static void AddPreserved(CfbStorage root, IReadOnlyList<PptPreservedPart> preserved, DiagnosticsReporter reporter)
    {
        var pending = new Stack<(CfbStorage Source, CfbStorage Target)>();
        foreach (PptPreservedPart part in preserved)
        {
            CopyEntry(part.Entry, root, pending, reporter);
        }

        while (pending.Count > 0)
        {
            (CfbStorage source, CfbStorage target) = pending.Pop();
            foreach (CfbEntry child in source.Entries)
            {
                CopyEntry(child, target, pending, reporter);
            }
        }
    }

    private static void CopyEntry(
        CfbEntry source,
        CfbStorage target,
        Stack<(CfbStorage Source, CfbStorage Target)> pending,
        DiagnosticsReporter reporter)
    {
        CfbEntry copy;
        try
        {
            if (source is CfbStorage storage)
            {
                CfbStorage added = target.AddStorage(source.Name);
                pending.Push((storage, added));
                copy = added;
            }
            else
            {
                CfbStreamEntry added = target.AddStream(source.Name);
                added.SetContent(new EntryContent((CfbStreamEntry)source));
                copy = added;
            }
        }
        catch (ArgumentException)
        {
            // The name is taken by a stream that is written, or the compound file cannot hold it.
            if (reporter.IsEnabled(DiagnosticDescriptors.ContentNotConvertible))
            {
                reporter.Report(
                    DiagnosticDescriptors.ContentNotConvertible,
                    new DiagnosticLocation(PartName: source.Name),
                    [new("kind", source is CfbStorage ? "Storage" : "Stream"), new("name", MessageText.Sanitize(source.Name))],
                    source.Name);
            }

            return;
        }

        copy.ClassId = source.ClassId;
        copy.StateBits = source.StateBits;
        copy.CreationTimeUtc = source.CreationTimeUtc;
        copy.ModifiedTimeUtc = source.ModifiedTimeUtc;
    }

    /// <summary>The content of a stream of the file that was read, seen as a blob source: nothing is copied before the writer reads it.</summary>
    private sealed class EntryContent : IBlobSource
    {
        private readonly CfbStreamEntry _entry;

        public EntryContent(CfbStreamEntry entry)
        {
            _entry = entry;
        }

        public long Length => _entry.Length;

        public Stream OpenRead()
        {
            return _entry.OpenRead();
        }
    }
}
