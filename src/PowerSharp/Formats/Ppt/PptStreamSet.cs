// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// A root stream or storage of a PPT compound file that chapter 22 does not map, kept as it was read so that the writer re-emits it
/// unchanged with its name and class identifier (FR-PPT-004, FR-PPT-006).
/// </summary>
/// <remarks>
/// <see cref="Entry"/> is the entry of the opened compound file: a stream reads its bytes lazily from the source of the file, and a
/// storage keeps its whole subtree with the class identifier, state bits and times of every entry below it. It is valid until the
/// compound file is disposed.
/// </remarks>
/// <param name="Entry">The preserved stream or storage.</param>
internal sealed record PptPreservedPart(CfbEntry Entry)
{
    /// <summary>Gets the name of the part in the root storage, with its leading control characters.</summary>
    internal string Name => Entry.Name;

    /// <summary>Gets the class identifier of the part; <see cref="Guid.Empty"/> when it has none (FR-PPT-004).</summary>
    internal Guid ClassId => Entry.ClassId;

    /// <summary>Gets a value indicating whether the part is a storage with entries of its own, as opposed to a stream.</summary>
    internal bool IsStorage => Entry is CfbStorage;
}

/// <summary>
/// The streams of a PowerPoint 97-2003 compound file as chapter 22 maps them: the <c>PowerPoint Document</c>, <c>Current User</c>,
/// <c>Pictures</c> and property-set streams of the root storage, and everything else in the root storage as preserved parts
/// (spec 22 section 4.1, FR-PPT-001, FR-PPT-003, FR-PPT-004, FR-PPT-006).
/// </summary>
/// <remarks>
/// <para>
/// The set is built from an opened <see cref="CompoundFile"/> by looking up the five names of [MS-PPT] section 2.1 in the root storage; the
/// names are compared as the compound file format compares them, so case does not matter. It reads no stream content and no sector
/// chain (the length of a stream is not asked for either): opening a presentation only to read its properties, or only to decide what it
/// is, costs the directory the compound file already read (NFR-PPT-004). The caller reads the streams through <see cref="OpenPictures"/>
/// and the entries when it needs them.
/// </para>
/// <para>
/// A file without a <c>PowerPoint Document</c> stream is no presentation and fails with <c>CorruptDocumentException</c>. The other four
/// streams are optional here: <c>Pictures</c> is absent when the presentation has no pictures (FR-PPT-003; <see cref="OpenPictures"/>
/// then reads as an empty stream and nothing is reported), the two property sets are absent when it has no document properties, and a
/// missing <c>Current User</c> stream is a case of its own, the recovery scan of FR-PPT-026, that the user-edit reader of S22.02
/// decides on; here it is only <see langword="null"/>. A name that is a storage instead of a stream counts as absent for the mapped
/// streams, and the storage is preserved like any other entry that is not mapped.
/// </para>
/// <para>
/// Every other entry of the root storage, in the order of the storage, is a <see cref="PptPreservedPart"/>: <c>_signatures</c>,
/// <c>_xmlsignatures</c>, <c>MsoDataStore</c> (kept until its structure is confirmed, FR-PPT-006), further property sets, OLE streams and
/// whatever a producer added. The set does not own the compound file or its stream; the entries are valid for as long as the caller keeps
/// the file open. The class identifier of the root storage is exposed as <see cref="RootClassId"/> so that a round trip can keep it.
/// </para>
/// </remarks>
internal sealed class PptStreamSet
{
    /// <summary>The name of the stream that holds the records of the presentation ([MS-PPT] 2.1.2).</summary>
    internal const string PowerPointDocumentName = "PowerPoint Document";

    /// <summary>The name of the stream that holds the CurrentUserAtom ([MS-PPT] 2.1.1).</summary>
    internal const string CurrentUserName = "Current User";

    /// <summary>The name of the stream that holds the picture blips ([MS-PPT] 2.1.3).</summary>
    internal const string PicturesName = "Pictures";

    /// <summary>The name of the summary information property set: U+0005 and <c>SummaryInformation</c> ([MS-PPT] 2.1.4).</summary>
    internal const string SummaryInformationName = "\u0005SummaryInformation";

    /// <summary>The name of the document summary information property set: U+0005 and <c>DocumentSummaryInformation</c> ([MS-PPT] 2.1.5).</summary>
    internal const string DocumentSummaryInformationName = "\u0005DocumentSummaryInformation";

    /// <summary>The name of the storage that holds the custom XML data store items (FR-PPT-006); it is preserved, not mapped.</summary>
    internal const string MsoDataStoreName = "MsoDataStore";

    private PptStreamSet(
        CompoundFile file,
        DocumentFormat format,
        CfbStreamEntry powerPointDocument,
        CfbStreamEntry? currentUser,
        CfbStreamEntry? pictures,
        CfbStreamEntry? summaryInformation,
        CfbStreamEntry? documentSummaryInformation,
        IReadOnlyList<PptPreservedPart> preservedParts,
        CfbStorage? msoDataStore)
    {
        MsoDataStore = msoDataStore;
        File = file;
        Format = format;
        PowerPointDocument = powerPointDocument;
        CurrentUser = currentUser;
        Pictures = pictures;
        SummaryInformation = summaryInformation;
        DocumentSummaryInformation = documentSummaryInformation;
        PreservedParts = preservedParts;
    }

    /// <summary>Gets the opened compound file the set was built from; its owner disposes it.</summary>
    internal CompoundFile File { get; }

    /// <summary>Gets the format of the presentation: <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/> (FR-PPT-001).</summary>
    internal DocumentFormat Format { get; }

    /// <summary>Gets the class identifier of the root storage, <see cref="Guid.Empty"/> when it has none, so that the writer can keep it (FR-PPT-005).</summary>
    internal Guid RootClassId => File.Root.ClassId;

    /// <summary>Gets the <c>PowerPoint Document</c> stream: the persist objects, the user edits and the persist directories.</summary>
    internal CfbStreamEntry PowerPointDocument { get; }

    /// <summary>Gets the <c>Current User</c> stream, or <see langword="null"/> when the file has none (recovery is FR-PPT-026).</summary>
    internal CfbStreamEntry? CurrentUser { get; }

    /// <summary>Gets the <c>Pictures</c> stream, or <see langword="null"/> when the presentation has no pictures (FR-PPT-003).</summary>
    internal CfbStreamEntry? Pictures { get; }

    /// <summary>Gets or sets the plaintext of the <c>Pictures</c> stream of an encrypted file, which <see cref="OpenPictures"/> then reads (FR-SEC-075); <see langword="null"/> for a file that is not encrypted.</summary>
    internal byte[]? DecryptedPictures { get; set; }

    /// <summary>Gets the <c>\u0005SummaryInformation</c> property set, or <see langword="null"/> when the file has none (FR-PPT-003).</summary>
    internal CfbStreamEntry? SummaryInformation { get; }

    /// <summary>Gets the <c>\u0005DocumentSummaryInformation</c> property set, or <see langword="null"/> when the file has none (FR-PPT-003).</summary>
    internal CfbStreamEntry? DocumentSummaryInformation { get; }

    /// <summary>Gets the root entries that chapter 22 does not map, in the order of the root storage (FR-PPT-004).</summary>
    internal IReadOnlyList<PptPreservedPart> PreservedParts { get; }

    /// <summary>
    /// Gets the <c>MsoDataStore</c> storage, or <see langword="null"/> when the file has none. It is also one of the
    /// <see cref="PreservedParts"/>: its items are mapped to custom XML parts only once their structure is confirmed (FR-PPT-006).
    /// </summary>
    internal CfbStorage? MsoDataStore { get; }

    /// <summary>
    /// Builds the set from the root storage of an opened compound file, taking the format from the extension of the path the file was
    /// loaded from (FR-PPT-001).
    /// </summary>
    /// <param name="file">The opened compound file. It stays open and owned by the caller.</param>
    /// <param name="path">The path or file name the presentation was loaded from, or <see langword="null"/> when it was loaded from a stream, which gives <see cref="DocumentFormat.Ppt"/>.</param>
    /// <param name="reporter">The reporter of the load operation, which sees the failure before it is thrown.</param>
    /// <returns>The set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The root storage has no <c>PowerPoint Document</c> stream.</exception>
    internal static PptStreamSet Open(CompoundFile file, string? path, DiagnosticsReporter reporter)
    {
        return Open(file, PptFormatDetection.FromPath(path), reporter);
    }

    /// <summary>Builds the set from the root storage of an opened compound file for a given format.</summary>
    /// <param name="file">The opened compound file. It stays open and owned by the caller.</param>
    /// <param name="format">The format of the presentation: <see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/>.</param>
    /// <param name="reporter">The reporter of the load operation, which sees the failure before it is thrown.</param>
    /// <returns>The set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not one of the three PPT formats.</exception>
    /// <exception cref="ObjectDisposedException">The compound file was disposed.</exception>
    /// <exception cref="CorruptDocumentException">The root storage has no <c>PowerPoint Document</c> stream.</exception>
    internal static PptStreamSet Open(CompoundFile file, DocumentFormat format, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!PptFormatDetection.IsPptFamily(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "The format is not a PowerPoint 97-2003 binary format.");
        }

        CfbStorage root = file.Root;
        CfbStreamEntry? document = root.GetStream(PowerPointDocumentName);
        if (document is null)
        {
            ThrowMissingDocumentStream(reporter);
        }

        CfbStreamEntry? currentUser = root.GetStream(CurrentUserName);
        CfbStreamEntry? pictures = root.GetStream(PicturesName);
        CfbStreamEntry? summary = root.GetStream(SummaryInformationName);
        CfbStreamEntry? documentSummary = root.GetStream(DocumentSummaryInformationName);

        var preserved = new List<PptPreservedPart>();
        foreach (CfbEntry entry in root.Entries)
        {
            if (!IsMapped(entry, document, currentUser, pictures, summary, documentSummary))
            {
                preserved.Add(new PptPreservedPart(entry));
            }
        }

        return new PptStreamSet(file, format, document, currentUser, pictures, summary, documentSummary, preserved, root.GetStorage(MsoDataStoreName));
    }

    /// <summary>
    /// Opens the <c>Pictures</c> stream for reading. A presentation without pictures has no such stream, and that is not an error: it reads
    /// as an empty stream (FR-PPT-003).
    /// </summary>
    /// <returns>A new, read-only, seekable stream at position 0; the caller disposes it.</returns>
    /// <exception cref="ObjectDisposedException">The compound file was disposed.</exception>
    /// <exception cref="CorruptDocumentException">The sector chain of the stream is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream is larger than <c>MaxCfbStreamBytes</c> (PS0511).</exception>
    internal Stream OpenPictures()
    {
        return DecryptedPictures is { } plain ? new MemoryStream(plain, writable: false) : Pictures is null ? new MemoryStream([], writable: false) : Pictures.OpenRead();
    }

    private static bool IsMapped(
        CfbEntry entry,
        CfbStreamEntry document,
        CfbStreamEntry? currentUser,
        CfbStreamEntry? pictures,
        CfbStreamEntry? summary,
        CfbStreamEntry? documentSummary)
    {
        return ReferenceEquals(entry, document)
            || ReferenceEquals(entry, currentUser)
            || ReferenceEquals(entry, pictures)
            || ReferenceEquals(entry, summary)
            || ReferenceEquals(entry, documentSummary);
    }

    // The registry has no code for a compound file without a PowerPoint Document stream. PS0610, the corrupt-package code of the
    // packaging layer, is the closest registered one (the ODF reader uses it for a package without content.xml); its descriptor lives in
    // that assembly, so the code is parsed here.
    [DoesNotReturn]
    private static void ThrowMissingDocumentStream(DiagnosticsReporter reporter)
    {
        var code = DiagnosticCode.Parse("PS0610", CultureInfo.InvariantCulture);
        PptErrors.ThrowCorrupt(
            reporter,
            code,
            DiagnosticCategory.SourceCorruption,
            "The compound file has no 'PowerPoint Document' stream, so it is not a PowerPoint 97-2003 presentation.",
            PowerPointDocumentName);
    }
}
