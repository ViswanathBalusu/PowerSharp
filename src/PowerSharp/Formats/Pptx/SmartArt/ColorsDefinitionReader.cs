// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Colors;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads a colors part, <c>dgm:colorsDef</c> (SR-SMA-080 to SR-SMA-083).</summary>
internal static class ColorsDefinitionReader
{
    /// <summary>Reads the definition of a part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:colorsDef</c>.</returns>
    public static ColorsDefinition? Read(PptxReadContext context, OpcPart part)
    {
        using PptxPartReader reader = context.OpenPart(part);
        return Read(context, reader);
    }

    /// <summary>Reads the definition from a reader that is before the first node of the part.</summary>
    /// <returns>The definition, or <see langword="null"/> when the root of the part is not <c>dgm:colorsDef</c>.</returns>
    public static ColorsDefinition? Read(PptxReadContext context, PptxPartReader reader)
    {
        var element = DefinitionElementReader.Root(context, reader);
        if (!element.TryStart("colorsDef"))
        {
            return null;
        }

        element.Attributes("uniqueId", "minVer");
        string uniqueId = element.Optional("uniqueId") ?? string.Empty;
        string? minVersion = element.Text("minVer");
        var header = new DefinitionHeaderReader(element);
        var labels = new List<ColorStyleLabel>();
        element.Children(name =>
        {
            if (name != "styleLbl")
            {
                return header.TryRead(name);
            }

            labels.Add(ReadLabel(element));
            return true;
        });
        return new ColorsDefinition
        {
            UniqueId = uniqueId,
            MinVersion = minVersion,
            Titles = header.Titles,
            Descriptions = header.Descriptions,
            Categories = header.Categories,
            Labels = labels,
            Preservation = element.CloseRoot(),
        };
    }

    private static ColorStyleLabel ReadLabel(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("name");
        string labelName = element.Text("name") ?? string.Empty;
        ColorList? fill = null;
        ColorList? line = null;
        ColorList? effect = null;
        ColorList? textLine = null;
        ColorList? textFill = null;
        ColorList? textEffect = null;
        element.Children(name =>
        {
            // A second list of one kind is preserved.
            switch (name)
            {
                case "fillClrLst" when fill is null:
                    fill = ReadList(element);
                    return true;
                case "linClrLst" when line is null:
                    line = ReadList(element);
                    return true;
                case "effectClrLst" when effect is null:
                    effect = ReadList(element);
                    return true;
                case "txLinClrLst" when textLine is null:
                    textLine = ReadList(element);
                    return true;
                case "txFillClrLst" when textFill is null:
                    textFill = ReadList(element);
                    return true;
                case "txEffectClrLst" when textEffect is null:
                    textEffect = ReadList(element);
                    return true;
                default:
                    return false;
            }
        });
        return new ColorStyleLabel
        {
            Name = labelName,
            Fill = fill ?? ColorList.Absent,
            Line = line ?? ColorList.Absent,
            Effect = effect ?? ColorList.Absent,
            TextLine = textLine ?? ColorList.Absent,
            TextFill = textFill ?? ColorList.Absent,
            TextEffect = textEffect ?? ColorList.Absent,
            Preservation = element.Close(),
        };
    }

    private static ColorList ReadList(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("meth", "hueDir");
        ColorApplicationMethod method = element.Token("meth", ColorApplicationMethod.Span);
        HueDirection direction = element.Token("hueDir", HueDirection.Clockwise);
        var colors = new List<ColorSpec>();
        var values = new PptxValueReader(element.Context, element.Reader);
        element.ChildrenOfAny((_, _) =>
        {
            if (!DrawingColorReader.IsColorModel(element.Reader))
            {
                return false;
            }

            colors.Add(DrawingColorReader.ReadColorElement(element.Reader, values));
            return true;
        });
        return new ColorList(method, direction, colors) { Preservation = element.Close() };
    }
}
