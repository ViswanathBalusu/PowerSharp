// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>A shape of a drawing with what the page decided about it.</summary>
/// <param name="Shape">The shape, or <see langword="null"/> for the slide image that a notes page gets when it has none.</param>
/// <param name="Frame">Where it is.</param>
/// <param name="PlacementId">The placeholder type, or 0.</param>
/// <param name="Position">The position of the placeholder.</param>
/// <param name="HeaderFooterId">The type of a header, footer, date or number that is written as a text box, or 0.</param>
internal readonly record struct DrawnShape(Shape? Shape, ShapeFrame Frame, byte PlacementId, int Position, byte HeaderFooterId);

/// <summary>
/// Writes the drawing of a page with its placeholders and text boxes (FR-PPT-316, FR-PPT-317, FR-PPT-318); <see cref="Collect"/> says which shapes a page has in the file.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content masters</b> repeat the title and body of their main master, and have the dates, footers, numbers and other shapes of the layout. The placeholders of the layout are only in the
/// round-trip record (measured).
/// </para>
/// <para>
/// <b>Dates, footers and numbers</b> of slides and notes pages are text boxes with a round-trip atom that says what they are. Without round-trip records the page has none: the
/// headers and footers settings of the slide show those of the master.
/// </para>
/// <para>
/// <b>Slide image.</b> A notes page has one in any case, because PowerPoint does not open the notes view of a page without it.
/// </para>
/// </remarks>
internal static class PlaceholderDrawing
{
    private const uint GroupFlags = 0x005;
    private const uint BackgroundFlags = 0xC00;
    private const uint ShapeFlags = 0xA00;
    private const uint FollowsMasterFlags = 0x220;
    private const ushort Rectangle = 1;
    private const ushort TextBox = 202;
    private const byte PropertiesVersion = 3;
    private const byte ShapeVersion = 2;
    private const byte ObjectPlacement = 0x13;
    private const ushort MasterShapeProperty = 0x0301;

    private static readonly (ushort Id, uint Value)[] s_background =
        [(0x0181, 0x0800_0000), (0x0183, 0x0800_0005), (0x01BF, 0x0010_0010), (0x01FF, 0x0008_0000), (0x0304, 9), (0x033F, 0x0001_0001)];

    // No fill and no line, which the format otherwise gives every shape.
    private static readonly (ushort Id, uint Value)[] s_plain = [(0x01BF, 0x0010_0000), (0x01FF, 0x0008_0000)];

    /// <summary>Gives the shapes of a page in the order of the drawing.</summary>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    /// <returns>The shapes, groups and pictures included.</returns>
    internal static List<DrawnShape> Collect(PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        var result = new List<DrawnShape>();
        if (page.Role == PptPageRole.ContentMaster)
        {
            foreach (Shape shape in page.Master!.Page.Shapes.Shapes)
            {
                if (shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.Body })
                {
                    Add(result, shape, page, context);
                }
            }
        }

        bool hasSlideImage = false;
        foreach (Shape shape in page.Page.Shapes.Shapes)
        {
            if (page.Role == PptPageRole.ContentMaster && shape.Placeholder is { } marker && !IsHeaderFooterItem(marker.Type))
            {
                continue;
            }

            hasSlideImage |= shape.Placeholder is { Type: PlaceholderType.SlideImage };
            Add(result, shape, page, context);
        }

        if (page.Role == PptPageRole.Notes && !hasSlideImage)
        {
            result.Insert(0, new DrawnShape(null, FindSlideImageFrame(context), 0x0B, 0, 0));
            for (int i = 1; i < result.Count; i++)
            {
                result[i] = result[i].PlacementId == 0 ? result[i] : result[i] with { Position = result[i].Position + 1 };
            }
        }

        return result;
    }

    /// <summary>Gets whether a shape of a layout is in the drawing of its content master and not in the round-trip record.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for a date, footer, number or a shape that is no placeholder.</returns>
    internal static bool IsDrawnInContentMaster(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Placeholder is not { } marker || IsHeaderFooterItem(marker.Type);
    }

    /// <summary>Writes the <c>DrawingContainer</c> of a page with its placeholders and text boxes.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    internal static void Write(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        List<DrawnShape> shapes = Collect(page, context);
        _ = shapes.RemoveAll(static drawn => drawn.PlacementId == 0 && drawn.Shape is not ITextBodyOwner { TextBody: not null });
        uint group = context.ShapeIds.BeginDrawing(page.DrawingNumber);
        uint[] ids = new uint[shapes.Count];
        for (int i = 0; i < ids.Length; i++)
        {
            ids[i] = context.ShapeIds.Next();
        }

        writer.BeginContainer((ushort)RecordType.Drawing);
        writer.BeginContainer((ushort)RecordType.OfficeArtDgContainer);
        writer.BeginAtom((ushort)RecordType.OfficeArtFDG, instance: (ushort)page.DrawingNumber);
        writer.WriteUInt32((uint)shapes.Count + 1);
        writer.WriteUInt32(ids.Length > 0 ? ids[^1] : group);
        writer.EndAtom();
        writer.BeginContainer((ushort)RecordType.OfficeArtSpgrContainer);
        writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
        writer.WriteAtom((ushort)RecordType.OfficeArtFSPGR, stackalloc byte[16], version: 1);
        WriteHeader(writer, 0, group, GroupFlags);
        writer.EndContainer();
        for (int i = 0; i < ids.Length; i++)
        {
            WriteShape(writer, shapes[i], ids[i], page, context);
        }

        writer.EndContainer();
        writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
        WriteHeader(writer, Rectangle, group + 1, BackgroundFlags);
        WriteProperties(writer, s_background);
        writer.EndContainer();
        writer.EndContainer();
        writer.EndContainer();
    }

    /// <summary>Writes the client anchor of a shape on a page.</summary>
    /// <param name="writer">The writer, in the container of the shape.</param>
    /// <param name="frame">Where the shape is.</param>
    internal static void WriteAnchor(RecordWriter writer, ShapeFrame frame)
    {
        ArgumentNullException.ThrowIfNull(writer);
        long left = MasterUnits.FromLength(frame.X);
        long top = MasterUnits.FromLength(frame.Y);
        long right = MasterUnits.FromLength(frame.X + frame.Width);
        long bottom = MasterUnits.FromLength(frame.Y + frame.Height);
        ReadOnlySpan<long> values = [top, left, right, bottom];
        bool isSmall = true;
        foreach (long value in values)
        {
            isSmall &= value is >= short.MinValue and <= short.MaxValue;
        }

        writer.BeginAtom((ushort)RecordType.OfficeArtClientAnchor);
        foreach (long value in values)
        {
            if (isSmall)
            {
                writer.WriteInt16((short)value);
            }
            else
            {
                writer.WriteInt32((int)Math.Clamp(value, int.MinValue, int.MaxValue));
            }
        }

        writer.EndAtom();
    }

    private static bool IsHeaderFooterItem(PlaceholderType type)
    {
        return type is PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber or PlaceholderType.Header;
    }

    private static void Add(List<DrawnShape> target, Shape shape, PptPageEntry page, PptWriteContext context)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        if (shape.Placeholder is not { } marker)
        {
            target.Add(new DrawnShape(shape, frame, 0, 0, 0));
            return;
        }

        bool isPage = page.Role is PptPageRole.Slide or PptPageRole.Notes;
        _ = PlaceholderMap.TryGetPlacementId(marker.Type, marker.Orientation, page.Role == PptPageRole.ContentMaster ? PageKind.Master : page.Page.Kind, out byte placement);
        if (isPage && IsHeaderFooterItem(marker.Type))
        {
            // Without round-trip records the settings of a slide say what it shows. A notes page has no such settings, so its items stay as plain text.
            bool isMarked = context.Plan.WritesRoundTripRecords;
            if (isMarked || page.Role == PptPageRole.Notes)
            {
                target.Add(new DrawnShape(shape, frame, 0, 0, isMarked ? placement : (byte)0));
            }

            return;
        }

        int position = page.Role != PptPageRole.Slide ? target.FindAll(static drawn => drawn.PlacementId != 0).Count
            : context.Plan.WritesRoundTripRecords ? -1
            : TakePosition(target, SlideWriter.GetLayoutRow((Slide)page.Page), placement);
        target.Add(new DrawnShape(shape, frame, placement, position, 0));
    }

    // The position of a placeholder is the slot of its layout; a placeholder that has none was added to the slide.
    private static int TakePosition(List<DrawnShape> used, SlideLayoutRow row, byte placement)
    {
        ReadOnlySpan<byte> types = row.Placeholders.AsSpan();
        for (int i = 0; i < types.Length; i++)
        {
            if (types[i] == placement && !used.Exists(drawn => drawn.PlacementId != 0 && drawn.Position == i))
            {
                return i;
            }
        }

        return -1;
    }

    private static ShapeFrame FindSlideImageFrame(PptWriteContext context)
    {
        if (context.Presentation.NotesMaster is { } master)
        {
            foreach (Shape shape in master.Shapes.Shapes)
            {
                if (shape.Placeholder is { Type: PlaceholderType.SlideImage })
                {
                    return shape.GetEffectiveFrame().Value;
                }
            }
        }

        // The upper part of the page, as wide as a slide of its height.
        Size2D notes = context.Presentation.NotesSize;
        SlideSize slide = context.Presentation.SlideSize;
        var height = new Length(notes.Height.Emu * 3 / 8);
        var width = new Length(Math.Min(notes.Width.Emu * 9 / 10, (long)((double)height.Emu * slide.Width.Emu / Math.Max(slide.Height.Emu, 1))));
        return new ShapeFrame(new Length((notes.Width.Emu - width.Emu) / 2), new Length(notes.Height.Emu / 13), width, height, Angle.Zero, false, false);
    }

    private static void WriteShape(RecordWriter writer, in DrawnShape drawn, uint id, PptPageEntry page, PptWriteContext context)
    {
        PptShapeText? text = null;
        PptTextType type = drawn.Shape is { } source ? PptTextWriter.GetTextType(source, page.Role == PptPageRole.ContentMaster ? PageKind.Master : page.Page.Kind) : PptTextType.Other;
        if (drawn.Shape is ITextBodyOwner { TextBody: { } body })
        {
            // The body of a master that a content master repeats is text of the master.
            PageKind kind = page.Role == PptPageRole.ContentMaster ? PageKind.Master : page.Page.Kind;
            text = context.Text.Create(body, type, context.GetStyles(page), kind);
        }

        bool isMaster = page.Role is PptPageRole.MainMaster or PptPageRole.ContentMaster or PptPageRole.TitleMaster;
        if (drawn.PlacementId != 0 && isMaster)
        {
            context.AddMasterShape(page, type, id);
        }

        uint masterShape = drawn.PlacementId != 0 && page.Role == PptPageRole.Slide ? context.FindMasterShape(page, type) : 0;
        writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
        WriteHeader(writer, drawn.PlacementId != 0 ? Rectangle : TextBox, id, masterShape != 0 ? FollowsMasterFlags : ShapeFlags);
        WriteProperties(writer, masterShape != 0 ? [(MasterShapeProperty, masterShape)] : s_plain);
        WriteAnchor(writer, drawn.Frame);
        writer.BeginContainer((ushort)RecordType.OfficeArtClientData);
        WritePlaceholder(writer, drawn, context);
        if (drawn.Shape is { } shape)
        {
            context.Stage.WriteShapeRecords(writer, shape, page);
        }

        WriteTags(writer, drawn.Shape, text);
        writer.EndContainer();
        text?.WriteTextBox(writer);
        writer.EndContainer();
    }

    private static void WritePlaceholder(RecordWriter writer, in DrawnShape drawn, PptWriteContext context)
    {
        if (drawn.HeaderFooterId != 0)
        {
            writer.WriteAtom((ushort)RecordType.RoundTripHFPlaceholder12Atom, [drawn.HeaderFooterId]);
        }

        if (drawn.PlacementId == 0)
        {
            return;
        }

        // PowerPoint 97 knows neither pictures nor vertical objects as placeholders; an object stands for them.
        bool isNew = drawn.PlacementId is PlaceholderMap.Picture or PlaceholderMap.VerticalObject;
        writer.BeginAtom((ushort)RecordType.PlaceholderAtom);
        writer.WriteInt32(drawn.Position);
        writer.WriteByte(isNew ? ObjectPlacement : drawn.PlacementId);
        writer.WriteByte(PlaceholderMap.FromSize(drawn.Shape?.Placeholder?.Size ?? PlaceholderSize.Full));
        writer.WriteUInt16(0);
        writer.EndAtom();
        if (isNew && context.Plan.WritesRoundTripRecords)
        {
            writer.WriteAtom((ushort)RecordType.RoundTripNewPlaceholderId12Atom, [drawn.PlacementId]);
        }
    }

    private static void WriteTags(RecordWriter writer, Shape? shape, PptShapeText? text)
    {
        TagCollection? strings = shape?.ExistingCustomData?.Tags;
        if (strings is not { Count: > 0 } && text is not { HasTags: true })
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.ProgTags);
        if (strings is not null)
        {
            ProgTagWriter.WriteStrings(writer, strings);
        }

        text?.WriteTags(writer);
        writer.EndContainer();
    }

    private static void WriteHeader(RecordWriter writer, ushort type, uint id, uint flags)
    {
        Span<byte> body = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(body, id);
        BinaryPrimitives.WriteUInt32LittleEndian(body[4..], flags);
        writer.WriteAtom((ushort)RecordType.OfficeArtFSP, body, ShapeVersion, type);
    }

    private static void WriteProperties(RecordWriter writer, ReadOnlySpan<(ushort Id, uint Value)> properties)
    {
        writer.BeginAtom((ushort)RecordType.OfficeArtFOPT, PropertiesVersion, (ushort)properties.Length);
        foreach ((ushort id, uint value) in properties)
        {
            writer.WriteUInt16(id);
            writer.WriteUInt32(value);
        }

        writer.EndAtom();
    }
}
