// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>The kind of a view record of the document information list (FR-PPT-049).</summary>
internal enum DocumentViewKind : byte
{
    /// <summary>A <c>SlideViewInfoContainer</c> (<c>RT_SlideViewInfo</c> 0x03FA).</summary>
    Slide = 0,

    /// <summary>An <c>OutlineViewInfoContainer</c> (<c>RT_OutlineViewInfo</c> 0x0407).</summary>
    Outline = 1,

    /// <summary>A <c>SorterViewInfoContainer</c> (<c>RT_SorterViewInfo</c> 0x0408).</summary>
    Sorter = 2,

    /// <summary>A <c>NormalViewSetInfo9Container</c> (<c>RT_NormalViewSetInfo9</c> 0x0414).</summary>
    NormalViewSet = 3,

    /// <summary>A <c>NotesTextViewInfo9Container</c> (<c>RT_NotesTextViewInfo9</c> 0x0413).</summary>
    NotesTextView = 4,
}

/// <summary>A view record of the document information list, for the view-property mapper to walk (FR-PPT-049).</summary>
/// <param name="Kind">The kind of view.</param>
/// <param name="Record">The container, as the reader walked it; walk its children for the view atoms and guides.</param>
internal sealed record DocumentViewRecord(DocumentViewKind Kind, RecordEntry Record);

/// <summary>The <c>VBAInfoAtom</c> of the <c>VBAInfoContainer</c> (FR-PPT-239): where the VBA project is.</summary>
/// <param name="PersistIdRef"><c>persistIdRef</c>: the persist identifier of the <c>VbaProjectStg</c> object, 0 for none.</param>
/// <param name="HasMacros"><c>fHasMacros</c>.</param>
/// <param name="Version"><c>version</c> of the VBA project.</param>
/// <param name="Offset">The offset of the container in the stream.</param>
internal sealed record VbaInfo(uint PersistIdRef, bool HasMacros, uint Version, long Offset);

/// <summary>The kind of a programmable tag of the presentation.</summary>
internal enum ProgrammableTagKind : byte
{
    /// <summary>A <c>ProgStringTag</c> (<c>RT_ProgStringTag</c> 0x1389): a name and a string value.</summary>
    String = 0,

    /// <summary>A <c>ProgBinaryTag</c> (<c>RT_ProgBinaryTag</c> 0x138A): a name and a <c>BinaryTagDataBlob</c>.</summary>
    Binary = 1,
}

/// <summary>
/// A programmable tag of the document, for the tag mappers of section 4.12 to interpret (FR-PPT-049): the name that tells whose it is
/// (<c>___PPT9</c>, <c>___PPT10</c>, <c>___PPT12</c>, <c>PowerPoint</c> and so on), with the string value or the location of the binary data.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Name">The tag name.</param>
/// <param name="StringValue">The string value of a string tag, or <see langword="null"/>.</param>
/// <param name="Record">The tag container.</param>
/// <param name="Data">The <c>BinaryTagDataBlob</c> of a binary tag, which was not read, or <see langword="null"/>; walk its body with <see cref="RecordReader.Walk"/>.</param>
internal sealed record ProgrammableTag(ProgrammableTagKind Kind, string Name, string? StringValue, RecordEntry Record, RecordEntry? Data);

/// <summary>
/// What the document information list yields (FR-PPT-049): the VBA information, the view records and the programmable tags of the document,
/// for the mappers of the later tasks.
/// </summary>
internal sealed class DocInfoList
{
    private readonly List<DocumentViewRecord> _views = [];
    private readonly List<ProgrammableTag> _tags = [];
    private readonly List<RecordEntry> _others = [];

    /// <summary>Gets the VBA information, or <see langword="null"/> when the document has none.</summary>
    internal VbaInfo? Vba { get; set; }

    /// <summary>Gets the view records in file order.</summary>
    internal IReadOnlyList<DocumentViewRecord> Views => _views;

    /// <summary>
    /// Gets the programmable tags of the document in file order: those of a <c>ProgTagsContainer</c> in the list, then those of the
    /// <c>ProgTagsContainer</c> children of the document container.
    /// </summary>
    internal IReadOnlyList<ProgrammableTag> Tags => _tags;

    /// <summary>Gets the other children of the list, which the view and tag mappers do not know: the caller preserves them (FR-PPT-012).</summary>
    internal IReadOnlyList<RecordEntry> OtherRecords => _others;

    /// <summary>Finds the first programmable tag with a name, compared ordinally.</summary>
    /// <param name="name">The tag name.</param>
    /// <returns>The tag, or <see langword="null"/>.</returns>
    internal ProgrammableTag? FindTag(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (ProgrammableTag tag in _tags)
        {
            if (string.Equals(tag.Name, name, StringComparison.Ordinal))
            {
                return tag;
            }
        }

        return null;
    }

    internal void AddView(DocumentViewRecord view)
    {
        _views.Add(view);
    }

    internal void AddTag(ProgrammableTag tag)
    {
        _tags.Add(tag);
    }

    internal void AddOther(in RecordEntry record)
    {
        _others.Add(record);
    }
}

/// <summary>
/// Reads the <c>DocInfoListContainer</c> (<c>RT_List</c> 0x07D0) and the programmable tags of the document container (FR-PPT-049): the
/// <c>VBAInfoContainer</c>, the view records and the tags, handed on for the mappers of sections 4.11 and 4.12.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is mapped here: a view record is kept as its container, the VBA information as its three fields, a string tag with its value and
/// a binary tag with the location of its data, which is not read. A second <c>VBAInfoContainer</c> is ignored and reported as PS2206; a
/// <c>VBAInfoAtom</c> shorter than its fields is skipped with PS2204. A tag container without a name atom is kept with an empty name and not reported. A tag string longer
/// than <see cref="CStringAtom.MaxCharacters"/> characters is cut and reported as PS2204.
/// </para>
/// <para>
/// UNVERIFIED LAYOUT. The repository holds no copy of [MS-PPT]. <c>VBAInfoAtom</c> (0x0400) is read as <c>persistIdRef</c> (offset 0),
/// <c>fHasMacros</c> (offset 4, any non-zero value) and <c>version</c> (offset 8). A tag's name is its first <c>CString</c>; a string tag's value
/// is its second. Whether <c>ProgTagsContainer</c> may be a child of the list as well as of the document container is not settled from memory,
/// so both are read. The offsets are the constants of this class.
/// </para>
/// </remarks>
internal static class DocInfoListReader
{
    /// <summary>The size of a <c>VBAInfoAtom</c> in bytes.</summary>
    internal const int VbaInfoAtomLength = 12;

    private const int HasMacrosOffset = 4;
    private const int VersionOffset = 8;

    /// <summary>Reads the children of a <c>DocInfoListContainer</c> into a list.</summary>
    /// <param name="reader">The reader the list came from.</param>
    /// <param name="list">The <c>DocInfoListContainer</c>.</param>
    /// <param name="target">The result that receives the records.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The list exceeds a record limit.</exception>
    internal static void ReadList(RecordReader reader, in RecordEntry list, DocInfoList target, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reporter);
        foreach (RecordEntry child in reader.Children(list))
        {
            switch (child.Header.Type)
            {
                case (ushort)RecordType.VbaInfo when child.Header.IsContainer:
                    ReadVba(reader, child, target, reporter);
                    break;
                case (ushort)RecordType.SlideViewInfo when child.Header.IsContainer:
                    target.AddView(new DocumentViewRecord(DocumentViewKind.Slide, child));
                    break;
                case (ushort)RecordType.OutlineViewInfo when child.Header.IsContainer:
                    target.AddView(new DocumentViewRecord(DocumentViewKind.Outline, child));
                    break;
                case (ushort)RecordType.SorterViewInfo when child.Header.IsContainer:
                    target.AddView(new DocumentViewRecord(DocumentViewKind.Sorter, child));
                    break;
                case (ushort)RecordType.NormalViewSetInfo9 when child.Header.IsContainer:
                    target.AddView(new DocumentViewRecord(DocumentViewKind.NormalViewSet, child));
                    break;
                case (ushort)RecordType.NotesTextViewInfo9 when child.Header.IsContainer:
                    target.AddView(new DocumentViewRecord(DocumentViewKind.NotesTextView, child));
                    break;
                case (ushort)RecordType.ProgTags when child.Header.IsContainer:
                    ReadProgTags(reader, child, target, reporter);
                    break;
                default:
                    target.AddOther(child);
                    break;
            }
        }
    }

    /// <summary>Reads the tags of a <c>ProgTagsContainer</c> (<c>RT_ProgTags</c> 0x1388) into a list.</summary>
    /// <param name="reader">The reader the container came from.</param>
    /// <param name="progTags">The <c>ProgTagsContainer</c>: a child of the document container or of the list.</param>
    /// <param name="target">The result that receives the tags.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The container exceeds a record limit.</exception>
    internal static void ReadProgTags(RecordReader reader, in RecordEntry progTags, DocInfoList target, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reporter);
        foreach (RecordEntry tag in reader.Children(progTags))
        {
            if (!tag.Header.IsContainer)
            {
                continue;
            }

            switch (tag.Header.Type)
            {
                case (ushort)RecordType.ProgStringTag:
                    ReadTag(reader, tag, ProgrammableTagKind.String, target, reporter);
                    break;
                case (ushort)RecordType.ProgBinaryTag:
                    ReadTag(reader, tag, ProgrammableTagKind.Binary, target, reporter);
                    break;
                default:
                    break;
            }
        }
    }

    private static void ReadVba(RecordReader reader, in RecordEntry container, DocInfoList target, DiagnosticsReporter reporter)
    {
        if (target.Vba is not null)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, container.Offset, "duplicate VBAInfoContainer");
            return;
        }

        if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.VbaInfoAtom, VbaInfoAtomLength, out _, out ReadOnlySequence<byte> body))
        {
            return;
        }

        Span<byte> data = stackalloc byte[VbaInfoAtomLength];
        _ = DocumentReports.CopyPrefix(body, data);
        target.Vba = new VbaInfo(
            BinaryPrimitives.ReadUInt32LittleEndian(data),
            BinaryPrimitives.ReadUInt32LittleEndian(data[HasMacrosOffset..]) != 0,
            BinaryPrimitives.ReadUInt32LittleEndian(data[VersionOffset..]),
            container.Offset);
    }

    private static void ReadTag(RecordReader reader, in RecordEntry tag, ProgrammableTagKind kind, DocInfoList target, DiagnosticsReporter reporter)
    {
        string? name = null;
        string? value = null;
        RecordEntry? data = null;
        foreach (RecordEntry child in reader.Children(tag))
        {
            if (child.Header.Type == CStringAtom.RecordTypeValue)
            {
                string text = CStringAtom.Read(reader, child, out bool truncated);
                if (truncated)
                {
                    DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, child.Offset, "tag string cut");
                }

                if (name is null)
                {
                    name = text;
                }
                else
                {
                    value ??= text;
                }
            }
            else if (child.Header.Type == (ushort)RecordType.BinaryTagDataBlob)
            {
                data ??= child;
            }
        }

        // A tag without a name atom is kept with an empty name: the tag is not lost, and no file is damaged by lacking one.
        target.AddTag(new ProgrammableTag(kind, name ?? string.Empty, kind == ProgrammableTagKind.String ? value ?? string.Empty : null, tag, kind == ProgrammableTagKind.Binary ? data : null));
    }
}
