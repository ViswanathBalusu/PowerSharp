// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>
/// Reads the table styles part, <c>a:tblStyleLst</c>, and the inline <c>a:tableStyle</c> of a table (spec 13 section 5.3, SR-TBL-030 to SR-TBL-037). Each part of a
/// style is read as XML first and then mapped, so that the writer can give an unchanged part back as it was.
/// </summary>
internal static class TableStylesPartReader
{
    private const string RelationshipsMarker = "/relationships\"";
    private static readonly System.Buffers.SearchValues<char> s_hexDigits = System.Buffers.SearchValues.Create("0123456789ABCDEFabcdef");

    // The elements of the regions, in the order of the members of TableRegion.
    internal static readonly string[] RegionNames =
        ["wholeTbl", "band1H", "band2H", "band1V", "band2V", "firstRow", "lastRow", "firstCol", "lastCol", "nwCell", "neCell", "swCell", "seCell"];

    /// <summary>The read delegate of the table styles handler: brings the styles of the part into the presentation.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:tblStyleLst</c>.</param>
    /// <param name="presentation">The presentation.</param>
    public static void Read(PptxReadContext context, PptxPartReader reader, Presentation presentation)
    {
        TableStyleCollection styles = presentation.TableStyles;
        var recorder = new PreservedXmlRecorder(reader, styles.Root, context.Scope);
        try
        {
            using PreservedXmlRecorder.FrameScope frame = recorder.Enter(styles.Root, _ => styles.Count);
            _ = recorder.RecordUnknownAttributes(static (ns, local) => ns.Length == 0 && local == "def");
            styles.Scope = reader.Mce.GetPreservationScope();
            ReadList(context, reader, styles, recorder);
        }
        finally
        {
            recorder.Complete();
        }
    }

    private static void ReadList(PptxReadContext context, PptxPartReader reader, TableStyleCollection styles, PreservedXmlRecorder recorder)
    {
        if (Guid.TryParse(reader.GetAttribute("def"), out Guid defaultId))
        {
            styles.DefaultStyleId = defaultId;
        }

        if (reader.IsEmptyElement)
        {
            styles.MarkAsRead();
            return;
        }

        ImmutableArray<string>.Builder extra = ImmutableArray.CreateBuilder<string>();
        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            bool isStyle = IsDrawingMl(reader) && reader.LocalName == "tblStyle" && Guid.TryParse(reader.GetAttribute("styleId"), out _);
            if (isStyle)
            {
                styles.AttachLastForRead(ReadStyle(context, reader, NoImages.Instance, recorder));
            }
            else
            {
                extra.Add(reader.ReadRawElement(out _));
            }
        }

        styles.ExtraXml = extra.ToImmutable();
        styles.MarkAsRead();
    }

    /// <summary>Reads one style element.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:tblStyle</c> or <c>a:tableStyle</c>; on return on its end.</param>
    /// <param name="blipHost">The part that holds the style, for picture fills.</param>
    /// <param name="recorder">The recorder of the part, which keeps what markup compatibility leaves out of the style element, or <see langword="null"/>.</param>
    /// <returns>The style.</returns>
    public static TableStyle ReadStyle(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost, PreservedXmlRecorder? recorder = null)
    {
        _ = Guid.TryParse(reader.GetAttribute("styleId"), out Guid id);
        string name = reader.GetAttribute("styleName") ?? string.Empty;
        ImmutableArray<(string, string, string)> attributes = ReadForeignAttributes(reader);
        TableBackgroundStyle? background = null;
        string? backgroundXml = null;
        var parts = new TableStylePart?[TableStyle.RegionCount];
        string?[] partXml = new string?[TableStyle.RegionCount];
        ImmutableArray<string>.Builder extra = ImmutableArray.CreateBuilder<string>();
        var style = new TableStyle(id, name);
        int known = 0;
        using PreservedXmlRecorder.FrameScope? frame = recorder?.Enter(style, _ => known);
        Packaging.Mce.MceScope scope = reader.Mce.GetPreservationScope();
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                int region = IsDrawingMl(reader) ? Array.IndexOf(RegionNames, reader.LocalName) : -1;
                bool isBackground = IsDrawingMl(reader) && reader.LocalName == "tblBg" && background is null;
                string xml = reader.ReadRawElement(out _);
                if (region >= 0 && parts[region] is null)
                {
                    known++;
                    parts[region] = Map(context, xml, sub => ReadPart(context, sub, blipHost));
                    partXml[region] = Reusable(xml);
                }
                else if (isBackground)
                {
                    known++;
                    background = Map(context, xml, sub => ReadBackground(context, sub, blipHost));
                    backgroundXml = Reusable(xml);
                }
                else
                {
                    extra.Add(xml);
                }
            }
        }

        style.Load(new TableStyleSource(name, background, backgroundXml, [.. parts], [.. partXml], extra.ToImmutable(), attributes) { Scope = scope });
        return style;
    }

    /// <summary>Reads a style from the XML of its element.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="xml">The element with its namespace declarations.</param>
    /// <param name="blipHost">The part that holds the style.</param>
    /// <returns>The style.</returns>
    public static TableStyle ReadStyle(PptxReadContext context, string xml, IBlipReadHost blipHost)
    {
        return Map(context, xml, sub => ReadStyle(context, sub, blipHost));
    }

    // The attributes of other namespaces on the style element, which the model does not hold.
    private static ImmutableArray<(string, string, string)> ReadForeignAttributes(PptxPartReader reader)
    {
        ImmutableArray<(string, string, string)>.Builder attributes = ImmutableArray.CreateBuilder<(string, string, string)>();
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length > 0 && reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
            {
                attributes.Add((reader.NamespaceURI, reader.LocalName, reader.Value));
            }
        }

        _ = reader.MoveToElement();
        return attributes.ToImmutable();
    }

    // A part with a relationship is always written from the model, which makes the relationship anew.
    private static string? Reusable(string xml)
    {
        return xml.Contains(RelationshipsMarker, StringComparison.Ordinal) ? null : xml;
    }

    private static T Map<T>(PptxReadContext context, string xml, Func<PptxPartReader, T> map)
    {
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/tableStyles.xml", ownsStream: true);
        _ = reader.MoveToContent();
        return map(reader);
    }

    private static bool IsDrawingMl(PptxPartReader reader)
    {
        return reader.NamespaceURI == PptxNames.DrawingMl || reader.NamespaceURI == "http://purl.oclc.org/ooxml/drawingml/main";
    }

    // Visits the DrawingML children of the element the reader is on; the visit leaves the reader at the end of the child, others are skipped.
    private static void Children(PptxPartReader reader, Func<string, bool> visit)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (!IsDrawingMl(reader) || !visit(reader.LocalName))
            {
                _ = reader.ReadRawElement(out _);
            }
        }
    }

    private static TableStylePart ReadPart(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        TableCellTextStyle? text = null;
        TableCellStyle? cell = null;
        Children(reader, name =>
        {
            if (name == "tcTxStyle" && text is null)
            {
                text = ReadText(context, reader);
                return true;
            }

            if (name == "tcStyle" && cell is null)
            {
                cell = ReadCell(context, reader, blipHost);
                return true;
            }

            return false;
        });
        return new TableStylePart(text, cell);
    }

    private static OnOffStyle? ReadOnOff(string? token)
    {
        return token switch
        {
            "on" => OnOffStyle.On,
            "off" => OnOffStyle.Off,
            "def" => OnOffStyle.Default,
            _ => null,
        };
    }

    private static TableCellTextStyle ReadText(PptxReadContext context, PptxPartReader reader)
    {
        OnOffStyle? bold = ReadOnOff(reader.GetAttribute("b"));
        OnOffStyle? italic = ReadOnOff(reader.GetAttribute("i"));
        TableFontStyle? font = null;
        ColorSpec? color = null;
        Children(reader, name =>
        {
            if (name == "font" && font is null)
            {
                font = ReadTypefaces(reader);
                return true;
            }

            if (name == "fontRef" && font is null)
            {
                TableFontIndex index = reader.GetAttribute("idx") switch
                {
                    "major" => TableFontIndex.Major,
                    "minor" => TableFontIndex.Minor,
                    _ => TableFontIndex.None,
                };
                font = new ReferencedTableFontStyle(index, ReadColorChild(context, reader));
                return true;
            }

            if (color is null && DrawingColorReader.IsColorModel(reader))
            {
                color = DrawingColorReader.ReadColorElement(reader, new PptxValueReader(context, reader));
                return true;
            }

            return false;
        });
        return new TableCellTextStyle(bold, italic, font, color);
    }

    private static TypefaceTableFontStyle ReadTypefaces(PptxPartReader reader)
    {
        TextFont? latin = null;
        TextFont? eastAsian = null;
        TextFont? complex = null;
        Children(reader, name =>
        {
            switch (name)
            {
                case "latin":
                    latin = ReadFont(reader);
                    break;
                case "ea":
                    eastAsian = ReadFont(reader);
                    break;
                case "cs":
                    complex = ReadFont(reader);
                    break;
                default:
                    break;
            }

            return false;
        });
        return new TypefaceTableFontStyle(latin, eastAsian, complex);
    }

    private static TextFont ReadFont(PptxPartReader reader)
    {
        string? panose = reader.GetAttribute("panose");
        if (panose is not null && (panose.Length != 20 || panose.AsSpan().IndexOfAnyExcept(s_hexDigits) >= 0))
        {
            panose = null;
        }

        return new TextFont(reader.GetAttribute("typeface") ?? string.Empty, panose, ReadByte(reader, "pitchFamily"), ReadByte(reader, "charset"));
    }

    // Written signed by PowerPoint: -122 is 134.
    private static byte? ReadByte(PptxPartReader reader, string attribute)
    {
        return int.TryParse(reader.GetAttribute(attribute), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) && value is >= -128 and <= 255
            ? unchecked((byte)value)
            : null;
    }

    private static ColorSpec? ReadColorChild(PptxReadContext context, PptxPartReader reader)
    {
        ColorSpec? color = null;
        Children(reader, _ =>
        {
            if (color is not null || !DrawingColorReader.IsColorModel(reader))
            {
                return false;
            }

            color = DrawingColorReader.ReadColorElement(reader, new PptxValueReader(context, reader));
            return true;
        });
        return color;
    }

    private static (int Index, ColorSpec? Color) ReadReference(PptxReadContext context, PptxPartReader reader)
    {
        int index = int.TryParse(reader.GetAttribute("idx"), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;
        return (index, ReadColorChild(context, reader));
    }

    private static TableCellStyle ReadCell(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        TableBorderStyle? borders = null;
        StyledFill? fill = null;
        Cell3D? cell3D = null;
        Children(reader, name =>
        {
            switch (name)
            {
                case "tcBdr" when borders is null:
                    borders = ReadBorders(context, reader);
                    return true;
                case "fill" or "fillRef" when fill is null:
                    fill = ReadFill(context, reader, blipHost);
                    return true;
                case "cell3D" when cell3D is null:
                    cell3D = ReadCell3D(context, reader);
                    return true;
                default:
                    return false;
            }
        });
        return new TableCellStyle(borders, fill, cell3D);
    }

    // a:fill holding a fill choice, or a:fillRef.
    private static StyledFill? ReadFill(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        if (reader.LocalName == "fillRef")
        {
            (int index, ColorSpec? color) = ReadReference(context, reader);
            return new ReferencedStyledFill(index, color);
        }

        Fill? fill = null;
        Children(reader, _ =>
        {
            if (fill is not null || !FillReader.IsFillChoice(reader))
            {
                return false;
            }

            fill = FillReader.Read(context, reader, blipHost).Fill;
            return true;
        });
        return fill is null ? null : new DirectStyledFill(fill);
    }

    private static TableBorderStyle ReadBorders(PptxReadContext context, PptxPartReader reader)
    {
        var lines = new StyledLine?[8];
        Children(reader, name =>
        {
            int slot = Array.IndexOf(TableStylesPartWriter.BorderNames, name);
            if (slot < 0)
            {
                return false;
            }

            Children(reader, child =>
            {
                if (child == "lnRef")
                {
                    (int index, ColorSpec? color) = ReadReference(context, reader);
                    lines[slot] = new ReferencedStyledLine(index, color);
                    return true;
                }

                if (child == "ln")
                {
                    lines[slot] = new DirectStyledLine(LineReader.Read(context, reader).Line);
                    return true;
                }

                return false;
            });
            return true;
        });
        return new TableBorderStyle(lines[0], lines[1], lines[2], lines[3], lines[4], lines[5], lines[6], lines[7]);
    }

    private static Cell3D ReadCell3D(PptxReadContext context, PptxPartReader reader)
    {
        PresetMaterial? material = null;
        string? rawMaterial = null;
        if (reader.GetAttribute("prstMaterial") is { Length: > 0 } token)
        {
            material = PresetMaterialTokens.GetPresetMaterial(token.AsSpan());
            rawMaterial = material == PresetMaterial.Unknown ? token : null;
        }

        var values = new PptxValueReader(context, reader);
        var details = new ThreeDReadDetails.Builder();
        Bevel3D? bevel = null;
        LightRig3D? lightRig = null;
        Children(reader, name =>
        {
            if (name == "bevel" && bevel is null)
            {
                bevel = ThreeDReader.ReadBevel(context, reader, values, details);
                return true;
            }

            if (name == "lightRig" && lightRig is null)
            {
                lightRig = ThreeDReader.ReadLightRig(context, reader, values, details);
                return true;
            }

            return false;
        });
        return new Cell3D(bevel, lightRig, material, rawMaterial);
    }

    private static TableBackgroundStyle ReadBackground(PptxReadContext context, PptxPartReader reader, IBlipReadHost blipHost)
    {
        StyledFill? fill = null;
        StyledEffect? effect = null;
        Children(reader, name =>
        {
            if (name is "fill" or "fillRef" && fill is null)
            {
                fill = ReadFill(context, reader, blipHost);
                return true;
            }

            if (name == "effectRef" && effect is null)
            {
                (int index, ColorSpec? color) = ReadReference(context, reader);
                effect = new ReferencedStyledEffect(index, color);
                return true;
            }

            if (name == "effect" && effect is null)
            {
                Children(reader, child =>
                {
                    if (child != "effectLst")
                    {
                        return false;
                    }

                    effect = new DirectStyledEffect(EffectListReader.Read(context, reader, blipHost).List);
                    return true;
                });
                return true;
            }

            return false;
        });
        return new TableBackgroundStyle(fill, effect);
    }

    // The part has no relationships that the delegate can follow.
    private sealed class NoImages : IBlipReadHost
    {
        public static NoImages Instance { get; } = new();

        public Packaging.Opc.Relationship? GetRelationship(string id)
        {
            return null;
        }

        public bool TryGetImage(Packaging.Opc.Relationship relationship, out ImageReference image)
        {
            image = default;
            return false;
        }
    }
}
