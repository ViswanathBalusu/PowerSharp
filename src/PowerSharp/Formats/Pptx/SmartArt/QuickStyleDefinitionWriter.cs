// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Writes a quick-style part, <c>dgm:styleDef</c>, in schema order (SR-SMA-090 to SR-SMA-092).</summary>
internal static class QuickStyleDefinitionWriter
{
    /// <summary>Writes the part.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="definition">The definition.</param>
    public static void Write(PptxXmlWriter writer, QuickStyleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var output = new DefinitionElementWriter(writer);
        output.Plan(definition.Preservation);
        output.PlanHeader(definition.Titles, definition.Descriptions, definition.Categories);
        foreach (QuickStyleLabel label in definition.Labels)
        {
            output.Plan(label.Preservation);
            output.Plan(label.OwnStyle);
        }

        output.Root("styleDef", usesRelationships: false, definition.Preservation, Attributes, Children);

        void Attributes()
        {
            output.String("uniqueId", definition.UniqueId, definition.Preservation);
            if (definition.MinVersion is { } minVersion)
            {
                writer.WriteAttribute("minVer", minVersion);
            }
        }

        void Children(Action<Action> child)
        {
            output.Header(child, definition.Titles, definition.Descriptions, definition.Categories, definition.Preservation);
            if (definition.Scene is { } scene)
            {
                child(() => WriteScene(output, scene, definition.SceneDetails, definition.Preservation));
            }

            foreach (QuickStyleLabel label in definition.Labels)
            {
                child(() => WriteLabel(output, label));
            }
        }
    }

    private static void WriteScene(DefinitionElementWriter output, Scene3D scene, ThreeDReadDetails? details, DefinitionPreservation kept)
    {
        _ = ThreeDWriter.WriteScene(
            output.Writer, scene, details, elementPrefix: DefinitionElementWriter.Prefix, writeAttributes: () => output.WrappedAttributes(ThreeDReader.SceneName, kept));
    }

    private static void WriteLabel(DefinitionElementWriter output, QuickStyleLabel label)
    {
        DefinitionPreservation kept = label.Preservation;
        output.Element("styleLbl", kept, () => output.Writer.WriteAttribute("name", label.Name), child =>
        {
            if (label.Scene is { } scene)
            {
                child(() => WriteScene(output, scene, label.SceneDetails, kept));
            }

            if (label.Shape3D is { } shape)
            {
                child(() => _ = ThreeDWriter.WriteShape(
                    output.Writer, shape, label.ShapeDetails, elementPrefix: DefinitionElementWriter.Prefix, writeAttributes: () => output.WrappedAttributes(ThreeDReader.ShapeName, kept)));
            }

            if (label.TextProperties is not null || DefinitionElementWriter.Has(kept, QuickStyleDefinitionReader.TextPath))
            {
                child(() => output.Wrapped(
                    DefinitionElementWriter.Prefix, QuickStyleDefinitionReader.TextPath, QuickStyleDefinitionReader.TextPath, kept, null, GetTextProperties(output, label)));
            }

            if (label.OwnStyle is { } style)
            {
                child(() => ShapeStyleMapper.WriteStyle(output.Services, DefinitionElementWriter.Prefix, style));
            }
        });
    }

    private static IReadOnlyList<Action> GetTextProperties(DefinitionElementWriter output, QuickStyleLabel label)
    {
        return label.TextProperties switch
        {
            Text3DSpec.Extruded extruded => [() => _ = ThreeDWriter.WriteShape(output.Writer, extruded.Shape, label.TextDetails)],
            Text3DSpec.Flat flat =>
            [
                () => output.Wrapped("a", "flatTx", QuickStyleDefinitionReader.FlatTextPath, label.Preservation, () =>
                {
                    if (flat.Z is { } z)
                    {
                        output.Writer.WriteCoordinate("z", z, CoordinateType.Coordinate);
                    }
                }),
            ],
            _ => [],
        };
    }
}
