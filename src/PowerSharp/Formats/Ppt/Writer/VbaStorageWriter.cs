// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the VBA project of a PowerPoint 97-2003 presentation: the <c>VbaProjectStg</c> persist object and the <c>VBAInfoContainer</c> that
/// points at it (spec 33 FR-VBA-091, spec 22 FR-PPT-334; FR-PPT-239 for the reading side).
/// </summary>
/// <remarks>
/// <para>
/// <b>The storage.</b> The persist object is one <c>RT_ExternalOleObjectStg</c> record (0x1011), the record type that <c>ExOleObjStg</c>,
/// <c>VbaProjectStg</c> and <c>ExControlStg</c> share. Its body is the compound file of the project, the bytes of
/// <see cref="VbaProject.ToBinary()"/>, which are what <c>vbaProject.bin</c> holds in a PPTM: <c>recInstance</c> 0 stores them as they are, and
/// <c>recInstance</c> 1 stores a <c>uint32</c> with their length followed by a ZLIB stream of them (FR-PPT-235), which is what
/// <c>PptSaveOptions.CompressEmbeddedStorages</c> asks for (FR-PPT-334). The compression level is fixed, so the same project gives the same bytes.
/// </para>
/// <para>
/// <b>The information.</b> <see cref="WriteInfoContainer"/> writes the <c>VBAInfoContainer</c> (0x03FF) with its <c>VBAInfoAtom</c> (0x0400): the
/// persist identifier of the storage, <c>fHasMacros</c> and the version, in the layout that <c>DocInfoListReader</c> reads. The caller places the
/// container in the document information list of the document container and allocates the identifier with
/// <see cref="PersistObjectKind.VbaStorage"/>, so that the storage is written as the persist object after the external object storages.
/// </para>
/// <para>
/// UNVERIFIED LAYOUT. The repository holds no copy of [MS-PPT]. The record type numbers are those of <see cref="RecordType"/>; the instance 1 of the
/// container, the record version 2 of the atom and the atom's version value 2 are written from memory of the format, and the reader checks none of
/// them. The size bound of a persist object is that of <see cref="RecordWriter"/>.
/// </para>
/// </remarks>
internal static class VbaStorageWriter
{
    /// <summary><c>recInstance</c> of an <c>RT_ExternalOleObjectStg</c> whose body is stored as it is.</summary>
    internal const ushort StoredInstance = 0;

    /// <summary><c>recInstance</c> of an <c>RT_ExternalOleObjectStg</c> whose body is a <c>uint32</c> size and a ZLIB stream.</summary>
    internal const ushort CompressedInstance = 1;

    /// <summary>The <c>recInstance</c> of the <c>VBAInfoContainer</c>.</summary>
    internal const ushort InfoInstance = 1;

    /// <summary>The <c>recVer</c> of the <c>VBAInfoAtom</c>.</summary>
    internal const byte InfoAtomVersion = 2;

    /// <summary>The <c>version</c> field of the <c>VBAInfoAtom</c>.</summary>
    internal const uint InfoVersion = 2;

    /// <summary>Builds the storage bytes of a project: its compound file, as <c>vbaProject.bin</c> holds it.</summary>
    /// <param name="project">The project.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <param name="signature">The signature that the project gets, whose streams go into the compound file, or <see langword="null"/> for none.</param>
    /// <returns>The compound file.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static byte[] BuildStorage(VbaProject project, OperationScope scope, VbaSignatureRequest? signature = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);
        byte[] storage = project.ToBinary(scope);
        return signature is null ? storage : VbaSigner.Sign(storage, signature, scope).WithStreams(scope);
    }

    /// <summary>Writes the <c>VbaProjectStg</c> persist object as the next top-level record of the writer (FR-PPT-334).</summary>
    /// <param name="records">The record writer of the <c>PowerPoint Document</c> stream, positioned where the object starts.</param>
    /// <param name="storage">The compound file of the project.</param>
    /// <param name="compress">Whether the body is compressed (<c>CompressEmbeddedStorages</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="records"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="storage"/> is empty or longer than <see cref="uint.MaxValue"/> bytes.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The object would be larger than a persist object may be (PS0511).</exception>
    internal static void WriteStorageObject(RecordWriter records, ReadOnlySpan<byte> storage, bool compress)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (storage.IsEmpty || (ulong)storage.Length > uint.MaxValue)
        {
            throw new ArgumentException("The storage must have between 1 and 4294967295 bytes.", nameof(storage));
        }

        if (!compress)
        {
            records.WriteAtom((ushort)RecordType.ExternalOleObjectStg, storage, instance: StoredInstance);
            return;
        }

        using var body = new MemoryStream(storage.Length / 2 + 64);
        Span<byte> size = stackalloc byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)storage.Length);
        body.Write(size);
        using (var zlib = new ZLibStream(body, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(storage);
        }

        records.WriteAtom((ushort)RecordType.ExternalOleObjectStg, body.GetBuffer().AsSpan(0, (int)body.Length), instance: CompressedInstance);
    }

    /// <summary>Writes the <c>VBAInfoContainer</c> that locates the storage (FR-PPT-334).</summary>
    /// <param name="records">The record writer, positioned inside the document information list.</param>
    /// <param name="persistId">The persist identifier of the <c>VbaProjectStg</c> object.</param>
    /// <param name="hasMacros"><c>fHasMacros</c>; <see langword="true"/> for a project that holds modules.</param>
    /// <exception cref="ArgumentNullException"><paramref name="records"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="persistId"/> is 0, which means no storage.</exception>
    internal static void WriteInfoContainer(RecordWriter records, uint persistId, bool hasMacros = true)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentOutOfRangeException.ThrowIfZero(persistId);
        Span<byte> atom = stackalloc byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(atom, persistId);
        BinaryPrimitives.WriteUInt32LittleEndian(atom[4..], hasMacros ? 1u : 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(atom[8..], InfoVersion);
        records.BeginContainer((ushort)RecordType.VbaInfo, InfoInstance);
        records.WriteAtom((ushort)RecordType.VbaInfoAtom, atom, InfoAtomVersion);
        records.EndContainer();
    }
}
