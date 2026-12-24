// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Geometry;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// Chooses the shape of the model for a shape of the file and gives it its frame, geometry, formatting and metadata (FR-PPT-135, FR-PPT-150 to
/// FR-PPT-152, T22.08.05).
/// </summary>
/// <param name="group">The drawing group of the document.</param>
internal sealed class ShapeKindMapper(DrawingGroup group)
{
    private const ushort Balloon = 17;
    private const ushort Line = 20;
    private const ushort HostControl = 201;
    private const ushort TextBox = 202;

    /// <summary>The drawing group of the document.</summary>
    internal DrawingGroup Group => group;

    private DiagnosticsReporter Reporter => group.Sources.Reporter;

    /// <summary>Tells which kind of shape a shape of the file becomes.</summary>
    /// <param name="source">The shape of the file.</param>
    /// <param name="isGroup">Whether it is the first shape of a group container.</param>
    /// <returns>The kind.</returns>
    internal static ShapeKind GetKind(OfficeArtShape source, bool isGroup)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (isGroup)
        {
            return ShapeKind.Group;
        }

        if (source.Is(OfficeArtShapeFlags.OleShape))
        {
            return ShapeKind.OleObject;
        }

        // Without the flag PowerPoint makes connectors of plain lines only, and not of a line with text, because a connector has no text.
        if (source.Is(OfficeArtShapeFlags.Connector) || (source.ShapeType == Line && source.ClientTextbox is null))
        {
            return ShapeKind.Connector;
        }

        if (source.Properties.GetUInt32(PropertyIds.Picture, 0) != 0 || HasLink(source.Properties))
        {
            return ShapeKind.Picture;
        }

        return source.ShapeType == TextBox ? ShapeKind.TextBox : ShapeKind.AutoShape;
    }

    /// <summary>Creates the shape without its content, which <see cref="Complete"/> sets when the shape is in its tree.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="source">The shape of the file.</param>
    /// <param name="contents">Its client data.</param>
    /// <param name="page">The page.</param>
    /// <param name="inGroup">Whether the shape is in a group.</param>
    /// <param name="isGroup">Whether it is the first shape of a group container.</param>
    /// <returns>The shape; <see langword="null"/> when it became a control of the slide.</returns>
    internal Shape? Create(RecordReader reader, OfficeArtShape source, PptClientData contents, SlideBase page, bool inGroup, bool isGroup)
    {
        ArgumentNullException.ThrowIfNull(contents);
        if (!isGroup && TryAddControl(reader, source, contents, page, inGroup))
        {
            return null;
        }

        ShapeKind kind = GetKind(source, isGroup);
        if (kind == ShapeKind.Group)
        {
            var made = new GroupShape();
            if (AnchorMapper.MapGroup(reader, source, inGroup) is { } groupTransform)
            {
                made.DeclaredGroupTransform = groupTransform;
            }

            return made;
        }

        Shape shape = kind switch
        {
            ShapeKind.OleObject => CreateOle(source, contents),
            ShapeKind.Picture or ShapeKind.AutoShape when contents.ExternalObjectId is { } id && group.Media?.Create(id, reader, contents.Click) is { } media => media,
            ShapeKind.Connector => new Connector(),
            ShapeKind.Picture => new PictureFrame(),
            _ => new AutoShape { IsTextBox = kind == ShapeKind.TextBox },
        };
        DeclaredTransform? transform = AnchorMapper.MapShape(reader, source, inGroup);
        if (source.ShapeType == Balloon && transform?.Extent is { } extent)
        {
            // The anchor of this type includes the tail; the preset has the size of the body.
            transform = transform with { Extent = new Size2D(extent.Width, new Length((long)Math.Round(extent.Height.Emu * (18000d / 21600)))) };
        }

        shape.DeclaredTransform = transform;
        return shape;
    }

    /// <summary>Sets the geometry, the formatting, the metadata, the text frame and the preserved content of a shape that is in its tree.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="source">The shape of the file.</param>
    /// <param name="contents">Its client data.</param>
    /// <param name="shape">The shape.</param>
    internal void Complete(RecordReader reader, OfficeArtShape source, PptClientData contents, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(contents);
        ArgumentNullException.ThrowIfNull(shape);
        bool isPlaceholder = contents.IsPlaceholder;
        OfficeArtProperties properties = source.Properties;
        var context = new ShapeFormatContext(properties, source.ShapeType, isPlaceholder, group.Blips, Reporter);
        (double width, double height) = shape.DeclaredTransform?.Extent is { } extent ? (extent.Width.Emu, extent.Height.Emu) : (0d, 0d);
        switch (shape)
        {
            case AutoShape auto when WordArtMapper.IsWordArt(source.ShapeType, properties):
                CompleteWordArt(context, auto, width, height);
                break;
            case AutoShape auto:
                auto.Geometry = CreateGeometry(context, width, height, source.Container.Offset);
                auto.UseBackgroundFill = Format(context, shape, auto.Format);
                if (source.ClientTextbox is not null)
                {
                    TextBoxPropertiesMapper.Apply(properties, isPlaceholder, auto.EnsureTextBody().Properties);
                }

                break;
            case Connector connector:
                connector.Geometry = CreateGeometry(context, width, height, source.Container.Offset);
                _ = Format(context, shape, connector.Format);
                break;
            case PictureFrame picture:
                picture.Fill = MapPicture(reader, context, contents);
                picture.Geometry = CreateGeometry(context, width, height, source.Container.Offset);
                _ = Format(context, shape, picture.Format);
                break;
            case GroupShape when ShapeMetadataMapper.IsLegacyDiagram(source.Properties):
                group.Sources.Report?.LegacyDiagram(TargetOf(shape));
                break;
            default:
                break;
        }

        ShapeMetadataMapper.Apply(shape, source.Properties);
        shape.IsPhoto = contents.IsPhoto && shape is PictureFrame;
        Preserve(reader, source, contents, shape);
    }

    /// <summary>Creates the geometry of a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="offset">The offset of the shape in the stream, for reports.</param>
    /// <returns>The geometry; a rectangle when the custom geometry is not readable, which is reported with PS0907.</returns>
    internal ShapeGeometry CreateGeometry(ShapeFormatContext context, double width, double height, long offset)
    {
        ArgumentNullException.ThrowIfNull(context);
        OfficeArtProperties properties = context.Properties;
        MsosptEntry entry = MsosptMap.Get(context.ShapeType);
        int? Adjust(int number)
        {
            return properties.TryGet((ushort)(PropertyIds.AdjustValue + number - 1), out uint value) ? (int)value : null;
        }

        switch (entry.Kind)
        {
            case MsosptKind.Custom:
                CustomGeometry? custom = Geometry.CustomGeometryReader.Read(properties, width, height, group.Sources.Limits, out string? problem);
                if (problem is not null)
                {
                    ReportGeometry(problem, offset);
                }

                if (custom is not null)
                {
                    return custom;
                }

                break;
            case MsosptKind.Legacy when LegacyPresetGeometry.Create(context.ShapeType, Adjust) is { } legacy:
                return legacy;
            default:
                break;
        }

        return entry.Preset is { } preset
            ? new PresetGeometry(preset, AdjustValueMap.ToGuides(context.ShapeType, AdjustValueMap.Convert(context.ShapeType, Adjust, width, height)))
            : new PresetGeometry(PresetShape.Rectangle, []);
    }

    private static bool HasLink(OfficeArtProperties properties)
    {
        return LinkedPictureMapper.GetTarget(properties.GetString(PropertyIds.PictureName), properties.GetUInt32(PropertyIds.PictureFlags, 0)) is not null;
    }

    private static ElementRef? TargetOf(Shape shape)
    {
        return ElementRef.TryOf(shape, out ElementRef? reference) ? reference : null;
    }

    private static PictureFill MapPicture(RecordReader reader, ShapeFormatContext context, PptClientData contents)
    {
        if (contents.Recolor is not RecordEntry recolor)
        {
            return BlipPropertiesMapper.Map(context);
        }

        // The atom has at most 128 colors and fills; what is longer is no recoloring.
        const int MaxLength = 8192;
        return BlipPropertiesMapper.Map(context, recolor.BodyLength <= MaxLength ? reader.Body(recolor).ToArray() : default);
    }

    /// <summary>Keeps what the model has no place for with the shape.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="source">The binary shape.</param>
    /// <param name="contents">What the client data says.</param>
    /// <param name="shape">The shape.</param>
    internal static void Preserve(RecordReader reader, OfficeArtShape source, PptClientData contents, Shape shape)
    {
        PreservedRecords.AddUnmapped(shape, source.Properties);
        if (contents.Recolor is RecordEntry recolor)
        {
            PreservedRecords.Add(shape, reader, recolor);
        }

        foreach (RecordEntry record in contents.Unknown)
        {
            PreservedRecords.Add(shape, reader, record);
        }
    }

    /// <summary>Gives a cell of a table the fill and the text box of its shape. A cell without a fill declares none.</summary>
    /// <param name="source">The shape.</param>
    /// <param name="cell">The cell.</param>
    internal void CompleteCell(OfficeArtShape source, TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(cell);
        OfficeArtProperties properties = source.Properties;
        if (FillMapper.Map(new ShapeFormatContext(properties, source.ShapeType, false, group.Blips, Reporter)).Fill is { } fill and not NoFill)
        {
            cell.Format.Fill = fill;
        }

        var box = new TextBodyProperties();
        TextBoxPropertiesMapper.Apply(properties, false, box);
        VerticalTextKind? direction = box.VerticalType is null or VerticalTextKind.Horizontal && box.Rotation is { } turn
            ? turn == Angle.Quarter ? VerticalTextKind.Vertical : turn.Units == 3 * Angle.Quarter.Units ? VerticalTextKind.Vertical270 : null
            : box.VerticalType is VerticalTextKind.Horizontal ? null : box.VerticalType;
        TextAnchor? anchor = box.Anchor is TextAnchor.Top ? null : box.Anchor;
        bool? isCentered = box.AnchorCenter == true ? true : null;
        if (box.InsetLeft is null && box.InsetTop is null && box.InsetRight is null && box.InsetBottom is null && direction is null && anchor is null && isCentered is null)
        {
            return;
        }

        CellFormat format = cell.Format;
        format.LoadMargins(box.InsetLeft, box.InsetTop, box.InsetRight, box.InsetBottom);
        format.Vertical = direction;
        format.Anchor = anchor;
        format.AnchorCenter = isCentered;
    }

    // The letters have the formatting; the shape around them has none.
    private void CompleteWordArt(ShapeFormatContext context, AutoShape shape, double width, double height)
    {
        shape.Geometry = new PresetGeometry(PresetShape.Rectangle, []);
        MappedFill fill = FillMapper.Map(context);
        EffectList? effects = ShadowMapper.Map(context, out PptLegacyShadowType? shadow);
        if (shadow is { } type)
        {
            group.Sources.Report?.LegacyShadow(type, TargetOf(shape));
        }

        WordArtMapper.Apply(context, shape.EnsureTextBody(), fill.Fill, LineMapper.Map(context), effects, width, height);
    }

    // Returns whether the shape shows the background of the slide.
    private bool Format(ShapeFormatContext context, Shape shape, ShapeFormat format)
    {
        MappedFill fill = FillMapper.Map(context);
        if (fill.Fill is not null)
        {
            format.Fill = fill.Fill;
        }

        if (LineMapper.Map(context) is { } line)
        {
            format.Line = line;
        }

        if (ShadowMapper.Map(context, out PptLegacyShadowType? shadow) is { } effects)
        {
            format.Effects = effects;
        }

        if (shadow is { } type)
        {
            group.Sources.Report?.LegacyShadow(type, TargetOf(shape));
        }

        if (Legacy3DMapper.Map(context) is { } scene)
        {
            format.Scene3D = scene.Scene;
            format.Shape3D = scene.Shape;
            group.Sources.Report?.LegacyThreeD(TargetOf(shape));
        }

        return fill.UsesBackground;
    }

    private OleObjectFrame CreateOle(OfficeArtShape source, PptClientData contents)
    {
        OfficeArtProperties properties = source.Properties;
        PictureFill? preview = properties.GetUInt32(PropertyIds.Picture, 0) == 0
            ? null
            : BlipPropertiesMapper.Map(new ShapeFormatContext(properties, source.ShapeType, false, group.Blips, Reporter));
        return group.OleObjects?.Create(contents.ExternalObjectId, preview) ?? OleObjectMapper.CreateEmpty(group.Sources.Presentation, preview);
    }

    // Only a slide has controls; one on a master or in a group stays a picture.
    private bool TryAddControl(RecordReader reader, OfficeArtShape source, PptClientData contents, SlideBase page, bool inGroup)
    {
        if (source.ShapeType != HostControl || inGroup || page is not Slide slide
            || contents.ExternalObjectId is not { } id || group.Controls is not { } controls || controls.Find(id) is not { } control)
        {
            return false;
        }

        DeclaredTransform? transform = AnchorMapper.MapShape(reader, source, inGroup);
        var frame = new ShapeFrame(
            transform?.Offset?.X ?? default,
            transform?.Offset?.Y ?? default,
            transform?.Extent?.Width ?? default,
            transform?.Extent?.Height ?? default,
            transform?.Rotation ?? default,
            transform?.FlipHorizontal ?? false,
            transform?.FlipVertical ?? false);
        PictureFill? fallback = source.Properties.GetUInt32(PropertyIds.Picture, 0) == 0
            ? null
            : BlipPropertiesMapper.Map(new ShapeFormatContext(source.Properties, source.ShapeType, false, group.Blips, Reporter));
        ActiveXControl made = controls.Create(control, source.Properties.GetString(PropertyIds.ShapeName) ?? string.Empty, frame);
        made.Fallback = fallback;
        slide.Controls.Add(made);
        return true;
    }

    private void ReportGeometry(string problem, long offset)
    {
        if (!Reporter.IsEnabled(DiagnosticDescriptors.InvalidGeometry))
        {
            return;
        }

        string key = offset.ToString(CultureInfo.InvariantCulture);
        Reporter.Report(
            DiagnosticDescriptors.InvalidGeometry,
            new DiagnosticLocation(RecordReader.DefaultPartName, offset),
            [
                new KeyValuePair<string, string>("guide", "OfficeArtFOPT"),
                new KeyValuePair<string, string>("reference", "Geometry"),
                new KeyValuePair<string, string>("reason", MessageText.Sanitize(problem)),
            ],
            key);
    }
}
