// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// The header of a TrueType or OpenType font collection (<c>ttcf</c>, OpenType 1.9.1, "TrueType Collection Header"; chapter 12
/// section 4.1, FR-LYT-002): the version, and the offset of the table directory of every face. The tables that faces share are
/// stored once; every table record of every face holds an offset from the start of the file, so the faces share the table data
/// through <see cref="TableSource"/> (FR-LYT-002).
/// </summary>
/// <remarks>
/// <para>
/// Versions 1.0 and 2.0 are read (any minor version of a major version 1 or 2). Version 2.0 adds the <c>DSIG</c> fields, which are
/// exposed but not interpreted. An unknown major version is not supported, a header that does not fit in the file or has no faces
/// makes the file unusable, and so does a face count above <see cref="MaxFaces"/>: PS1201 is reported and
/// <see cref="CorruptDocumentException"/> or <see cref="UnsupportedFormatException"/> is thrown. A version 2.0 header whose
/// <c>DSIG</c> fields are cut off still works, without a signature block (PS1202).
/// </para>
/// <para>
/// A face offset is not checked here: the offsets keep their index and a bad one makes only that face unusable when
/// <see cref="SfntDirectory.Open"/> reads it. The header is immutable and thread-safe.
/// </para>
/// </remarks>
internal sealed class FontCollectionHeader
{
    /// <summary>The tag <c>ttcf</c>, as a big-endian <c>uint32</c>.</summary>
    public const uint Tag = SfntTag.TrueTypeCollection;

    /// <summary>
    /// The most faces a collection may list. The font limits of chapter 12 section 8.2 have no entry for it; the value bounds the
    /// allocation for a hostile face count and is far above any real collection.
    /// </summary>
    public const int MaxFaces = 4096;

    private const int FixedLength = 12;
    private const int SignatureFieldsLength = 12;

    private readonly uint[] _faceOffsets;

    private FontCollectionHeader(int majorVersion, int minorVersion, uint[] faceOffsets, uint signatureTag, uint signatureLength, uint signatureOffset, bool hasSignatureBlock)
    {
        MajorVersion = majorVersion;
        MinorVersion = minorVersion;
        _faceOffsets = faceOffsets;
        SignatureTag = signatureTag;
        SignatureLength = signatureLength;
        SignatureOffset = signatureOffset;
        HasSignatureBlock = hasSignatureBlock;
    }

    /// <summary>Gets the major version: 1 or 2.</summary>
    public int MajorVersion { get; }

    /// <summary>Gets the minor version; 0 in every published version.</summary>
    public int MinorVersion { get; }

    /// <summary>Gets the number of faces; at least 1.</summary>
    public int FaceCount => _faceOffsets.Length;

    /// <summary>Gets the offsets of the offset tables of the faces, in face order, from the start of the file.</summary>
    public ReadOnlySpan<uint> FaceOffsets => _faceOffsets;

    /// <summary>Gets the <c>dsigTag</c> of a version 2.0 header (<c>DSIG</c> when the collection is signed, otherwise 0); 0 for version 1.0.</summary>
    public uint SignatureTag { get; }

    /// <summary>Gets the <c>dsigLength</c> of a version 2.0 header; 0 for version 1.0.</summary>
    public uint SignatureLength { get; }

    /// <summary>Gets the <c>dsigOffset</c> of a version 2.0 header; 0 for version 1.0.</summary>
    public uint SignatureOffset { get; }

    /// <summary>Gets a value indicating whether the header announces a signature block that lies inside the file.</summary>
    public bool HasSignatureBlock { get; }

    /// <summary>Tells whether data starts like a font collection.</summary>
    /// <param name="data">The first bytes of the file; at least 4 are needed.</param>
    /// <returns><see langword="true"/> when the first four bytes are <c>ttcf</c>.</returns>
    public static bool IsCollection(ReadOnlySpan<byte> data)
    {
        return data.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(data) == Tag;
    }

    /// <summary>Reads the collection header at the start of a file.</summary>
    /// <param name="source">The file.</param>
    /// <param name="reporter">The reporter that receives PS1201 for an unusable collection and PS1202 for a repaired header.</param>
    /// <returns>The header.</returns>
    /// <exception cref="CorruptDocumentException">The header is truncated, lists no face or too many faces (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The file is not a collection or its version is not supported (PS1201, reported first).</exception>
    public static FontCollectionHeader Parse(TableSource source, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reporter);

        string? name = source.Name;
        if (!source.TryRead(0, FixedLength, out ReadOnlyMemory<byte> fixedPart))
        {
            FontFaults.ThrowUnusable(reporter, name, 0, "The data is shorter than the collection header.");
        }

        var reader = new FontDataReader(fixedPart.Span);
        if (reader.ReadTag() != Tag)
        {
            FontFaults.ThrowUnsupported(reporter, name, 0, "The data is not a font collection.");
        }

        int major = reader.ReadUInt16();
        int minor = reader.ReadUInt16();
        uint faceCount = reader.ReadUInt32();
        if (major is not (1 or 2))
        {
            FontFaults.ThrowUnsupported(
                reporter,
                name,
                4,
                "The collection version " + major.ToString(CultureInfo.InvariantCulture) + "." + minor.ToString(CultureInfo.InvariantCulture) + " is not supported.");
        }

        if (faceCount == 0)
        {
            FontFaults.ThrowUnusable(reporter, name, 8, "The collection lists no fonts.");
        }

        if (faceCount > MaxFaces)
        {
            FontFaults.ThrowUnusable(reporter, name, 8, "The collection lists more fonts than the limit of " + MaxFaces.ToString(CultureInfo.InvariantCulture) + ".");
        }

        long offsetsLength = (long)faceCount * 4;
        if (!source.TryRead(FixedLength, offsetsLength, out ReadOnlyMemory<byte> offsetBytes))
        {
            FontFaults.ThrowUnusable(reporter, name, FixedLength, "The list of font offsets is truncated.");
        }

        reader = new FontDataReader(offsetBytes.Span);
        uint[] offsets = new uint[faceCount];
        for (int i = 0; i < offsets.Length; i++)
        {
            offsets[i] = reader.ReadUInt32();
        }

        uint signatureTag = 0;
        uint signatureLength = 0;
        uint signatureOffset = 0;
        bool hasSignature = false;
        if (major == 2)
        {
            long signaturePosition = FixedLength + offsetsLength;
            if (source.TryRead(signaturePosition, SignatureFieldsLength, out ReadOnlyMemory<byte> signatureBytes))
            {
                reader = new FontDataReader(signatureBytes.Span);
                signatureTag = reader.ReadTag();
                signatureLength = reader.ReadUInt32();
                signatureOffset = reader.ReadUInt32();
                hasSignature = signatureTag == SfntTag.Dsig && signatureLength > 0 && FontDataReader.IsRangeValid(source.Length, signatureOffset, signatureLength);
            }
            else
            {
                FontFaults.ReportFault(reporter, name, signaturePosition, "ttcf", "The DSIG fields of the version 2.0 header are cut off; the collection is read without a signature block.");
            }
        }

        return new FontCollectionHeader(major, minor, offsets, signatureTag, signatureLength, signatureOffset, hasSignature);
    }
}
