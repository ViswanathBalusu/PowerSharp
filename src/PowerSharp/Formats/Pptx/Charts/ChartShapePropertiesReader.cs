// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads <c>c:spPr</c> with the readers of chapter 10. A chart element has neither a transform nor a geometry of its own (spec 16 section 3.12); a file can have them, and they are kept like unknown content, as is
/// <c>bwMode</c>.
/// </summary>
/// <param name="content">The context of the part.</param>
internal sealed class ChartShapePropertiesReader(ChartReadContext content)
{
    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="format">The format, whose <see cref="ChartElementFormat.Shape"/> gets the content.</param>
    public void Read(ChartElementFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        ShapeFormat target = format.Shape;
        ShapeFormatReadDetails details = ShapeFormatReadDetails.Empty;
        content.ReadChildren(target, static (_, _) => false, (_, _) =>
        {
            ShapeFormatParts part = Classify();
            if (part == ShapeFormatParts.None || details.Has(part))
            {
                return ChildResult.Unread;
            }

            details = ReadPart(target, details, part);
            details = details with { Parts = details.Parts | part };
            return part == ShapeFormatParts.Extensions ? ChildResult.Uncounted : ChildResult.Read;
        });
        target.SetReadDetails(details);
        format.LoadDeclared();
    }

    private ShapeFormatReadDetails ReadPart(ShapeFormat target, ShapeFormatReadDetails details, ShapeFormatParts part)
    {
        PptxReadContext context = content.Context;
        PptxPartReader reader = content.Reader;
        IBlipReadHost images = content.Images;
        switch (part)
        {
            case ShapeFormatParts.Fill:
                FillReadResult fill = FillReader.Read(context, reader, images);
                target.Fill = fill.Fill;
                return details with { Fill = fill.Details };
            case ShapeFormatParts.Line:
                (LineProperties line, LineReadDetails lineDetails) = LineReader.Read(context, reader, images);
                target.Line = line;
                return details with { Line = lineDetails };
            case ShapeFormatParts.Effects when EffectDagMapping.IsEffectDag(reader):
                target.Effects = EffectDagMapping.Read(context, reader, images);
                return details with { EffectGraph = EffectDagMapping.GetReplaceableSource(target.Effects) };
            case ShapeFormatParts.Effects:
                (EffectList effects, EffectListReadDetails effectDetails) = EffectListReader.Read(context, reader, images);
                target.Effects = effects;
                return details with { Effects = effectDetails };
            case ShapeFormatParts.Scene3D:
                (Scene3D scene, ThreeDReadDetails sceneDetails) = ThreeDReader.ReadScene(context, reader, images);
                target.Scene3D = scene;
                return details with { Scene3D = sceneDetails };
            case ShapeFormatParts.Shape3D:
                (Shape3D shape, ThreeDReadDetails shapeDetails) = ThreeDReader.ReadShape(context, reader, images);
                target.Shape3D = shape;
                return details with { Shape3D = shapeDetails };
            default:
                return details with { Extensions = ExtensionListHandler.Default.Read(context, reader, content.Recorder, PptxNames.DrawingMl, "spPr", target) };
        }
    }

    private ShapeFormatParts Classify()
    {
        PptxPartReader reader = content.Reader;
        if (FillReader.IsFillChoice(reader))
        {
            return ShapeFormatParts.Fill;
        }

        if (LineReader.IsLine(reader))
        {
            return ShapeFormatParts.Line;
        }

        if (EffectListReader.IsEffectList(reader) || EffectDagMapping.IsEffectDag(reader))
        {
            return ShapeFormatParts.Effects;
        }

        if (ThreeDReader.IsScene3D(reader))
        {
            return ShapeFormatParts.Scene3D;
        }

        if (ThreeDReader.IsShape3D(reader))
        {
            return ShapeFormatParts.Shape3D;
        }

        return reader.LocalName == PptxNames.ExtLst && reader.NamespaceURI == PptxNames.DrawingMl ? ShapeFormatParts.Extensions : ShapeFormatParts.None;
    }
}
