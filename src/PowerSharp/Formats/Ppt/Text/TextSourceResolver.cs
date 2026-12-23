// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A range of a text that an interactive record covers.</summary>
/// <param name="Info">The <c>InteractiveInfo</c> container.</param>
/// <param name="IsMouseOver">Whether the action runs when the pointer is over the text rather than on a click.</param>
/// <param name="Begin">The first character.</param>
/// <param name="End">The position behind the last character.</param>
internal readonly record struct InteractiveRange(RecordEntry Info, bool IsMouseOver, int Begin, int End);

/// <summary>The records that make up one text: a <c>TextHeaderAtom</c> and the records behind it.</summary>
internal sealed class TextSource
{
    private readonly List<RecordEntry> _metaCharacters = [];
    private readonly List<RecordEntry> _bookmarks = [];
    private readonly List<InteractiveRange> _links = [];

    /// <summary>Initializes a source without records.</summary>
    /// <param name="reader">The reader of the records.</param>
    /// <param name="textType">The text type.</param>
    /// <param name="offset">The offset of the header.</param>
    internal TextSource(RecordReader reader, uint textType, long offset)
    {
        Reader = reader;
        TextType = textType;
        Offset = offset;
    }

    /// <summary>Gets the reader the records belong to.</summary>
    internal RecordReader Reader { get; }

    /// <summary>Gets the <c>TextTypeEnum</c> value.</summary>
    internal uint TextType { get; }

    /// <summary>Gets the offset of the <c>TextHeaderAtom</c>.</summary>
    internal long Offset { get; }

    /// <summary>Gets the index in the outline of the slide, or <see langword="null"/> for text of the shape itself.</summary>
    internal int? OutlineIndex { get; init; }

    /// <summary>Gets the atom with the characters, or <see langword="null"/> for an empty text.</summary>
    internal RecordEntry? Characters { get; private set; }

    /// <summary>Gets the <c>StyleTextPropAtom</c>, or <see langword="null"/>.</summary>
    internal RecordEntry? Style { get; private set; }

    /// <summary>Gets the <c>MasterTextPropAtom</c>, or <see langword="null"/>.</summary>
    internal RecordEntry? MasterLevels { get; private set; }

    /// <summary>Gets the <c>TextSpecialInfoAtom</c>, or <see langword="null"/>.</summary>
    internal RecordEntry? SpecialInfo { get; private set; }

    /// <summary>Gets the ruler atom with its reader, or <see langword="null"/>.</summary>
    internal (RecordReader Reader, RecordEntry Record)? Ruler { get; set; }

    /// <summary>Gets the meta-character atoms.</summary>
    internal IReadOnlyList<RecordEntry> MetaCharacters => _metaCharacters;

    /// <summary>Gets the bookmark atoms.</summary>
    internal IReadOnlyList<RecordEntry> Bookmarks => _bookmarks;

    /// <summary>Gets the interactive ranges.</summary>
    internal IReadOnlyList<InteractiveRange> Links => _links;

    /// <summary>Takes a record that follows the header. The first record of a type counts.</summary>
    /// <param name="record">The record.</param>
    /// <param name="pending">The interactive container that waits for its range.</param>
    internal void Add(in RecordEntry record, ref RecordEntry? pending)
    {
        switch (record.Header.Type)
        {
            case (ushort)RecordType.TextCharsAtom or (ushort)RecordType.TextBytesAtom:
                Characters ??= record;
                break;
            case (ushort)RecordType.StyleTextPropAtom:
                Style ??= record;
                break;
            case (ushort)RecordType.MasterTextPropAtom:
                MasterLevels ??= record;
                break;
            case (ushort)RecordType.TextSpecialInfoAtom:
                SpecialInfo ??= record;
                break;
            case (ushort)RecordType.TextRulerAtom:
                Ruler ??= (Reader, record);
                break;
            case (ushort)RecordType.SlideNumberMetaCharAtom or (ushort)RecordType.DateTimeMetaCharAtom or (ushort)RecordType.GenericDateMetaCharAtom
                or (ushort)RecordType.HeaderMetaCharAtom or (ushort)RecordType.FooterMetaCharAtom or (ushort)RecordType.RtfDateTimeMetaCharAtom:
                _metaCharacters.Add(record);
                break;
            case (ushort)RecordType.TextBookmarkAtom:
                _bookmarks.Add(record);
                break;
            case (ushort)RecordType.InteractiveInfo:
                pending = record;
                break;
            case (ushort)RecordType.TextInteractiveInfoAtom:
                AddLink(record, ref pending);
                break;
            default:
                break;
        }
    }

    private void AddLink(in RecordEntry record, ref RecordEntry? pending)
    {
        if (pending is not { } info || !Reader.TryGetBody(record, 8, out ReadOnlySequence<byte> body))
        {
            return;
        }

        pending = null;
        var cursor = new TextAtomCursor(TextAtomCursor.ToSpan(body));
        int begin = unchecked((int)cursor.ReadUInt32());
        int end = unchecked((int)cursor.ReadUInt32());
        if (begin >= 0 && end > begin)
        {
            _links.Add(new InteractiveRange(info, info.Header.Instance == 1, begin, end));
        }
    }
}

/// <summary>
/// Finds the text of a shape (T22.06.01, FR-PPT-090, FR-PPT-400): the records of its client text box, or the block of the slide's outline that an
/// <c>OutlineTextRefAtom</c> there names.
/// </summary>
internal static class TextSourceResolver
{
    /// <summary>Finds the text.</summary>
    /// <param name="reader">The reader of the client text box.</param>
    /// <param name="clientTextbox">The <c>OfficeArtClientTextbox</c>.</param>
    /// <param name="outlineReader">The reader of the document container, or <see langword="null"/> when the page has no outline.</param>
    /// <param name="outline">The text blocks of the slide in the outline.</param>
    /// <param name="reporter">The reporter of the load.</param>
    /// <returns>The text, or <see langword="null"/> when the text box has none or names a block that does not exist (PS2223).</returns>
    internal static TextSource? Resolve(
        RecordReader reader,
        in RecordEntry clientTextbox,
        RecordReader? outlineReader,
        IReadOnlyList<OutlineTextBlock> outline,
        DiagnosticsReporter reporter)
    {
        TextSource? own = null;
        RecordEntry? pending = null;
        RecordEntry? reference = null;
        RecordEntry? ruler = null;
        foreach (RecordEntry child in reader.Children(clientTextbox))
        {
            if (child.Header.Type == (ushort)RecordType.OutlineTextRefAtom)
            {
                reference ??= child;
            }
            else if (child.Header.Type == (ushort)RecordType.TextHeaderAtom && own is null)
            {
                own = ReadHeader(reader, child, outlineIndex: null);
            }
            else if (own is not null)
            {
                own.Add(child, ref pending);
            }
            else if (child.Header.Type == (ushort)RecordType.TextRulerAtom)
            {
                ruler ??= child;
            }
        }

        if (reference is not { } entry)
        {
            return own;
        }

        if (own is not null)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.OutlineTextReferenceOrHyperlinkLocation, entry.Offset, "text box with an outline reference and text");
            return own;
        }

        uint index = reader.TryGetBody(entry, 4, out ReadOnlySequence<byte> body) ? DocumentReports.ReadUInt32(body, 0) : uint.MaxValue;
        if (outlineReader is null || index >= (uint)outline.Count)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.OutlineTextReferenceOrHyperlinkLocation, entry.Offset, "outline text index");
            return null;
        }

        TextSource? block = ReadBlock(outlineReader, outline[(int)index]);
        if (block is not null && ruler is { } own2)
        {
            block.Ruler = (reader, own2);
        }

        return block;
    }

    /// <summary>Reads one text block of the outline.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="block">The block.</param>
    /// <returns>The text, or <see langword="null"/> when the block has no header.</returns>
    internal static TextSource? ReadBlock(RecordReader reader, OutlineTextBlock block)
    {
        TextSource? source = null;
        RecordEntry? pending = null;
        foreach (RecordEntry record in reader.Walk(block.StartOffset, block.EndOffset))
        {
            if (source is not null)
            {
                source.Add(record, ref pending);
            }
            else if (record.Header.Type == (ushort)RecordType.TextHeaderAtom)
            {
                source = ReadHeader(reader, record, block.Index);
            }
        }

        return source;
    }

    private static TextSource? ReadHeader(RecordReader reader, in RecordEntry record, int? outlineIndex)
    {
        return reader.TryGetBody(record, 4, out ReadOnlySequence<byte> body)
            ? new TextSource(reader, DocumentReports.ReadUInt32(body, 0), record.Offset) { OutlineIndex = outlineIndex }
            : null;
    }
}
