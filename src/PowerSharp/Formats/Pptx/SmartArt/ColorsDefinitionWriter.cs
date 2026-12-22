// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Writes a colors part, <c>dgm:colorsDef</c>, in schema order (SR-SMA-080 to SR-SMA-083).</summary>
internal static class ColorsDefinitionWriter
{
    /// <summary>Writes the part.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="definition">The definition.</param>
    public static void Write(PptxXmlWriter writer, ColorsDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var output = new DefinitionElementWriter(writer);
        output.Plan(definition.Preservation);
        output.PlanHeader(definition.Titles, definition.Descriptions, definition.Categories);
        foreach (ColorStyleLabel label in definition.Labels)
        {
            output.Plan(label.Preservation);
            foreach ((_, ColorList list) in GetLists(label))
            {
                output.Plan(list.Preservation);
            }
        }

        output.Root("colorsDef", usesRelationships: false, definition.Preservation, Attributes, Children);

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
            foreach (ColorStyleLabel label in definition.Labels)
            {
                child(() => WriteLabel(output, label));
            }
        }
    }

    private static (string Name, ColorList List)[] GetLists(ColorStyleLabel label)
    {
        return
        [
            ("fillClrLst", label.Fill),
            ("linClrLst", label.Line),
            ("effectClrLst", label.Effect),
            ("txLinClrLst", label.TextLine),
            ("txFillClrLst", label.TextFill),
            ("txEffectClrLst", label.TextEffect),
        ];
    }

    private static void WriteLabel(DefinitionElementWriter output, ColorStyleLabel label)
    {
        output.Element("styleLbl", label.Preservation, () => output.Writer.WriteAttribute("name", label.Name), child =>
        {
            foreach ((string name, ColorList list) in GetLists(label))
            {
                if (list.IsDeclared || list.Colors.Count > 0)
                {
                    child(() => WriteList(output, name, list));
                }
            }
        });
    }

    private static void WriteList(DefinitionElementWriter output, string name, ColorList list)
    {
        output.Element(
            name,
            list.Preservation,
            () =>
            {
                output.Token("meth", list.Method, ColorApplicationMethod.Span, list.Preservation);
                output.Token("hueDir", list.HueDirection, HueDirection.Clockwise, list.Preservation);
            },
            child =>
            {
                foreach (ColorSpec color in list.Colors)
                {
                    child(() => DrawingColorWriter.WriteChoice(output.Writer, color, addMissingLastColor: false));
                }
            });
    }
}
