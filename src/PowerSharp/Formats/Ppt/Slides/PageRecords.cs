// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;

namespace PowerSharp.Formats.Ppt.Slides;

/// <summary>A <c>SlideAtom</c> ([MS-PPT] section 2.5.10) or the flags of a <c>NotesAtom</c> (section 2.5.12).</summary>
/// <param name="Geometry">The <c>geom</c> value.</param>
/// <param name="PlaceholderTypes">The eight entries of <c>rgPlaceholderTypes</c>.</param>
/// <param name="MasterIdRef">The master.</param>
/// <param name="Flags">The <c>SlideFlags</c>.</param>
internal sealed record SlideAtom(uint Geometry, byte[] PlaceholderTypes, uint MasterIdRef, ushort Flags)
{
    private const int AtomLength = 22;
    private const int NotesAtomLength = 6;

    /// <summary>Gets the atom of a page without one: a blank page that follows its master.</summary>
    internal static SlideAtom Missing { get; } = new((uint)PptSlideGeometry.Blank, new byte[8], 0, 7);

    /// <summary>Gets a value indicating whether the page shows the shapes of its master.</summary>
    internal bool FollowsMasterObjects => (Flags & 1) != 0;

    /// <summary>Gets a value indicating whether the page has the color scheme of its master.</summary>
    internal bool FollowsMasterScheme => (Flags & 2) != 0;

    /// <summary>Gets a value indicating whether the page has the background of its master.</summary>
    internal bool FollowsMasterBackground => (Flags & 4) != 0;

    /// <summary>Reads the <c>SlideAtom</c> of a container.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The slide or master.</param>
    /// <returns>The atom, or <see cref="Missing"/>.</returns>
    internal static SlideAtom Read(RecordReader reader, in RecordEntry container)
    {
        if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.SlideAtom, AtomLength, out _, out ReadOnlySequence<byte> body))
        {
            return Missing;
        }

        byte[] types = body.Slice(4, 8).ToArray();
        return new SlideAtom(DocumentReports.ReadUInt32(body, 0), types, DocumentReports.ReadUInt32(body, 12), ReadUInt16(body, 20));
    }

    /// <summary>Reads the flags of the <c>NotesAtom</c> of a container.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The notes page.</param>
    /// <returns>An atom with the flags.</returns>
    internal static SlideAtom ReadNotes(RecordReader reader, in RecordEntry container)
    {
        return DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.NotesAtom, NotesAtomLength, out _, out ReadOnlySequence<byte> body)
            ? Missing with { Flags = ReadUInt16(body, 4) }
            : Missing;
    }

    private static ushort ReadUInt16(in ReadOnlySequence<byte> body, int offset)
    {
        Span<byte> bytes = stackalloc byte[2];
        body.Slice(offset, 2).CopyTo(bytes);
        return BitConverter.IsLittleEndian ? BitConverter.ToUInt16(bytes) : (ushort)(bytes[0] | (bytes[1] << 8));
    }
}

/// <summary>Reads the records that all kinds of pages have.</summary>
internal static class PageRecords
{
    private const ushort PageSchemeInstance = 1;
    private const ushort NameInstance = 3;

    /// <summary>Reads the color scheme of a page.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The page.</param>
    /// <returns>The scheme, or <see langword="null"/>.</returns>
    internal static PptColorScheme? ReadScheme(RecordReader reader, in RecordEntry container)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.ColorSchemeAtom
                && child.Header.Instance == PageSchemeInstance
                && reader.TryGetBody(child, PptColorScheme.AtomLength, out ReadOnlySequence<byte> body))
            {
                return PptColorScheme.Read(body);
            }
        }

        return null;
    }

    /// <summary>Reads a name of a page.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The page.</param>
    /// <param name="instance">The instance: 3 for <c>SlideNameAtom</c>, 2 for <c>TemplateNameAtom</c>.</param>
    /// <returns>The name, or <see langword="null"/> when there is none or it is empty.</returns>
    internal static string? ReadName(RecordReader reader, in RecordEntry container, ushort instance = NameInstance)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.CString && child.Header.Instance == instance)
            {
                string name = Text.TextBodyFiller.ToRunText(CStringAtom.Read(reader, child, out _));
                return name.Length == 0 ? null : name;
            }
        }

        return null;
    }

    /// <summary>Declares the background of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The drawing of the page.</param>
    internal static void SetBackground(SlideBase page, in DrawingResult drawing)
    {
        if (drawing.RoundTripBackground is { } background)
        {
            page.Background.StyleReference = background.StyleReference;
            if (background.Properties is { } properties)
            {
                page.Background.Properties = properties;
            }
        }
        else if (drawing.Background is { } fill)
        {
            page.Background.Properties = new BackgroundProperties(fill);
        }
    }

    /// <summary>Keeps a record with its header on a page.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="record">The record.</param>
    /// <param name="page">The page.</param>
    internal static void Preserve(RecordReader reader, in RecordEntry record, SlideBase page)
    {
        byte[] bytes = new byte[RecordHeader.Size + (int)record.BodyLength];
        reader.Tail(record.Offset).Slice(0, bytes.Length).CopyTo(bytes);
        if (record.IsClamped)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)record.BodyLength);
        }

        string name = RecordTypeTable.TryGet(record.Header.Type, out RecordTypeInfo info)
            ? info.GetName()
            : "RT_Unknown_" + record.Header.Type.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        page.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, name, bytes));
    }

    /// <summary>Reads the tags of a page and keeps its records that no reader knows.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="container">The page.</param>
    /// <param name="page">The page of the model.</param>
    internal static void PreserveUnknown(PptLoadContext context, RecordReader reader, in RecordEntry container, SlideBase page)
    {
        ProgTagMapper.ApplyPage(reader, container, page, context.Reporter);
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.RoundTripSlideSyncInfo12
                || (context.RoundTrip is not null && IsPayloadOf(page, (RecordType)child.Header.Type))
                || context.Classifier.Classify(child, container.Header.Type) != RecordPlacement.Known)
            {
                Preserve(reader, child, page);
            }
        }
    }

    // A save writes a payload again as it was, if nothing that it describes has changed. The layouts in a main master are pages of their own.
    private static bool IsPayloadOf(SlideBase page, RecordType type)
    {
        return RoundTripKeeper.IsKept(type) && (type != RecordType.RoundTripContentMasterInfo12Atom || page is SlideLayout);
    }
}
