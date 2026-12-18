// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Packaging.Cfb;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// Writes the <c>\006DataSpaces</c> storage of an encrypted OOXML package: the data-space version, the map that assigns the <c>EncryptedPackage</c> stream to
/// the strong-encryption data space, the definition of that data space and the information of its transform (spec 32 section 4.4 and section 5, FR-SEC-050,
/// SR-SEC-005; [MS-OFFCRYPTO] 2.1.2 to 2.1.9 and 2.3.4.1 to 2.3.4.3).
/// </summary>
/// <remarks>
/// <para>
/// The storage holds four streams: <c>Version</c> (a <c>DataSpaceVersionInfo</c> for the feature <c>Microsoft.Container.DataSpaces</c> with reader, updater and writer
/// version 1.0), <c>DataSpaceMap</c> (one entry that maps the root stream <c>EncryptedPackage</c> to <c>StrongEncryptionDataSpace</c>),
/// <c>DataSpaceInfo/StrongEncryptionDataSpace</c> (a <c>DataSpaceDefinition</c> with the one transform <c>StrongEncryptionTransform</c>) and
/// <c>TransformInfo/StrongEncryptionTransform/\006Primary</c>. Every string is a <c>UNICODE-LP-P4</c>: a 32-bit byte length, the UTF-16LE code units without a
/// terminator, and two zero bytes when the length is not a multiple of 4.
/// </para>
/// <para>
/// <c>\006Primary</c> is a <c>TransformInfoHeader</c> (transform type 1, the identifier <c>{FF9A3F03-56EF-4613-BDD5-5A41C1D07246}</c>, the name
/// <c>Microsoft.Container.EncryptionTransform</c>, versions 1.0) followed by an empty <c>EncryptionTransformInfo</c>: a null <c>EncryptionName</c> (length 0), as
/// [MS-OFFCRYPTO] 2.3.4.3 requires for agile encryption, a block size of 0, cipher mode 0 and the reserved value 4, 200 bytes in all. The block size of 0 is what
/// Office writes next to a null name; [MS-OFFCRYPTO] 2.1.9 names 16 for AES, but the <c>EncryptionInfo</c> stream is authoritative over this block either way
/// (2.3.4.3). The bytes depend on nothing, so every encrypted package carries the same four streams.
/// </para>
/// </remarks>
internal static class DataSpacesWriter
{
    /// <summary>The name of the storage: <c>\006DataSpaces</c>.</summary>
    internal const string StorageName = "\u0006DataSpaces";

    /// <summary>The name of the version stream.</summary>
    internal const string VersionStreamName = "Version";

    /// <summary>The name of the data-space map stream.</summary>
    internal const string DataSpaceMapStreamName = "DataSpaceMap";

    /// <summary>The name of the storage of the data-space definitions.</summary>
    internal const string DataSpaceInfoStorageName = "DataSpaceInfo";

    /// <summary>The name of the storage of the transform definitions.</summary>
    internal const string TransformInfoStorageName = "TransformInfo";

    /// <summary>The name of the data space of agile and standard encryption, and of its definition stream.</summary>
    internal const string StrongEncryptionDataSpaceName = "StrongEncryptionDataSpace";

    /// <summary>The name of the transform of agile and standard encryption, and of its storage.</summary>
    internal const string StrongEncryptionTransformName = "StrongEncryptionTransform";

    /// <summary>The name of the stream that holds the transform information: <c>\006Primary</c>.</summary>
    internal const string PrimaryStreamName = "\u0006Primary";

    /// <summary>The identifier of the strong-encryption transform ([MS-OFFCRYPTO] 2.3.4.3, FR-SEC-050).</summary>
    internal const string StrongEncryptionTransformId = "{FF9A3F03-56EF-4613-BDD5-5A41C1D07246}";

    /// <summary>The friendly name of the strong-encryption transform.</summary>
    internal const string StrongEncryptionTransformFriendlyName = "Microsoft.Container.EncryptionTransform";

    /// <summary>The feature identifier of the version stream ([MS-OFFCRYPTO] 2.1.5).</summary>
    internal const string DataSpacesFeatureIdentifier = "Microsoft.Container.DataSpaces";

    /// <summary>The name of the stream that the data space protects.</summary>
    internal const string EncryptedPackageStreamName = "EncryptedPackage";

    private const uint HeaderLength = 8;
    private const uint TransformType = 1;
    private const uint ReferenceComponentStream = 0;
    private const uint EncryptionTransformReserved = 4;

    /// <summary>Adds the <c>\006DataSpaces</c> storage with its four streams to the root of a compound file.</summary>
    /// <param name="root">The root storage; it has no entry named <c>\006DataSpaces</c> yet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root already has an entry with the name of the storage.</exception>
    /// <exception cref="ObjectDisposedException">The compound file was disposed.</exception>
    internal static void Write(CfbStorage root)
    {
        ArgumentNullException.ThrowIfNull(root);
        CfbStorage dataSpaces = root.AddStorage(StorageName);
        dataSpaces.AddStream(VersionStreamName).SetContent(BuildVersion());
        dataSpaces.AddStream(DataSpaceMapStreamName).SetContent(BuildDataSpaceMap());
        dataSpaces.AddStorage(DataSpaceInfoStorageName).AddStream(StrongEncryptionDataSpaceName).SetContent(BuildStrongEncryptionDataSpace());
        dataSpaces.AddStorage(TransformInfoStorageName).AddStorage(StrongEncryptionTransformName).AddStream(PrimaryStreamName).SetContent(BuildPrimary());
    }

    /// <summary>Builds the <c>Version</c> stream: a <c>DataSpaceVersionInfo</c> ([MS-OFFCRYPTO] 2.1.5), 76 bytes.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] BuildVersion()
    {
        var writer = new ArrayBufferWriter<byte>(76);
        WriteUnicodeLpP4(writer, DataSpacesFeatureIdentifier);
        WriteVersions(writer);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Builds the <c>DataSpaceMap</c> stream: a <c>DataSpaceMap</c> with one <c>DataSpaceMapEntry</c> whose one reference component is the stream
    /// <c>EncryptedPackage</c> and whose data space is <c>StrongEncryptionDataSpace</c> ([MS-OFFCRYPTO] 2.1.6 and 2.3.4.1), 112 bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    internal static byte[] BuildDataSpaceMap()
    {
        var entry = new ArrayBufferWriter<byte>(104);
        WriteUInt32(entry, 1); // ReferenceComponentCount
        WriteUInt32(entry, ReferenceComponentStream);
        WriteUnicodeLpP4(entry, EncryptedPackageStreamName);
        WriteUnicodeLpP4(entry, StrongEncryptionDataSpaceName);

        var writer = new ArrayBufferWriter<byte>(112);
        WriteUInt32(writer, HeaderLength);
        WriteUInt32(writer, 1); // EntryCount
        WriteUInt32(writer, (uint)(sizeof(uint) + entry.WrittenCount)); // Length counts the whole entry, itself included.
        writer.Write(entry.WrittenSpan);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Builds the <c>DataSpaceInfo/StrongEncryptionDataSpace</c> stream: a <c>DataSpaceDefinition</c> with the one transform reference
    /// <c>StrongEncryptionTransform</c> ([MS-OFFCRYPTO] 2.1.7 and 2.3.4.2), 64 bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    internal static byte[] BuildStrongEncryptionDataSpace()
    {
        var writer = new ArrayBufferWriter<byte>(64);
        WriteUInt32(writer, HeaderLength);
        WriteUInt32(writer, 1); // TransformReferenceCount
        WriteUnicodeLpP4(writer, StrongEncryptionTransformName);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Builds the <c>TransformInfo/StrongEncryptionTransform/\006Primary</c> stream: the <c>TransformInfoHeader</c> of the strong-encryption transform and an empty
    /// <c>EncryptionTransformInfo</c> ([MS-OFFCRYPTO] 2.1.8, 2.1.9 and 2.3.4.3), 200 bytes.
    /// </summary>
    /// <returns>The bytes.</returns>
    internal static byte[] BuildPrimary()
    {
        var writer = new ArrayBufferWriter<byte>(200);
        int idLength = UnicodeLpP4Length(StrongEncryptionTransformId);
        WriteUInt32(writer, (uint)(sizeof(uint) + sizeof(uint) + idLength)); // TransformLength: the bytes before TransformName.
        WriteUInt32(writer, TransformType);
        WriteUnicodeLpP4(writer, StrongEncryptionTransformId);
        WriteUnicodeLpP4(writer, StrongEncryptionTransformFriendlyName);
        WriteVersions(writer);

        // EncryptionTransformInfo: a null EncryptionName (UTF-8-LP-P4 of length 0), EncryptionBlockSize, CipherMode and Reserved.
        WriteUInt32(writer, 0);
        WriteUInt32(writer, 0);
        WriteUInt32(writer, 0);
        WriteUInt32(writer, EncryptionTransformReserved);
        return writer.WrittenSpan.ToArray();
    }

    // The size of a UNICODE-LP-P4 of a string: the length field, two bytes per code unit, and the padding to a multiple of 4.
    private static int UnicodeLpP4Length(string value)
    {
        int data = value.Length * 2;
        return sizeof(uint) + data + (data % 4);
    }

    // UNICODE-LP-P4 ([MS-OFFCRYPTO] 2.1.2): the byte length, the UTF-16LE code units without a terminator, then two zero bytes when needed.
    private static void WriteUnicodeLpP4(ArrayBufferWriter<byte> writer, string value)
    {
        int data = value.Length * 2;
        WriteUInt32(writer, (uint)data);
        Span<byte> bytes = writer.GetSpan(data + 2);
        for (int i = 0; i < value.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[(i * 2)..], value[i]);
        }

        int padding = data % 4;
        bytes.Slice(data, padding).Clear();
        writer.Advance(data + padding);
    }

    // Reader, updater and writer version, each 1.0 (vMajor then vMinor, 16 bits each).
    private static void WriteVersions(ArrayBufferWriter<byte> writer)
    {
        for (int i = 0; i < 3; i++)
        {
            Span<byte> bytes = writer.GetSpan(sizeof(uint));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, 1);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes[sizeof(ushort)..], 0);
            writer.Advance(sizeof(uint));
        }
    }

    private static void WriteUInt32(ArrayBufferWriter<byte> writer, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(writer.GetSpan(sizeof(uint)), value);
        writer.Advance(sizeof(uint));
    }
}
