// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads a layout definition part, <c>dgm:layoutDef</c> (SR-SMA-050 to SR-SMA-063). The images of <c>r:blip</c> stay parts of the package; the model keeps their relationship IDs.</summary>
internal static class LayoutDefinitionReader
{
    /// <summary>Reads the definition of a part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:layoutDef</c>.</returns>
    public static LayoutDefinition? Read(PptxReadContext context, OpcPart part)
    {
        using PptxPartReader reader = context.OpenPart(part);
        return Read(context, reader);
    }

    /// <summary>Reads the definition from a reader that is before the first node of the part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:layoutDef</c>.</returns>
    public static LayoutDefinition? Read(PptxReadContext context, PptxPartReader reader)
    {
        var element = DefinitionElementReader.Root(context, reader);
        if (reader.MoveToContent() != XmlNodeType.Element
            || reader.NamespaceURI != DefinitionElementReader.DiagramNamespace
            || reader.LocalName != "layoutDef")
        {
            element.Recorder.Complete();
            return null;
        }

        element.Attributes("uniqueId", "minVer", "defStyle");
        string uniqueId = element.Text("uniqueId") ?? string.Empty;
        string? minVersion = element.Text("minVer");
        string? defaultStyle = element.Optional("defStyle");
        var titles = new List<LocalizedText>();
        var descriptions = new List<LocalizedText>();
        var categories = new List<DefinitionCategory>();
        SampleDataModel? sampleData = null;
        SampleDataModel? styleData = null;
        SampleDataModel? colorData = null;
        LayoutNode? root = null;
        bool hasCategories = false;
        element.Children(name =>
        {
            switch (name)
            {
                case "title":
                    titles.Add(ReadText(element));
                    return true;
                case "desc":
                    descriptions.Add(ReadText(element));
                    return true;
                case "catLst" when !hasCategories:
                    hasCategories = true;
                    element.Wrapped(child =>
                    {
                        if (child != "cat")
                        {
                            return false;
                        }

                        categories.Add(ReadCategory(element));
                        return true;
                    });
                    return true;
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
                    return false;
            }
        });

        while (reader.Read())
        {
        }

        DefinitionPreservation preservation = element.Close();
        element.Recorder.Complete();

        // The schema requires the root node; a part without one is read as an empty node, which draws nothing.
        return new LayoutDefinition(root ?? new LayoutNode())
        {
            UniqueId = uniqueId,
            MinVersion = minVersion,
            DefaultStyle = defaultStyle,
            Titles = titles,
            Descriptions = descriptions,
            Categories = categories,
            SampleData = sampleData,
            StyleData = styleData,
            ColorData = colorData,
            Preservation = preservation,
        };
    }

    private static LocalizedText ReadText(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("lang", "val");
        string language = element.Text("lang") ?? string.Empty;
        string value = element.Text("val") ?? string.Empty;
        element.Leaf();
        return new LocalizedText(language, value) { Preservation = element.Close() };
    }

    private static DefinitionCategory ReadCategory(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("type", "pri");
        string type = element.Text("type") ?? string.Empty;
        uint priority = element.Unsigned("pri", 0);
        element.Leaf();
        return new DefinitionCategory(type, priority) { Preservation = element.Close() };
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
