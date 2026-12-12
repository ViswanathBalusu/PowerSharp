// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Irm;

/// <summary>What <see cref="IrmDetector"/> found that makes a compound file rights managed (FR-SEC-200).</summary>
internal enum IrmEvidence
{
    /// <summary>The compound file is not rights managed.</summary>
    None = 0,

    /// <summary>The root has the <c>\011DRMContent</c> stream, which holds the rights-managed content.</summary>
    DrmContentStream,

    /// <summary>The data-space map routes a stream to a data space whose transform is the rights-management transform.</summary>
    DrmDataSpace,

    /// <summary>
    /// The <c>TransformInfo</c> storage of the data spaces has the rights-management transform, and no readable data-space map routes content to it
    /// (a damaged or missing map still leaves the transform in the file).
    /// </summary>
    DrmTransform,
}

/// <summary>
/// Detects rights-managed (IRM) compound files without a password and without touching the publishing license (spec 32 section 4.12, FR-SEC-200,
/// FR-SEC-201, FR-SEC-202): a file is rights managed when the root has the <c>\011DRMContent</c> stream, or when its data-space map routes content
/// through a data space whose transform is the rights-management transform of [MS-OFFCRYPTO].
/// </summary>
/// <remarks>
/// <para>
/// The data spaces are read as [MS-OFFCRYPTO] 2.1.5 to 2.1.7 lay them out: the <c>DataSpaceMap</c> stream lists, per entry, the streams and storages that
/// it covers and the name of their data space; <c>DataSpaceInfo/&lt;name&gt;</c> lists the transforms of the data space; <c>TransformInfo/&lt;transform&gt;</c>
/// is a storage whose <c>\006Primary</c> stream starts with a <c>TransformInfoHeader</c> (length, type, transform identifier, transform name). Strings
/// are length-prefixed UTF-16 padded to 4 bytes (<c>UNICODE-LP-P4</c>). A transform is the rights-management one by the name of its storage
/// (<c>DRMEncryptedTransform</c> of the specification text of this project, <c>\011DRMTransform</c> as Office writes it) or by the identifier or
/// the name in its header.
/// </para>
/// <para>
/// Only the data-space streams and at most the first <see cref="MaxTransformHeaderBytes"/> bytes of a <c>\006Primary</c> stream are read, each bounded
/// before it is read, and nothing after the header of a transform: the publishing license that follows the header of the rights-management transform
/// is neither read, parsed nor followed, and nothing is contacted (FR-SEC-202). The streams that are inspected are small and their counts are capped
/// (<see cref="MaxMapEntries"/>, <see cref="MaxComponentsPerEntry"/>, <see cref="MaxTransformReferences"/>, <see cref="MaxTransformStorages"/>); a
/// stream that does not hold what its layout says is ignored, never an error: the detector answers "not proven", so damaged data spaces do not
/// raise anything here and the format readers report them.
/// </para>
/// <para>
/// Detection does not throw; <see cref="ThrowIfRightsManaged(CfbStorage, OperationScope)"/> is what a load calls to refuse such a file with PS3206
/// (FR-SEC-201), and <c>Inspect</c> reports the result as <c>IsIrmProtected</c> instead.
/// </para>
/// </remarks>
internal static class IrmDetector
{
    /// <summary>The name of the stream that marks a rights-managed compound file: the character U+0009 and <c>DRMContent</c>.</summary>
    internal const string DrmContentName = "\u0009DRMContent";

    /// <summary>The transform identifier of the rights-management transform in <c>TransformInfoHeader.TransformID</c> ([MS-OFFCRYPTO] 2.2.6).</summary>
    internal const string DrmTransformId = "{C73DFACD-061F-43B0-8B64-0C620D2A8B50}";

    /// <summary>The transform name of the rights-management transform in <c>TransformInfoHeader.TransformName</c> ([MS-OFFCRYPTO] 2.2.6).</summary>
    internal const string DrmTransformName = "Microsoft.Metadata.DRMTransform";

    /// <summary>The most bytes of a data-space stream (<c>DataSpaceMap</c> or one <c>DataSpaceInfo</c> stream) that are read; a larger one is ignored.</summary>
    internal const int MaxDataSpaceStreamBytes = 64 * 1024;

    /// <summary>The most bytes of a <c>\006Primary</c> stream that are read: the header, never the license after it.</summary>
    internal const int MaxTransformHeaderBytes = 256;

    /// <summary>The most entries of the data-space map that are examined.</summary>
    internal const int MaxMapEntries = 32;

    /// <summary>The most reference components of one entry of the data-space map that are skipped over.</summary>
    internal const int MaxComponentsPerEntry = 64;

    /// <summary>The most transform references of one data-space definition that are examined.</summary>
    internal const int MaxTransformReferences = 8;

    /// <summary>The most storages of <c>TransformInfo</c> that are examined when no data-space map routes to the transform.</summary>
    internal const int MaxTransformStorages = 32;

    private const string DataSpacesName = "\u0006DataSpaces";
    private const string DataSpaceMapName = "DataSpaceMap";
    private const string DataSpaceInfoName = "DataSpaceInfo";
    private const string TransformInfoName = "TransformInfo";
    private const string PrimaryName = "\u0006Primary";
    private const string DrmDataSpaceName = "\u0009DRMDataSpace";

    // The longest string of a data-space stream that is decoded: stream and storage names have at most 31 code units, identifiers a few dozen.
    private const int MaxStringBytes = 512;
    private const int MaxEntryNameLength = 31;
    private const int UInt32Size = sizeof(uint);

    private static readonly string[] s_drmTransformStorageNames = ["DRMEncryptedTransform", "\u0009DRMTransform"];

    /// <summary>Looks for the marks of rights management in the root of a compound file (FR-SEC-200).</summary>
    /// <param name="root">The root storage of the compound file.</param>
    /// <param name="scope">The operation scope, which is only asked for cancellation.</param>
    /// <returns>What makes the file rights managed, or <see cref="IrmEvidence.None"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IrmEvidence Detect(CfbStorage root, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scope);
        if (root.GetStream(DrmContentName) is not null)
        {
            return IrmEvidence.DrmContentStream;
        }

        if (root.GetStorage(DataSpacesName) is not { } dataSpaces)
        {
            return IrmEvidence.None;
        }

        CfbStorage? transforms = dataSpaces.GetStorage(TransformInfoName);
        if (RoutesToRightsManagement(dataSpaces, transforms, scope))
        {
            return IrmEvidence.DrmDataSpace;
        }

        if (transforms is not null)
        {
            int examined = 0;
            foreach (CfbEntry entry in transforms.Entries)
            {
                if (entry is CfbStorage transform)
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                    if (++examined > MaxTransformStorages)
                    {
                        break;
                    }

                    if (IsRightsManagementTransform(transform))
                    {
                        return IrmEvidence.DrmTransform;
                    }
                }
            }
        }

        return IrmEvidence.None;
    }

    /// <summary>Looks for the marks of rights management in a compound file that is read from a stream.</summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0. The position is restored; the stream is not disposed.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="fileName">The file name or path, which only helps the format detection, or <see langword="null"/>.</param>
    /// <returns>What makes the file rights managed, or <see cref="IrmEvidence.None"/> (also for a document that is not a compound file).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="CorruptDocumentException">The compound file cannot be read.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded while the container is read.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IrmEvidence Detect(Stream source, OperationScope scope, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (!source.CanRead || !source.CanSeek)
        {
            throw new ArgumentException("The source must be readable and seekable.", nameof(source));
        }

        long start = source.Position;
        try
        {
            source.Position = 0;
            DetectionResult detection = FormatDetector.Detect(source, fileName, scope);
            source.Position = 0;
            scope.Cancellation.ThrowIfCancellationRequested();
            if (detection.Container != ContainerKind.Cfb)
            {
                return IrmEvidence.None;
            }

            using var file = CompoundFile.Open(source, scope);
            return Detect(file.Root, scope);
        }
        finally
        {
            source.Position = start;
        }
    }

    /// <summary>Refuses a rights-managed compound file: reports PS3206 and throws (FR-SEC-201).</summary>
    /// <param name="root">The root storage of the compound file.</param>
    /// <param name="scope">The operation scope, which receives the diagnostic.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The file is rights managed (PS3206).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void ThrowIfRightsManaged(CfbStorage root, OperationScope scope)
    {
        ThrowIfRightsManaged(Detect(root, scope), scope);
    }

    /// <summary>Refuses a rights-managed document that is read from a stream: reports PS3206 and throws (FR-SEC-201).</summary>
    /// <param name="source">The document, readable and seekable, whose first byte is at position 0. The position is restored; the stream is not disposed.</param>
    /// <param name="scope">The operation scope, which receives the diagnostic.</param>
    /// <param name="fileName">The file name or path, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> cannot be read or sought.</exception>
    /// <exception cref="UnsupportedFormatException">The file is rights managed (PS3206).</exception>
    /// <exception cref="CorruptDocumentException">The compound file cannot be read.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void ThrowIfRightsManaged(Stream source, OperationScope scope, string? fileName = null)
    {
        ThrowIfRightsManaged(Detect(source, scope, fileName), scope);
    }

    /// <summary>Refuses a document for which <see cref="Detect(CfbStorage, OperationScope)"/> found evidence: reports PS3206 and throws (FR-SEC-201).</summary>
    /// <param name="evidence">What a detection found.</param>
    /// <param name="scope">The operation scope, which receives the diagnostic.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException"><paramref name="evidence"/> is not <see cref="IrmEvidence.None"/> (PS3206).</exception>
    internal static void ThrowIfRightsManaged(IrmEvidence evidence, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (evidence == IrmEvidence.None)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.IRMProtectedDocumentNotSupported;
        var location = new DiagnosticLocation(PartName: evidence == IrmEvidence.DrmContentStream ? "DRMContent" : "DataSpaces");
        var exception = new UnsupportedFormatException(
            descriptor.Code,
            "The document is protected with rights management (IRM) and needs a rights-management client to open it; it is not supported.",
            location);
        scope.Diagnostics.ReportAndThrow(descriptor, exception, location);
    }

    // Walks the entries of DataSpaceMap: each names a data space, whose definition lists transforms, which are looked up in TransformInfo.
    private static bool RoutesToRightsManagement(CfbStorage dataSpaces, CfbStorage? transforms, OperationScope scope)
    {
        if (!TryReadStream(dataSpaces.GetStream(DataSpaceMapName), out byte[] map, minimumLength: 2 * UInt32Size))
        {
            return false;
        }

        uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(map);
        uint entryCount = BinaryPrimitives.ReadUInt32LittleEndian(map.AsSpan(UInt32Size));
        if (headerLength < 2 * UInt32Size || headerLength > map.Length || entryCount > MaxMapEntries)
        {
            return false;
        }

        int offset = (int)headerLength;
        for (uint i = 0; i < entryCount; i++)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (map.Length - offset < 2 * UInt32Size)
            {
                return false;
            }

            uint entryLength = BinaryPrimitives.ReadUInt32LittleEndian(map.AsSpan(offset));
            if (entryLength < 2 * UInt32Size || entryLength > map.Length - offset)
            {
                return false;
            }

            ReadOnlySpan<byte> entry = map.AsSpan(offset, (int)entryLength);
            offset += (int)entryLength;
            if (TryReadEntryDataSpaceName(entry, out string? name) && IsRightsManagementDataSpace(dataSpaces, transforms, name))
            {
                return true;
            }
        }

        return false;
    }

    // An entry is its length, the number of reference components, the components (a type and a name each) and the name of the data space.
    private static bool TryReadEntryDataSpaceName(ReadOnlySpan<byte> entry, out string name)
    {
        name = string.Empty;
        uint components = BinaryPrimitives.ReadUInt32LittleEndian(entry[UInt32Size..]);
        if (components > MaxComponentsPerEntry)
        {
            return false;
        }

        int offset = 2 * UInt32Size;
        for (uint i = 0; i < components; i++)
        {
            if (entry.Length - offset < UInt32Size)
            {
                return false;
            }

            offset += UInt32Size;
            if (!TryReadString(entry, ref offset, out _))
            {
                return false;
            }
        }

        if (!TryReadString(entry, ref offset, out string? read))
        {
            return false;
        }

        name = read;
        return true;
    }

    private static bool IsRightsManagementDataSpace(CfbStorage dataSpaces, CfbStorage? transforms, string name)
    {
        if (string.Equals(name, DrmDataSpaceName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (transforms is null || name.Length is 0 or > MaxEntryNameLength)
        {
            return false;
        }

        CfbStreamEntry? definition = dataSpaces.GetStorage(DataSpaceInfoName)?.GetStream(name);
        if (!TryReadStream(definition, out byte[] bytes, minimumLength: 2 * UInt32Size))
        {
            return false;
        }

        uint headerLength = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        uint references = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(UInt32Size));
        if (headerLength < 2 * UInt32Size || headerLength > bytes.Length || references > MaxTransformReferences)
        {
            return false;
        }

        int offset = (int)headerLength;
        for (uint i = 0; i < references; i++)
        {
            if (!TryReadString(bytes, ref offset, out string? reference))
            {
                return false;
            }

            if (reference.Length is > 0 and <= MaxEntryNameLength
                && transforms.GetStorage(reference) is { } transform
                && IsRightsManagementTransform(transform))
            {
                return true;
            }
        }

        return false;
    }

    // The transform is the rights-management one by the name of its storage, or by the identifier or the name of the header of its \006Primary stream.
    // A storage with a known name is not opened: the license follows that header and is never read.
    private static bool IsRightsManagementTransform(CfbStorage transform)
    {
        foreach (string name in s_drmTransformStorageNames)
        {
            if (string.Equals(transform.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        CfbStreamEntry? primary = transform.GetStream(PrimaryName);
        if (primary is null)
        {
            return false;
        }

        byte[] head = new byte[MaxTransformHeaderBytes];
        int read;
        using (Stream stream = primary.OpenRead())
        {
            read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        }

        // TransformInfoHeader: TransformLength, TransformType, TransformID, TransformName.
        ReadOnlySpan<byte> bytes = head.AsSpan(0, read);
        int offset = 2 * UInt32Size;
        if (bytes.Length < offset || !TryReadString(bytes, ref offset, out string id))
        {
            return false;
        }

        if (string.Equals(id, DrmTransformId, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TryReadString(bytes, ref offset, out string transformName)
            && string.Equals(transformName, DrmTransformName, StringComparison.OrdinalIgnoreCase);
    }

    // Reads the whole stream when it is at least minimumLength and at most the cap; a stream outside those bounds is ignored without being read.
    private static bool TryReadStream(CfbStreamEntry? entry, out byte[] bytes, int minimumLength)
    {
        bytes = [];
        if (entry is null)
        {
            return false;
        }

        long length = entry.Length;
        if (length < minimumLength || length > MaxDataSpaceStreamBytes)
        {
            return false;
        }

        byte[] buffer = new byte[(int)length];
        using Stream stream = entry.OpenRead();
        int read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (read != buffer.Length)
        {
            return false;
        }

        bytes = buffer;
        return true;
    }

    // UNICODE-LP-P4: a 32-bit length in bytes, that many bytes of UTF-16LE without a terminator, then zero padding to a multiple of 4 bytes. The offset
    // moves past the padding as far as the data goes.
    private static bool TryReadString(ReadOnlySpan<byte> data, ref int offset, out string value)
    {
        value = string.Empty;
        if (offset < 0 || data.Length - offset < UInt32Size)
        {
            return false;
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        int start = offset + UInt32Size;
        if (length > MaxStringBytes || (length & 1) != 0 || length > data.Length - start)
        {
            return false;
        }

        value = Encoding.Unicode.GetString(data.Slice(start, (int)length)).TrimEnd('\0');
        int padded = (int)((length + 3) & ~3u);
        offset = start + Math.Min(padded, data.Length - start);
        return true;
    }
}
