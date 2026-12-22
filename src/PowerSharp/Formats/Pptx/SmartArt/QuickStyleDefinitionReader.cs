// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads a quick-style part, <c>dgm:styleDef</c> (SR-SMA-090 to SR-SMA-092), with the 3D and style readers of chapter 10.</summary>
internal static class QuickStyleDefinitionReader
{
    internal const string TextPath = "txPr";
    internal const string FlatTextPath = "txPr/flatTx";

    /// <summary>Reads the definition of a part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:styleDef</c>.</returns>
    public static QuickStyleDefinition? Read(PptxReadContext context, OpcPart part)
    {
        using PptxPartReader reader = context.OpenPart(part);
        return Read(context, reader);
    }

    /// <summary>Reads the definition from a reader that is before the first node of the part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:styleDef</c>.</returns>
    public static QuickStyleDefinition? Read(PptxReadContext context, PptxPartReader reader)
    {
        var element = DefinitionElementReader.Root(context, reader);
        if (!element.TryStart("styleDef"))
        {
            return null;
        }

        element.Attributes("uniqueId", "minVer");
        string uniqueId = element.Optional("uniqueId") ?? string.Empty;
        string? minVersion = element.Text("minVer");
        var header = new DefinitionHeaderReader(element);
        var labels = new List<QuickStyleLabel>();
        ThreeDSceneReadResult? scene = null;
        element.Children(name =>
        {
            switch (name)
            {
                case ThreeDReader.SceneName when scene is null:
                    scene = ReadScene(element);
                    return true;
                case "styleLbl":
                    labels.Add(ReadLabel(element));
                    return true;
                default:
                    return header.TryRead(name);
            }
        });
        return new QuickStyleDefinition
        {
            UniqueId = uniqueId,
            MinVersion = minVersion,
            Titles = header.Titles,
            Descriptions = header.Descriptions,
            Categories = header.Categories,
            Scene = scene?.Scene,
            SceneDetails = scene?.Details,
            Labels = labels,
            Preservation = element.CloseRoot(),
        };
    }

    private static ThreeDSceneReadResult ReadScene(DefinitionElementReader element)
    {
        element.WrappedAttributes(ThreeDReader.SceneName);
        return ThreeDReader.ReadScene(element.Context, element.Reader);
    }

    private static QuickStyleLabel ReadLabel(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("name");
        string labelName = element.Text("name") ?? string.Empty;
        ThreeDSceneReadResult? scene = null;
        ThreeDShapeReadResult? shape = null;
        ThreeDShapeReadResult? textShape = null;
        Text3DSpec? text = null;
        ShapeStyleReference? style = null;
        bool hasText = false;
        element.Children(name =>
        {
            switch (name)
            {
                case ThreeDReader.SceneName when scene is null:
                    scene = ReadScene(element);
                    return true;
                case ThreeDReader.ShapeName when shape is null:
                    element.WrappedAttributes(ThreeDReader.ShapeName, "z", "extrusionH", "contourW", "prstMaterial");
                    shape = ThreeDReader.ReadShape(element.Context, element.Reader);
                    return true;
                case TextPath when !hasText:
                    hasText = true;
                    element.WrappedOfAny(TextPath, (namespaceUri, child) =>
                    {
                        if (text is not null || namespaceUri != PptxNames.DrawingMl)
                        {
                            return false;
                        }

                        if (child == ThreeDReader.ShapeName)
                        {
                            textShape = ThreeDReader.ReadShape(element.Context, element.Reader);
                            text = new Text3DSpec.Extruded(textShape.Value.Shape);
                            return true;
                        }

                        if (child != "flatTx")
                        {
                            return false;
                        }

                        var values = new PptxValueReader(element.Context, element.Reader);
                        text = new Text3DSpec.Flat(values.TryReadCoordinate("z", CoordinateType.Coordinate, out Length z) ? z : null);
                        element.WrappedOfAny(FlatTextPath, static (_, _) => false, "z");
                        return true;
                    });
                    return true;
                case "style" when style is null:
                    style = ShapeStyleMapper.ReadStyle(element.Context, element.Reader, element.Recorder);
                    return true;
                default:
                    return false;
            }
        });
        return new QuickStyleLabel(labelName, scene?.Scene, shape?.Shape, text, style)
        {
            SceneDetails = scene?.Details,
            ShapeDetails = shape?.Details,
            TextDetails = textShape?.Details,
            Preservation = element.Close(),
        };
    }
}
