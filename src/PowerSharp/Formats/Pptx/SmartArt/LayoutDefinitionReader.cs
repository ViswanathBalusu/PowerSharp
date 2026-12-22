// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads a layout definition part, <c>dgm:layoutDef</c> (SR-SMA-050 to SR-SMA-063). The images of <c>r:blip</c> stay parts of the package; the model keeps their relationship IDs.</summary>
internal static class LayoutDefinitionReader
{
    /// <summary>Reads the definition of a part.</summary>
    /// <param name="context">The context of the read.</param>
    /// <param name="part">The part.</param>
    /// <param name="limit">The limit that the definition breaks, or <see langword="null"/>.</param>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:layoutDef</c> or a limit was broken.</returns>
    public static LayoutDefinition? Read(PptxReadContext context, OpcPart part, out DiagramLimit? limit)
    {
        using PptxPartReader reader = context.OpenPart(part);
        return Read(context, reader, out limit);
    }

    /// <summary>Reads the definition from a reader that is before the first node of the part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:layoutDef</c> or a limit was broken.</returns>
    public static LayoutDefinition? Read(PptxReadContext context, PptxPartReader reader)
    {
        return Read(context, reader, out _);
    }

    private static LayoutDefinition? Read(PptxReadContext context, PptxPartReader reader, out DiagramLimit? limit)
    {
        limit = null;
        var element = DefinitionElementReader.Root(context, reader);
        if (!element.TryStart("layoutDef"))
        {
            return null;
        }

        element.Attributes("uniqueId", "minVer", "defStyle");
        string uniqueId = element.Optional("uniqueId") ?? string.Empty;
        string? minVersion = element.Text("minVer");
        string? defaultStyle = element.Optional("defStyle");
        var header = new DefinitionHeaderReader(element);
        SampleDataModel? sampleData = null;
        SampleDataModel? styleData = null;
        SampleDataModel? colorData = null;
        LayoutNode? root = null;
        element.Children(name =>
        {
            switch (name)
            {
                case "sampData" when sampleData is null:
                    sampleData = ReadSampleData(element);
                    return true;
                case "styleData" when styleData is null:
                    styleData = ReadSampleData(element);
                    return true;
                case "clrData" when colorData is null:
                    colorData = ReadSampleData(element);
                    return true;
                case "layoutNode" when root is null:
                    root = LayoutElementReader.ReadNode(element);
                    return true;
                default:
                    return header.TryRead(name);
            }
        });

        DefinitionPreservation preservation = element.CloseRoot();
        limit = element.Limit;
        if (limit is not null)
        {
            return null;
        }

        // The schema requires the root node; a part without one is read as an empty node, which draws nothing.
        return new LayoutDefinition(root ?? new LayoutNode())
        {
            UniqueId = uniqueId,
            MinVersion = minVersion,
            DefaultStyle = defaultStyle,
            Titles = header.Titles,
            Descriptions = header.Descriptions,
            Categories = header.Categories,
            SampleData = sampleData,
            StyleData = styleData,
            ColorData = colorData,
            Preservation = preservation,
        };
    }

    // The data model of the sample data is kept as it is (FR-SMA-078); the engine does not use it for document content.
    private static SampleDataModel ReadSampleData(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("useDef");
        bool useDefault = element.Boolean("useDef", false);
        element.Leaf();
        return new SampleDataModel { UseDefault = useDefault, Preservation = element.Close() };
    }
}
