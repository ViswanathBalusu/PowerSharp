// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Objects;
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
internal readonly record struct DrawnShape(Shape? Shape, ShapeFrame Frame, byte PlacementId, int Position, byte HeaderFooterId)
{
    /// <summary>Gets the control that is drawn; <see cref="Shape"/> is <see langword="null"/> then.</summary>
    internal ActiveXControl? Control { get; init; }
}

/// <summary>
/// Says which shapes a page has in the file and which of them are placeholders (FR-PPT-316, FR-PPT-317, FR-PPT-318); <see cref="DrawingWriter"/> writes them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content masters</b> repeat the title and body of their main master, and have the dates, footers, numbers and other shapes of the layout. The placeholders of the layout are only in the
/// round-trip record (measured). A shape that stands in front of placeholders of the layout stands in front of as many of the repeated ones, so that it covers no text and the reader finds
/// its place again.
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
    private const byte ObjectPlacement = 0x13;

    /// <summary>Gives the shapes of a page in the order of the drawing.</summary>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    /// <returns>The shapes, groups and pictures included.</returns>
    internal static List<DrawnShape> Collect(PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        var result = new List<DrawnShape>();
        Shape[] repeated = page.Role == PptPageRole.ContentMaster ? [.. page.Master!.Page.Shapes.Shapes.Where(static shape => shape.Placeholder is { Type: PlaceholderType.Title or PlaceholderType.Body })] : [];
        int written = 0;
        int before = 0;
        int all = repeated.Length == 0 ? 0 : page.Page.Shapes.Shapes.Count(static shape => !IsDrawnInContentMaster(shape));
        bool hasSlideImage = false;
        foreach (Shape shape in page.Page.Shapes.Shapes)
        {
            if (page.Role == PptPageRole.ContentMaster && !IsDrawnInContentMaster(shape))
            {
                before++;
                continue;
            }

            for (int behind = before == all ? repeated.Length : before; written < Math.Min(behind, repeated.Length); written++)
            {
                Add(result, repeated[written], page, context);
            }

            hasSlideImage |= shape.Placeholder is { Type: PlaceholderType.SlideImage };
            Add(result, shape, page, context);
        }

        for (; written < repeated.Length; written++)
        {
            Add(result, repeated[written], page, context);
        }

        if (page is { Role: PptPageRole.Slide, Page: Slide slide })
        {
            foreach (ActiveXControl control in slide.Controls)
            {
                result.Add(new DrawnShape(null, control.Frame, 0, 0, 0) { Control = control });
            }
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

    /// <summary>Writes what a shape is a placeholder of.</summary>
    /// <param name="writer">The writer, in the client data.</param>
    /// <param name="drawn">The shape.</param>
    /// <param name="context">The save.</param>
    internal static void WritePlaceholder(RecordWriter writer, in DrawnShape drawn, PptWriteContext context)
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

    /// <summary>Writes the tags of a shape with those of its text.</summary>
    /// <param name="writer">The writer, in the client data.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="text">Its text.</param>
    /// <param name="keepsAccessibility">Whether the title of the alternative text and the decorative mark need a tag, because nothing else in the file has them.</param>
    internal static void WriteTags(RecordWriter writer, Shape? shape, PptShapeText? text, bool keepsAccessibility = false)
    {
        TagCollection? strings = shape?.ExistingCustomData?.Tags;
        Shape? described = keepsAccessibility && shape is not null && AccessibilityTags.IsNeeded(shape) ? shape : null;
        if (strings is not { Count: > 0 } && text is not { HasTags: true } && described is null)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.ProgTags);
        if (strings is not null)
        {
            ProgTagWriter.WriteStrings(writer, strings);
        }

        if (described is not null)
        {
            AccessibilityTags.Write(writer, described);
        }

        text?.WriteTags(writer);
        writer.EndContainer();
    }
}
