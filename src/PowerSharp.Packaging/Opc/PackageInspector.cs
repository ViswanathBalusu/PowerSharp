// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Tells what a package is without loading the document model (spec 06 section 4.20, FR-PKG-460 to FR-PKG-462): its format, conformance
/// class, parts with sizes and compression methods, external relationships, signature presence, Zip64 use, recovery flag and the
/// diagnostics that were reported on the way, for ZIP archives, flat OPC documents and compound files.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is read.</b> A ZIP archive is read through its end records, its central directory, the first 30 bytes of each local header,
/// <c>[Content_Types].xml</c> and the relationships parts, which is what opening an <see cref="OpcPackage"/> reads and nothing more: no part
/// content is read, the main part's root element included (FR-PKG-461). For that reason <see cref="PackageInfo.Conformance"/> follows the
/// type of the main document relationship alone, and <see cref="PackageInfo.HasSignatures"/> follows the relationships of the signature
/// origin part. A compound file is read through its header, FAT and directory, and no stream content is read. A flat OPC document has no
/// directory: its parts are inline, so the document is read once from start to end by <see cref="FlatOpcReader"/>, which keeps the content of the
/// parts in the blob store of the package without parsing it, and the sizes are those of the parts it made. Inputs of other kinds, archives that
/// are not OPC packages (OpenDocument, Keynote and other ZIP files) and compound files are classified by <see cref="FormatDetector"/>, which
/// sniffs the first 64 KiB and may read at most 1 MiB of the structure beyond (FR-PKG-401); the listing of such an archive is the item list of
/// its directory, and that of a compound file is its stream tree.
/// </para>
/// <para>
/// <b>Failures.</b> A ZIP archive that cannot be read even with recovery, a spanned archive, a compound file that is not valid, a flat OPC
/// document that is not well-formed XML and every exceeded limit throw the exceptions that opening the container throws
/// (<see cref="CorruptDocumentException"/>, <see cref="UnsupportedFormatException"/>, <see cref="ResourceLimitExceededException"/>). An input
/// that is not a container at all, or is empty, is not a failure: the result names what it is (<see cref="DetectedFormat.Unknown"/> when
/// nothing is known) and has no parts.
/// </para>
/// </remarks>
public static class PackageInspector
{
    private const uint ZipLocalHeaderSignature = 0x04034B50;
    private const uint ZipEndRecordSignature = 0x06054B50;
    private const uint ZipSpanMarkerSignature = 0x08074B50;

    /// <summary>
    /// Inspects a package (FR-PKG-460).
    /// </summary>
    /// <param name="seekableSource">
    /// The input, readable and seekable, whose first byte is at position 0. It is read from position 0 and its position is restored when the
    /// method returns; it is not closed. Nothing else may use it meanwhile.
    /// </param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="PackageInspectOptions.Default"/>.</param>
    /// <param name="cancellationToken">A token that cancels the inspection.</param>
    /// <returns>What was found out about the input.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="seekableSource"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought, or <paramref name="options"/> is invalid.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    /// <exception cref="UnsupportedFormatException">The archive is spanned or split (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">The structure of the container is damaged and cannot be recovered (PS0610, PS0671).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static PackageInfo Inspect(Stream seekableSource, PackageInspectOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        if (!seekableSource.CanRead || !seekableSource.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(seekableSource));
        }

        PackageInspectOptions effective = options ?? PackageInspectOptions.Default;
        effective.Validate();

        var collected = new CollectingDiagnosticsSink();
        DiagnosticsOptions diagnostics = effective.Diagnostics with { Sink = DiagnosticsSinks.Composite(collected, effective.Diagnostics.Sink) };
        using var scope = new OperationScope(effective.Limits, diagnostics.CreateReporter(), cancellation: cancellationToken);
        long origin = seekableSource.Position;
        PackageInfo info;
        try
        {
            info = scope.Run(s => InspectCore(seekableSource, effective, s));
        }
        finally
        {
            RestorePosition(seekableSource, origin);
        }

        return info with { Diagnostics = collected.Diagnostics };
    }

    /// <summary>
    /// Inspects a package inside an operation that the caller owns (FR-PKG-460, FR-PKG-462): what <see cref="Inspect(Stream, PackageInspectOptions?, CancellationToken)"/>
    /// does, for a caller that has an operation scope of its own, such as <c>Presentation.Inspect</c>, which inspects a document in its scope
    /// with its limits, clock, cancellation and diagnostics.
    /// </summary>
    /// <param name="seekableSource">
    /// The input, readable and seekable, whose first byte is at position 0. It is read from position 0 and its position is restored when the
    /// method returns; it is not closed.
    /// </param>
    /// <param name="scope">
    /// The operation: its limits bound the inspection and its reporter receives the diagnostics, which are therefore not in
    /// <see cref="PackageInfo.Diagnostics"/> (empty here). The operation is not completed.
    /// </param>
    /// <param name="sourceName">The file name or path of the input, or <see langword="null"/>; see <see cref="PackageInspectOptions.SourceName"/>.</param>
    /// <param name="recovery">When a damaged ZIP archive is rebuilt from its local file headers; see <see cref="PackageInspectOptions.Recovery"/>.</param>
    /// <returns>What was found out about the input.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="seekableSource"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="recovery"/> is not a member of <see cref="ZipRecoveryMode"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    /// <exception cref="UnsupportedFormatException">The archive is spanned or split (PS0605).</exception>
    /// <exception cref="CorruptDocumentException">The structure of the container is damaged and cannot be recovered (PS0610, PS0671).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static PackageInfo InspectWithin(Stream seekableSource, OperationScope scope, string? sourceName, ZipRecoveryMode recovery)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(scope);
        if (!Enum.IsDefined(recovery))
        {
            throw new ArgumentOutOfRangeException(nameof(recovery), recovery, "The recovery mode is not a member of ZipRecoveryMode.");
        }

        if (!seekableSource.CanRead || !seekableSource.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(seekableSource));
        }

        long origin = seekableSource.Position;
        try
        {
            return InspectCore(seekableSource, PackageInspectOptions.Default with { SourceName = sourceName, Recovery = recovery }, scope);
        }
        finally
        {
            RestorePosition(seekableSource, origin);
        }
    }

    private static PackageInfo InspectCore(Stream source, PackageInspectOptions options, OperationScope scope)
    {
        Span<byte> head = stackalloc byte[CfbConstants.Signature.Length];
        source.Position = 0;
        int length = source.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        ReadOnlySpan<byte> prefix = head[..length];
        if (length >= sizeof(uint) && IsZipSignature(BinaryPrimitives.ReadUInt32LittleEndian(prefix)))
        {
            return InspectZip(source, options, scope);
        }

        if (prefix.SequenceEqual(CfbConstants.Signature))
        {
            return InspectCompoundFile(source, options, scope);
        }

        DetectionResult detected = Detect(source, options, scope);
        if (detected.Container == ContainerKind.Xml && IsFlatOpcFormat(detected.Format))
        {
            return InspectFlatOpc(source, detected, scope);
        }

        return Describe(detected);
    }

    private static bool IsZipSignature(uint signature)
    {
        return signature is ZipLocalHeaderSignature or ZipEndRecordSignature or ZipSpanMarkerSignature;
    }

    // The formats that the XML classifier gives to a flat OPC document: the presentation form, and what the progid or the main part of a
    // Word or Excel document or another OOXML document makes of it.
    private static bool IsFlatOpcFormat(DetectedFormat format)
    {
        return format is DetectedFormat.FlatOpcPresentation or DetectedFormat.Docx or DetectedFormat.Xlsx or DetectedFormat.OtherOoxml;
    }

    private static DetectionResult Detect(Stream source, PackageInspectOptions options, OperationScope scope)
    {
        source.Position = 0;
        return FormatDetector.Detect(source, options.SourceName, scope);
    }

    private static PackageInfo Describe(DetectionResult detected)
    {
        return new PackageInfo
        {
            Format = detected.Format,
            Container = detected.Container,
            Confidence = detected.Confidence,
            IsEncrypted = detected.IsEncrypted,
        };
    }

    private static void RestorePosition(Stream source, long origin)
    {
        try
        {
            if (source.Position != origin)
            {
                source.Position = origin;
            }
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException)
        {
            // A stream that was usable a moment ago and is not now: there is nothing left to restore.
        }
    }

    // ------------------------------------------------------------------ ZIP

    private static PackageInfo InspectZip(Stream source, PackageInspectOptions options, OperationScope scope)
    {
        var directory = ZipDirectory.Scan(source, new ZipReadOptions { Recovery = options.Recovery }, scope);
        bool usesZip64 = directory.EndRecords.UsesZip64 || AnyEntryUsesZip64(directory);
        return HasContentTypesItem(directory)
            ? InspectOpcArchive(source, directory, usesZip64, options, scope)
            : InspectPlainArchive(source, directory, usesZip64, options, scope);
    }

    private static bool AnyEntryUsesZip64(ZipDirectory directory)
    {
        foreach (ZipEntryInfo entry in directory.Entries)
        {
            if (entry.UsesZip64)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasContentTypesItem(ZipDirectory directory)
    {
        foreach (ZipEntryInfo entry in directory.Entries)
        {
            if (!entry.IsDirectory && ZipPartMapper.IsContentTypesItem(entry.Name))
            {
                return true;
            }
        }

        return false;
    }

    private static PackageInfo InspectOpcArchive(Stream source, ZipDirectory directory, bool usesZip64, PackageInspectOptions options, OperationScope scope)
    {
        using var package = OpcPackage.OpenScanned(source, directory, new PackageReadOptions { Recovery = options.Recovery }, scope);
        PackageSummary summary = Summarize(package, scope);
        string? mainType = summary.MainContentType;
        DetectedFormat format;
        DetectionConfidence confidence;
        bool encrypted = false;
        if (FindMainRelationship(package.Relationships) is null)
        {
            // An OPC package that names no main document: what else it may be (OpenDocument, Keynote) is the detector's to say.
            DetectionResult detected = Detect(source, options, scope);
            format = detected.Format;
            confidence = detected.Confidence;
            encrypted = detected.IsEncrypted;
        }
        else
        {
            format = mainType is null ? DetectedFormat.OtherOoxml : ZipClassifier.FormatOfMainContentType(mainType);
            confidence = mainType is null ? DetectionConfidence.High : DetectionConfidence.Certain;
        }

        return new PackageInfo
        {
            Format = format,
            Container = ContainerKind.Zip,
            Confidence = confidence,
            IsEncrypted = encrypted,
            OpcFormat = PackageFormat.Zip,
            Conformance = summary.Conformance,
            MainPartContentType = mainType,
            Parts = summary.Parts,
            ExternalRelationships = summary.ExternalRelationships,
            HasSignatures = summary.HasSignatures,
            UsesZip64 = usesZip64,
            WasRecovered = directory.WasRecovered,
        };
    }

    // What the model of an opened package says; the same for a ZIP archive and a flat OPC document. Only relationships parts are read.
    private static PackageSummary Summarize(OpcPackage package, OperationScope scope)
    {
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();
        var parts = new List<PackagePartInfo>(package.Parts.Count);
        var external = new List<PackageExternalRelationship>();
        AddExternal(external, package.Relationships, null);
        foreach (OpcPart part in package.Parts)
        {
            checkpoint.Tick();
            parts.Add(Describe(part));
            AddExternal(external, part.Relationships, part.Name.Value);
        }

        return new PackageSummary(
            parts,
            external,
            MainContentType(package.Relationships, name => package.GetPart(name)?.ContentType),
            HasSignatureStructure(package.Relationships, name => package.GetPart(name) is not null, name => package.GetPart(name)?.Relationships),
            ConformanceDetector.DetectFromRelationships(package.Relationships));
    }

    private sealed record PackageSummary(
        List<PackagePartInfo> Parts,
        List<PackageExternalRelationship> ExternalRelationships,
        string? MainContentType,
        bool HasSignatures,
        ConformanceClass Conformance);

    private static PackagePartInfo Describe(OpcPart part)
    {
        switch (part.Content)
        {
            case SourceEntryContent entry:
                return new PackagePartInfo(part.Name.Value, part.ContentType, entry.Entry.CompressedSize, entry.Entry.UncompressedSize, MethodOf(entry.Entry.Method));
            case InterleavedContent interleaved:
                {
                    long compressed = 0;
                    PackageCompressionMethod method = MethodOf(interleaved.Part.Pieces[0].Method);
                    foreach (ZipEntryInfo piece in interleaved.Part.Pieces)
                    {
                        compressed = piece.CompressedSize > long.MaxValue - compressed ? long.MaxValue : compressed + piece.CompressedSize;
                        if (MethodOf(piece.Method) != method)
                        {
                            method = PackageCompressionMethod.Other;
                        }
                    }

                    return new PackagePartInfo(part.Name.Value, part.ContentType, compressed, interleaved.Part.Length, method);
                }

            default:
                // A package that was only read has no other content; a part that was written has no source size.
                long size = part.Length ?? 0;
                return new PackagePartInfo(part.Name.Value, part.ContentType, size, size, PackageCompressionMethod.None);
        }
    }

    private static PackageCompressionMethod MethodOf(ushort zipMethod)
    {
        return zipMethod switch
        {
            0 => PackageCompressionMethod.None,
            8 => PackageCompressionMethod.Deflate,
            9 => PackageCompressionMethod.Deflate64,
            _ => PackageCompressionMethod.Other,
        };
    }

    // An archive that is not an OPC package: its readable items, as the directory lists them.
    private static PackageInfo InspectPlainArchive(Stream source, ZipDirectory directory, bool usesZip64, PackageInspectOptions options, OperationScope scope)
    {
        var validity = ZipEntryValidity.Evaluate(source, scope, directory);
        var parts = new List<PackagePartInfo>();
        for (int i = 0; i < directory.Entries.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            if (validity.Entries[i].IsReadable)
            {
                parts.Add(new PackagePartInfo(entry.Name, null, entry.CompressedSize, entry.UncompressedSize, MethodOf(entry.Method)));
            }
        }

        DetectionResult detected = Detect(source, options, scope);
        return new PackageInfo
        {
            Format = detected.Format,
            Container = ContainerKind.Zip,
            Confidence = detected.Confidence,
            IsEncrypted = detected.IsEncrypted,
            Parts = parts,
            UsesZip64 = usesZip64,
            WasRecovered = directory.WasRecovered,
        };
    }

    // ------------------------------------------------------------------ compound files

    private static PackageInfo InspectCompoundFile(Stream source, PackageInspectOptions options, OperationScope scope)
    {
        DetectionResult detected = Detect(source, options, scope);
        source.Position = 0;
        using var file = CompoundFile.Open(source, scope);
        var parts = new List<PackagePartInfo>();
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();

        // Depth first in directory order; an explicit stack, because the nesting of a hostile file is only bounded by its entry count.
        var pending = new Stack<(CfbEntry Entry, string Path)>();
        PushChildren(pending, file.Root, string.Empty);
        while (pending.Count > 0)
        {
            checkpoint.Tick();
            (CfbEntry entry, string path) = pending.Pop();
            if (entry is CfbStorage storage)
            {
                PushChildren(pending, storage, path);
            }
            else if (entry is CfbStreamEntry stream)
            {
                long size = stream.Length;
                parts.Add(new PackagePartInfo(path, null, size, size, PackageCompressionMethod.None));
            }
        }

        return new PackageInfo
        {
            Format = detected.Format,
            Container = ContainerKind.Cfb,
            Confidence = detected.Confidence,
            IsEncrypted = detected.IsEncrypted,
            Parts = parts,
        };
    }

    private static void PushChildren(Stack<(CfbEntry Entry, string Path)> pending, CfbStorage storage, string path)
    {
        IReadOnlyList<CfbEntry> children = storage.Entries;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            pending.Push((children[i], path + "/" + children[i].Name));
        }
    }

    // ------------------------------------------------------------------ flat OPC

    private static PackageInfo InspectFlatOpc(Stream source, DetectionResult detected, OperationScope scope)
    {
        // A flat OPC document has no directory: its parts are inline, so it is read once from start to end by the reader of the model, which
        // keeps the content in the blob store of the package (the parts are never parsed here), and the sizes are those of the parts it made.
        source.Position = 0;
        using OpcPackage package = FlatOpcReader.Read(source, PackageReadOptions.Default, scope);
        PackageSummary summary = Summarize(package, scope);
        return new PackageInfo
        {
            Format = detected.Format,
            Container = ContainerKind.Xml,
            Confidence = detected.Confidence,
            OpcFormat = PackageFormat.FlatOpc,
            Conformance = summary.Conformance,
            MainPartContentType = summary.MainContentType,
            Parts = summary.Parts,
            ExternalRelationships = summary.ExternalRelationships,
            HasSignatures = summary.HasSignatures,
        };
    }

    // ------------------------------------------------------------------ shared rules

    private static void AddExternal(List<PackageExternalRelationship> list, RelationshipCollection relationships, string? source)
    {
        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.External)
            {
                list.Add(new PackageExternalRelationship(source, relationship.Id, relationship.Type, relationship.Target));
            }
        }
    }

    // The first internal package relationship of the officeDocument type, in either spelling, as the detector and the conformance rule find it.
    private static Relationship? FindMainRelationship(RelationshipCollection packageRelationships)
    {
        foreach (Relationship relationship in packageRelationships)
        {
            string type = relationship.OriginalType ?? relationship.Type;
            if (relationship.TargetMode == TargetMode.Internal
                && (type == ZipClassifier.OfficeDocumentRelationshipType || type == ZipClassifier.StrictOfficeDocumentRelationshipType))
            {
                return relationship;
            }
        }

        return null;
    }

    private static string? MainContentType(RelationshipCollection packageRelationships, Func<PartName, string?> contentTypeOf)
    {
        return FindMainRelationship(packageRelationships) is { ResolvedTarget: { } target } ? contentTypeOf(target) : null;
    }

    // A signature structure: an internal package relationship of the origin type to an existing part, whose own relationships have an internal
    // relationship of the signature type to an existing part. Only relationships are looked at, never a signature part.
    private static bool HasSignatureStructure(RelationshipCollection packageRelationships, Func<PartName, bool> exists, Func<PartName, RelationshipCollection?> relationshipsOf)
    {
        foreach (Relationship origin in packageRelationships.GetByType(PackageSignatureInfo.OriginRelationshipType))
        {
            if (origin.TargetMode != TargetMode.Internal || origin.ResolvedTarget is not { } originName || !exists(originName)
                || relationshipsOf(originName) is not { } originRelationships)
            {
                continue;
            }

            foreach (Relationship signature in originRelationships.GetByType(PackageSignatureInfo.SignatureRelationshipType))
            {
                if (signature.TargetMode == TargetMode.Internal && signature.ResolvedTarget is { } signatureName && exists(signatureName))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
