// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the <c>DrawingContainer</c> of a page: the group around the shapes, the shapes, the background and the rules of the connectors ([MS-ODRAW] 2.2.13, FR-PPT-321, FR-PPT-322).
/// </summary>
/// <remarks>
/// <para>
/// <b>Identifiers</b> come from <see cref="ShapeIdAllocator"/>. A shape whose identifier does not lie in the clusters of its drawing gets another one, and with round-trip records its own one
/// in a <c>RoundTripShapeId12Atom</c>.
/// </para>
/// <para>
/// <b>Graphic frames</b> with a preview picture are written as that picture, OLE objects, media and controls together with their object. A frame that has neither has no form in the file and is
/// reported with <c>PS0102</c>, once for each kind; tables get their own writer.
/// </para>
/// <para>
/// <b>Rules.</b> PowerPoint writes a rule for each connector, also for one without a connection (measured).
/// </para>
/// </remarks>
internal static class DrawingWriter
{
    private const uint GroupFlags = (uint)(OfficeArtShapeFlags.Group | OfficeArtShapeFlags.Patriarch);
    private const uint BackgroundFlags = (uint)(OfficeArtShapeFlags.Background | OfficeArtShapeFlags.HaveShapeType);
    private const ushort Rectangle = 1;
    private const byte RuleVersion = 1;
    private const uint NoSite = uint.MaxValue;

    /// <summary>Writes the drawing of a page.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    internal static void Write(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        List<DrawnShape> shapes = PlaceholderDrawing.Collect(page, context);
        _ = shapes.RemoveAll(drawn => drawn.Control is { } control ? !CanWrite(control, page, context) : drawn.Shape is { } shape && !CanWrite(shape, context));
        var order = new List<Shape?>(shapes.Count);
        foreach (DrawnShape drawn in shapes)
        {
            AddTree(order, drawn.Shape, context);
        }

        uint[] wanted = new uint[order.Count];
        for (int i = 0; i < wanted.Length; i++)
        {
            wanted[i] = order[i] is { HasId: true } shape ? shape.Id : 0;
        }

        DrawingShapeIds ids = context.ShapeIds.Allocate(page.DrawingNumber, wanted);
        for (int i = 0; i < wanted.Length; i++)
        {
            if (order[i] is { } known)
            {
                context.FileShapeIds[known] = ids.Shapes[i];
            }
        }

        EffectiveTheme theme = page.Page.GetEffectiveTheme();
        var format = new FormatPropertyWriter(context.Stage, theme);
        var shapeWriter = new ShapeWriter(context, page, format, ids.Shapes);
        writer.BeginContainer((ushort)RecordType.Drawing);
        writer.BeginContainer((ushort)RecordType.OfficeArtDgContainer);
        writer.BeginAtom((ushort)RecordType.OfficeArtFDG, instance: (ushort)page.DrawingNumber);
        writer.WriteUInt32((uint)wanted.Length + 1);
        writer.WriteUInt32(ids.Shapes.Length > 0 ? ids.Last : ids.Group);
        writer.EndAtom();
        writer.BeginContainer((ushort)RecordType.OfficeArtSpgrContainer);
        writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
        writer.WriteAtom((ushort)RecordType.OfficeArtFSPGR, stackalloc byte[16], version: 1);
        ShapeWriter.WriteHeader(writer, 0, ids.Group, GroupFlags);
        writer.EndContainer();
        foreach (DrawnShape drawn in shapes)
        {
            context.Scope.Cancellation.ThrowIfCancellationRequested();
            shapeWriter.Write(writer, drawn);
        }

        writer.EndContainer();
        WriteBackground(writer, page, format, ids.Background);
        WriteRules(writer, order, ids.Shapes);
        writer.EndContainer();
        writer.EndContainer();
    }

    /// <summary>Gives the picture that stands for a graphic frame in the file.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The picture, or <see langword="null"/> when the shape has another form or none.</returns>
    internal static PictureFill? GetPreview(Shape shape)
    {
        return shape is IPreviewImageOwner { PreviewImage: { } preview } ? preview : null;
    }

    /// <summary>Gets whether a shape has a form in the file.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="context">The save, which has the external objects and what stands for other shapes.</param>
    /// <returns><see langword="false"/> for a graphic frame without a preview picture and without an object.</returns>
    internal static bool HasForm(Shape shape, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Forms.Get(shape) is { } form ? form.HasForm : context.Stage.AddObject(shape) != 0 || shape is AutoShape or Connector or PictureFrame or GroupShape or Table || GetPreview(shape) is not null;
    }

    private static bool CanWrite(Shape shape, PptWriteContext context)
    {
        bool hasForm = HasForm(shape, context);

        // Media that become a picture have a report of their own, and a plan has the shapes without records.
        if (shape is OleObjectFrame ? context.Stage.AddObject(shape) == 0 : !hasForm && !context.Losses.IsPlanned)
        {
            return Report(shape.Kind.ToString(), shape.Name, shape, hasForm, context) && hasForm;
        }

        return hasForm;
    }

    private static bool CanWrite(ActiveXControl control, PptPageEntry page, PptWriteContext context)
    {
        if (context.Stage.AddControl(control, page) != 0)
        {
            return true;
        }

        return Report("Control", control.Name, control, control.Fallback is not null, context);
    }

    // Tells whether the picture is written.
    private static bool Report(string kind, string name, object element, bool hasPicture, PptWriteContext context)
    {
        return context.Losses.Report(
            DiagnosticDescriptors.ContentNotConvertible,
            hasPicture ? ConversionLossKind.Rasterized : ConversionLossKind.Dropped,
            hasPicture ? LossSeverity.Major : LossSeverity.DataLoss,
            "object." + kind,
            hasPicture ? "written as its picture: the format has no form for the object" : "omitted: the format has no form for the object, and it has no picture",
            element,
            arguments: [new KeyValuePair<string, string>("kind", kind), new KeyValuePair<string, string>("name", MessageText.Sanitize(name))],
            key: kind);
    }

    // The order in which ShapeWriter takes the identifiers: a group before its children.
    private static void AddTree(List<Shape?> order, Shape? shape, PptWriteContext context)
    {
        order.Add(shape);
        if (shape is Table table)
        {
            order.AddRange(new Shape?[context.GetTable(table).Parts.Count]);
        }

        if ((shape is null ? null : context.Forms.Get(shape)?.Group ?? shape as GroupShape) is { } group)
        {
            foreach (Shape child in group.Shapes)
            {
                if (CanWrite(child, context))
                {
                    AddTree(order, child, context);
                }
                else
                {
                    _ = context.Omitted.Add(child);
                }
            }
        }
    }

    // A page without a background of its own has this shape too, and its flags say that it shows the one of its master.
    private static void WriteBackground(RecordWriter writer, PptPageEntry page, FormatPropertyWriter format, uint id)
    {
        var properties = new OfficeArtPropertyWriter();
        if (page.Page.BackgroundOrNull is { HasContent: true } || page.Role is PptPageRole.MainMaster)
        {
            Fill fill = page.Page.GetEffectiveBackground().Fill.Value;
            format.WriteFill(properties, fill is NoFill or GroupFill ? Fill.Solid(ColorSpec.FromScheme(SchemeColor.Background1)) : fill);
        }
        else
        {
            properties.Set(PropertyIds.FillColor, 0x0800_0000u);
            properties.Set(PropertyIds.FillBackColor, 0x0800_0005u);
            properties.SetBoolean(PropertyIds.FillBooleans, 4, true);
        }

        properties.SetBoolean(PropertyIds.LineBooleans, 3, false);
        properties.Set(PropertyIds.BlackWhiteMode, 9u);
        properties.SetBoolean(PropertyIds.ShapeBooleans, 0, true);
        writer.BeginContainer((ushort)RecordType.OfficeArtSpContainer);
        ShapeWriter.WriteHeader(writer, Rectangle, id, BackgroundFlags);
        properties.Write(writer);
        writer.EndContainer();
    }

    private static void WriteRules(RecordWriter writer, List<Shape?> shapes, uint[] ids)
    {
        if (!shapes.Exists(static shape => shape is Connector))
        {
            return;
        }

        var places = new Dictionary<uint, uint>(shapes.Count);
        for (int i = 0; i < ids.Length; i++)
        {
            if (shapes[i] is { } shape)
            {
                _ = places.TryAdd(shape.Id, ids[i]);
            }
        }

        writer.BeginContainer((ushort)RecordType.OfficeArtSolverContainer);
        uint number = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            if (shapes[i] is not Connector connector)
            {
                continue;
            }

            (uint start, uint startSite) = GetEnd(connector.Start, places);
            (uint end, uint endSite) = GetEnd(connector.End, places);
            writer.BeginAtom((ushort)RecordType.OfficeArtFConnectorRule, RuleVersion);
            writer.WriteUInt32(++number);
            writer.WriteUInt32(start);
            writer.WriteUInt32(end);
            writer.WriteUInt32(ids[i]);
            writer.WriteUInt32(startSite);
            writer.WriteUInt32(endSite);
            writer.EndAtom();
        }

        writer.EndContainer();
    }

    private static (uint Shape, uint Site) GetEnd(ConnectionEnd? end, Dictionary<uint, uint> places)
    {
        return end is { } connected && places.TryGetValue(connected.ShapeId, out uint id) ? (id, (uint)Math.Max(connected.SiteIndex, 0)) : (0, NoSite);
    }
}
