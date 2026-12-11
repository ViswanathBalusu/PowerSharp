// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// Classifies compound files by the streams below their root storage (spec 06 section 6.12, FR-PKG-401 and FR-PKG-406): PowerPoint
/// 97 to 2003 presentations, PowerPoint 95, encrypted OOXML packages, Word and Excel documents, and other compound files.
/// </summary>
/// <remarks>
/// <para>
/// The rules, in this order: a <c>PowerPoint Document</c> stream with a <c>Current User</c> stream is a PPT, and it is an encrypted one
/// (<see cref="DetectedFormat.EncryptedPpt"/>) when the header token of the CurrentUserAtom, the four bytes at offset 12 of the
/// stream, is 0xF3D1C4DF (0xE391C05F says plain); a <c>PowerPoint Document</c> stream without <c>Current User</c> is PowerPoint 95; the
/// streams <c>EncryptionInfo</c> and <c>EncryptedPackage</c> make an encrypted OOXML package, with the version of the EncryptionInfo
/// stream (its first two 16-bit fields) as evidence; <c>WordDocument</c> is a Word document and <c>Workbook</c> or <c>Book</c> an Excel
/// workbook; any other compound file is <see cref="DetectedFormat.OtherCfb"/>. Names are compared as the format compares them (case-insensitive).
/// </para>
/// <para>
/// A PowerPoint 95 file is only recognized by the missing <c>Current User</c> stream. Spec 06 section 6.12 also names "a pre-97
/// document container version", for which no signature is specified; it is verified on corpus files by T22.24.01 (FR-PPT-380, D-053),
/// and the signature is added here when it is known.
/// </para>
/// <para>
/// The classifier reads at most the first 64 KiB of the input and, when the input can seek, at most 1 MiB beyond that (<see
/// cref="CfbProbe"/>); a file whose structure does not fit, or is damaged, gets no opinion and the detector reports
/// <see cref="DetectedFormat.OtherCfb"/> with low confidence. It never reports to the caller's diagnostics: the reader of the format
/// does when the file is opened.
/// </para>
/// </remarks>
internal sealed class CfbClassifier : IContainerClassifier
{
    internal const uint CurrentUserPlainToken = 0xE391C05F;
    internal const uint CurrentUserEncryptedToken = 0xF3D1C4DF;

    private const string PowerPointDocumentName = "PowerPoint Document";
    private const string CurrentUserName = "Current User";
    private const string EncryptionInfoName = "EncryptionInfo";
    private const string EncryptedPackageName = "EncryptedPackage";
    private const string WordDocumentName = "WordDocument";
    private const string WorkbookName = "Workbook";
    private const string BookName = "Book";

    // The CurrentUserAtom: an 8-byte record header, the 4-byte size, then the header token.
    private const int CurrentUserTokenOffset = 12;
    private const int CurrentUserPrefixLength = CurrentUserTokenOffset + sizeof(uint);

    /// <inheritdoc />
    public ContainerKind Container => ContainerKind.Cfb;

    /// <inheritdoc />
    public DetectionResult? Classify(DetectionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        CfbProbe probe;
        Dictionary<string, CfbDirectoryEntry> entries;
        try
        {
            probe = CfbProbe.Open(context);
            entries = probe.ReadRootEntries();
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("the compound file directory could not be read (" + Describe(exception) + ")");
            return null;
        }

        context.AddEvidence(string.Create(
            CultureInfo.InvariantCulture,
            $"read the compound file directory: {entries.Count} entries below the root storage, {probe.ExtraBytesRead} bytes read beyond the prefix"));
        return Classify(context, probe, entries);
    }

    private static DetectionResult Classify(DetectionContext context, CfbProbe probe, Dictionary<string, CfbDirectoryEntry> entries)
    {
        if (TryGetStream(entries, PowerPointDocumentName, out _))
        {
            return ClassifyPowerPoint(context, probe, entries);
        }

        if (TryGetStream(entries, EncryptionInfoName, out CfbDirectoryEntry? info) && TryGetStream(entries, EncryptedPackageName, out _))
        {
            return ClassifyEncryptedPackage(context, probe, info);
        }

        if (TryGetStream(entries, WordDocumentName, out _))
        {
            context.AddEvidence("stream 'WordDocument'");
            return context.Result(DetectedFormat.Doc, ContainerKind.Cfb, DetectionConfidence.Certain);
        }

        if (TryGetStream(entries, WorkbookName, out _) || TryGetStream(entries, BookName, out _))
        {
            context.AddEvidence("stream 'Workbook' or 'Book'");
            return context.Result(DetectedFormat.Xls, ContainerKind.Cfb, DetectionConfidence.Certain);
        }

        context.AddEvidence("no 'PowerPoint Document', 'EncryptionInfo' with 'EncryptedPackage', 'WordDocument', 'Workbook' or 'Book' stream");
        return context.Result(DetectedFormat.OtherCfb, ContainerKind.Cfb, DetectionConfidence.High);
    }

    private static DetectionResult ClassifyPowerPoint(DetectionContext context, CfbProbe probe, Dictionary<string, CfbDirectoryEntry> entries)
    {
        if (!TryGetStream(entries, CurrentUserName, out CfbDirectoryEntry? currentUser))
        {
            context.AddEvidence("stream 'PowerPoint Document' without a 'Current User' stream: PowerPoint 95");
            return context.Result(DetectedFormat.Ppt95, ContainerKind.Cfb, DetectionConfidence.High);
        }

        context.AddEvidence("streams 'PowerPoint Document' and 'Current User'");
        Span<byte> head = stackalloc byte[CurrentUserPrefixLength];
        int read = TryReadStreamStart(context, probe, currentUser, head);
        if (read < CurrentUserPrefixLength)
        {
            context.AddEvidence("the header token of 'Current User' could not be read; assuming a plain presentation");
            return context.Result(DetectedFormat.Ppt, ContainerKind.Cfb, DetectionConfidence.High);
        }

        uint token = BinaryPrimitives.ReadUInt32LittleEndian(head[CurrentUserTokenOffset..]);
        switch (token)
        {
            case CurrentUserEncryptedToken:
                context.AddEvidence("CurrentUserAtom header token 0xF3D1C4DF: encrypted");
                return context.Result(DetectedFormat.EncryptedPpt, ContainerKind.Cfb, DetectionConfidence.Certain, isEncrypted: true);
            case CurrentUserPlainToken:
                context.AddEvidence("CurrentUserAtom header token 0xE391C05F: not encrypted");
                return context.Result(DetectedFormat.Ppt, ContainerKind.Cfb, DetectionConfidence.Certain);
            default:
                context.AddEvidence(string.Create(CultureInfo.InvariantCulture, $"CurrentUserAtom header token 0x{token:X8} is not a known token; assuming a plain presentation"));
                return context.Result(DetectedFormat.Ppt, ContainerKind.Cfb, DetectionConfidence.High);
        }
    }

    private static DetectionResult ClassifyEncryptedPackage(DetectionContext context, CfbProbe probe, CfbDirectoryEntry info)
    {
        context.AddEvidence("streams 'EncryptionInfo' and 'EncryptedPackage'");
        Span<byte> head = stackalloc byte[2 * sizeof(ushort)];
        DetectionConfidence confidence = DetectionConfidence.Certain;
        if (TryReadStreamStart(context, probe, info, head) == head.Length)
        {
            ushort major = BinaryPrimitives.ReadUInt16LittleEndian(head);
            ushort minor = BinaryPrimitives.ReadUInt16LittleEndian(head[sizeof(ushort)..]);
            string kind = DescribeEncryptionVersion(major, minor);
            context.AddEvidence(string.Create(CultureInfo.InvariantCulture, $"EncryptionInfo version {major}.{minor} ({kind})"));
        }
        else
        {
            context.AddEvidence("the version of 'EncryptionInfo' could not be read");
            confidence = DetectionConfidence.High;
        }

        return context.Result(DetectedFormat.EncryptedOoxml, ContainerKind.Cfb, confidence, isEncrypted: true);
    }

    // [MS-OFFCRYPTO] section 2.3.4: standard encryption is version 2, 3 or 4 with minor 2, extensible is 3 or 4 with minor 3, agile is 4.4.
    private static string DescribeEncryptionVersion(ushort major, ushort minor)
    {
        return (major, minor) switch
        {
            (4, 4) => "agile",
            (2 or 3 or 4, 2) => "standard",
            (3 or 4, 3) => "extensible",
            _ => "unrecognized",
        };
    }

    // The first bytes of a stream, or -1 when the structure does not allow reading them (recorded as evidence).
    private static int TryReadStreamStart(DetectionContext context, CfbProbe probe, CfbDirectoryEntry entry, Span<byte> destination)
    {
        try
        {
            return probe.ReadStreamStart(entry, destination);
        }
        catch (Exception exception) when (IsStructureFailure(exception))
        {
            context.AddEvidence("stream " + CfbProbe.Quote(entry.Name) + " could not be read (" + Describe(exception) + ")");
            return -1;
        }
    }

    private static bool TryGetStream(Dictionary<string, CfbDirectoryEntry> entries, string name, [NotNullWhen(true)] out CfbDirectoryEntry? entry)
    {
        return entries.TryGetValue(name, out entry) && entry.IsStream;
    }

    // What a damaged or hostile structure raises inside the probe. Cancellation and exhaustion of memory are not part of it.
    private static bool IsStructureFailure(Exception exception)
    {
        return exception is not (OperationCanceledException or OutOfMemoryException);
    }

    private static string Describe(Exception exception)
    {
        return exception is InvalidDataException or CorruptDocumentException ? exception.Message : exception.GetType().Name;
    }
}
