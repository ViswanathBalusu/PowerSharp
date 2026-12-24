// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>
/// Writes the table styles part and the inline style of a table, in the order of the schema (spec 13 section 5.3, SR-TBL-031, SR-TBL-037, SR-TBL-039). A part of a
/// style that is as it was read is written from the XML it was read from.
/// </summary>
internal static class TableStylesPartWriter
{
    private const string Prefix = DrawingColorWriter.DefaultPrefix;
    private const string StrictDrawingMl = "http://purl.oclc.org/ooxml/drawingml/main";

    internal static readonly string[] BorderNames = ["left", "right", "top", "bottom", "insideH", "insideV", "tl2br", "tr2bl"];

    private static readonly XmlReaderSettings s_readerSettings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
    private static readonly PptxAttributeOrder s_listOrder = new("def");
    private static readonly PptxAttributeOrder s_styleOrder = new("styleId", "styleName");
    private static readonly PptxAttributeOrder s_textOrder = new("b", "i");
    private static readonly PptxAttributeOrder s_indexOrder = new("idx");
    private static readonly PptxAttributeOrder s_fontOrder = new("typeface", "panose", "pitchFamily", "charset");
    private static readonly PptxAttributeOrder s_materialOrder = new("prstMaterial");

    // The regions in the order of the children of CT_TableStyle.
    private static readonly TableRegion[] s_schemaOrder =
    [
        TableRegion.WholeTable, TableRegion.Band1Horizontal, TableRegion.Band2Horizontal, TableRegion.Band1Vertical, TableRegion.Band2Vertical,
        TableRegion.LastColumn, TableRegion.FirstColumn, TableRegion.LastRow, TableRegion.SouthEastCell, TableRegion.SouthWestCell, TableRegion.FirstRow,
        TableRegion.NorthEastCell, TableRegion.NorthWestCell,
    ];

    /// <summary>The write delegate of the table styles handler.</summary>
    /// <param name="writer">The writer of the part, before its root.</param>
    /// <param name="presentation">The presentation.</param>
    public static void Write(PptxXmlWriter writer, Presentation presentation)
    {
        TableStyleCollection styles = presentation.TableStyles;
        var namespaces = new NamespaceOrder(Prefix, PptxNames.DrawingMl);
        PreservedXmlEmitter emitter = Plan(writer, styles, namespaces);
        emitter.StartRoot(writer, "tblStyleLst", namespaces, s_listOrder);
        writer.WriteGuid("def", styles.DefaultStyleId);
        _ = emitter.WriteAttributes(writer.Writer, styles.Root);
        for (int i = 0; i < styles.Count; i++)
        {
            _ = emitter.WriteGap(writer.Writer, styles.Root, i);
            WriteStyle(writer, "tblStyle", styles[i], NoImages.Instance, emitter);
        }

        _ = emitter.WriteGapsFrom(writer.Writer, styles.Root, styles.Count);

        // PowerPoint, too, writes the definition of a built-in style when a table gets it (FR-TBL-064).
        foreach (TableStyle style in styles.FindMissingBuiltIns())
        {
            WriteStyle(writer, "tblStyle", style, NoImages.Instance);
        }

        foreach (string xml in styles.ExtraXml)
        {
            WriteAsRead(writer, xml);
        }

        writer.EndElement();
    }

    // Plans what is kept around the styles and in them, and the markup-compatibility values for the XML that goes back as it was read.
    private static PreservedXmlEmitter Plan(PptxXmlWriter writer, TableStyleCollection styles, NamespaceOrder namespaces)
    {
        var emitter = new PreservedXmlEmitter(writer.Scope, null, writer.PartName);
        _ = emitter.Plan(styles.Root);
        UseScope(emitter, namespaces, styles.Scope, styles.ExtraXml);
        foreach (TableStyle style in styles)
        {
            if (style.PreservedOrNull is not null)
            {
                _ = emitter.Plan(style);
            }

            if (style.Source is { Scope.IsEmpty: false } source)
            {
                UseScope(emitter, namespaces, source.Scope, [.. source.ExtraXml, .. source.PartXml.Append(source.BackgroundXml).OfType<string>()]);
            }
        }

        return emitter;
    }

    private static void UseScope(PreservedXmlEmitter emitter, NamespaceOrder namespaces, MceScope? scope, IReadOnlyList<string> xml)
    {
        Use(scope?.Ignorable, static token => token, emitter.UseIgnorable);
        Use(scope?.ProcessContent, static token => token.Contains(':', StringComparison.Ordinal) ? token[..token.IndexOf(':', StringComparison.Ordinal)] : null, emitter.Mce.UseProcessContent);

        void Use(IReadOnlyList<KeyValuePair<string, string>>? tokens, Func<string, string?> prefixOf, Action<string, string> use)
        {
            foreach ((string token, string ns) in tokens ?? [])
            {
                // The XML declares the namespaces that it uses.
                if (prefixOf(token) is { } prefix && xml.Any(text => text.Contains("\"" + ns + "\"", StringComparison.Ordinal)) && namespaces.Use(prefix, ns))
                {
                    use(token, ns);
                }
            }
        }
    }

    /// <summary>Writes a style element.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="elementName"><c>tblStyle</c> or <c>tableStyle</c>.</param>
    /// <param name="style">The style.</param>
    /// <param name="blipHost">The part that is written, for picture fills.</param>
    /// <param name="emitter">The emitter of the part, which has planned what the style keeps, or <see langword="null"/>.</param>
    public static void WriteStyle(PptxXmlWriter writer, string elementName, TableStyle style, IBlipWriteHost blipHost, PreservedXmlEmitter? emitter = null)
    {
        emitter = style.PreservedOrNull is null ? null : emitter;
        int known = 0;
        writer.StartElement(Prefix, elementName, s_styleOrder);
        writer.WriteGuid("styleId", style.StyleId);
        writer.WriteAttribute("styleName", style.Name);
        TableStyleSource? source = style.Source;
        foreach ((string ns, string name, string value) in source?.Attributes ?? [])
        {
            writer.Writer.WriteAttributeString(name, ns, value);
        }

        _ = emitter?.WriteAttributes(writer.Writer, style);
        TableBackgroundStyle? background = style.Background;
        if (background is not null)
        {
            _ = emitter?.WriteGap(writer.Writer, style, known++);
        }

        if (background is not null && source?.BackgroundXml is { } kept && ReferenceEquals(source.Background, background) && Fits(writer, kept))
        {
            writer.Writer.WriteRaw(kept);
        }
        else
        {
            WriteEdited(writer, source?.BackgroundXml, background is null ? null : target => WriteBackground(target, background, blipHost));
        }

        foreach (TableRegion region in s_schemaOrder)
        {
            TableStylePart? part = style[region];
            string? xml = source?.PartXml[(int)region];
            if (part is not null)
            {
                _ = emitter?.WriteGap(writer.Writer, style, known++);
            }

            if (part is not null && xml is not null && ReferenceEquals(source!.Parts[(int)region], part) && Fits(writer, xml))
            {
                writer.Writer.WriteRaw(xml);
            }
            else
            {
                string name = TableStylesPartReader.RegionNames[(int)region];
                WriteEdited(writer, xml, part is null ? null : target => WritePart(target, name, part, blipHost));
            }
        }

        _ = emitter?.WriteGapsFrom(writer.Writer, style, known);
        foreach (string xml in source?.ExtraXml ?? [])
        {
            WriteAsRead(writer, xml);
        }

        writer.EndElement();
    }

    // XML of one conformance class cannot stand in a part of the other: the DrawingML namespace differs.
    private static bool Fits(PptxXmlWriter writer, string xml)
    {
        return xml.Contains(writer.Conformance == OoxmlConformance.Strict ? StrictDrawingMl : PptxNames.DrawingMl, StringComparison.Ordinal);
    }

    // Elements that were read beside the parts of a style, such as its extension list, in the namespace of the part that is written.
    private static void WriteAsRead(PptxXmlWriter writer, string xml)
    {
        writer.Writer.WriteRaw(Fits(writer, xml) ? xml : Translate(writer, Parse(new StringReader(xml))).ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    private static XElement Parse(TextReader text)
    {
        using var reader = XmlReader.Create(text, s_readerSettings);
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    private static XElement Translate(PptxXmlWriter writer, XElement element)
    {
        XNamespace target = writer.Conformance == OoxmlConformance.Strict ? StrictDrawingMl : PptxNames.DrawingMl;
        foreach (XElement item in element.DescendantsAndSelf())
        {
            if (item.Name.NamespaceName is PptxNames.DrawingMl or StrictDrawingMl)
            {
                item.Name = target + item.Name.LocalName;
            }

            item.ReplaceAttributes(item.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration || attribute.Value is not (PptxNames.DrawingMl or StrictDrawingMl)).ToList());
        }

        return element;
    }

    // Writes a part of a style that the model has changed. What the XML it was read from holds and the model does not (extension lists, elements and attributes of
    // other namespaces, an effect graph) goes to the element of the same name; what has no such element any more is reported.
    private static void WriteEdited(PptxXmlWriter writer, string? source, Action<PptxXmlWriter>? write)
    {
        XElement? read = source is null ? null : Parse(new StringReader(source));
        if (read is null || !HoldsUnmodeled(read))
        {
            write?.Invoke(writer);
            return;
        }

        if (write is null)
        {
            ReportDropped(writer, read.Name.LocalName);
            return;
        }

        XElement target = Render(writer, write);
        if (!Graft(Translate(writer, read), target))
        {
            ReportDropped(writer, read.Name.LocalName);
        }

        writer.Writer.WriteRaw(target.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    private static XElement Render(PptxXmlWriter writer, Action<PptxXmlWriter> write)
    {
        using var buffer = new MemoryStream();
        using (var scratch = new PptxXmlWriter(buffer, writer.Scope, writer.PartName, writer.Conformance))
        {
            scratch.StartRoot("tblStyle", new NamespaceOrder(Prefix, PptxNames.DrawingMl));
            write(scratch);
            scratch.EndElement();
            scratch.Complete();
        }

        buffer.Position = 0;
        using var text = new StreamReader(buffer);
        XElement element = Parse(text).Elements().Single();
        element.Remove();
        return element;
    }

    private static bool IsForeign(XName name)
    {
        return name.NamespaceName is not (PptxNames.DrawingMl or StrictDrawingMl or "");
    }

    private static bool HoldsUnmodeled(XElement element)
    {
        return element.DescendantsAndSelf().Any(static item =>
            IsForeign(item.Name)
            || item.Name.LocalName is PptxNames.ExtLst or "effectDag"
            || item.Attributes().Any(static attribute => !attribute.IsNamespaceDeclaration && IsForeign(attribute.Name)));
    }

    // False when something had no place.
    private static bool Graft(XElement read, XElement target)
    {
        foreach (XAttribute attribute in read.Attributes())
        {
            if (!attribute.IsNamespaceDeclaration && IsForeign(attribute.Name) && target.Attribute(attribute.Name) is null)
            {
                target.Add(new XAttribute(attribute));
            }
        }

        bool complete = true;
        var seen = new Dictionary<XName, int>();
        foreach (XElement child in read.Elements())
        {
            int index = seen.GetValueOrDefault(child.Name);
            seen[child.Name] = index + 1;
            XElement? match = target.Elements(child.Name).ElementAtOrDefault(index);
            if (child.Name.LocalName == PptxNames.AlternateContent && child.Name.NamespaceName == PptxNames.MarkupCompatibility)
            {
                // The model has the content of the branch that was read, which is written already.
                complete = false;
            }
            else if (IsForeign(child.Name))
            {
                target.Add(new XElement(child));
            }
            else if (child.Name.LocalName == PptxNames.ExtLst)
            {
                if (match is null)
                {
                    target.Add(new XElement(child));
                }
                else
                {
                    match.Add(child.Elements().Where(extension => match.Elements().All(other => (string?)other.Attribute("uri") != (string?)extension.Attribute("uri"))));
                }
            }
            else if (child.Name.LocalName == "effect" && child.Elements().Any(static item => item.Name.LocalName == "effectDag"))
            {
                // The model cannot hold a graph, so an effect it has now is another one.
                if (match is null)
                {
                    target.Add(new XElement(child));
                }
                else
                {
                    complete = false;
                }
            }
            else if (match is not null)
            {
                complete &= Graft(child, match);
            }
            else
            {
                complete &= !HoldsUnmodeled(child);
            }
        }

        return complete;
    }

    private static void ReportDropped(PptxXmlWriter writer, string element)
    {
        writer.Scope.Diagnostics.Report(DiagnosticDescriptors.AlternateContentFallbackDropped, new DiagnosticLocation(PartName: writer.PartName), deduplicationKey: "PS2112:a:" + element);
    }

    private static void WritePart(PptxXmlWriter writer, string name, TableStylePart part, IBlipWriteHost blipHost)
    {
        writer.StartElement(Prefix, name);
        if (part.Text is { } text)
        {
            writer.StartElement(Prefix, "tcTxStyle", s_textOrder);
            WriteOnOff(writer, "b", text.Bold);
            WriteOnOff(writer, "i", text.Italic);
            WriteFontStyle(writer, text.Font);
            WriteColor(writer, text.Color);
            writer.EndElement();
        }

        if (part.Cell is { } cell)
        {
            writer.StartElement(Prefix, "tcStyle");
            if (cell.Borders is { } borders)
            {
                StyledLine?[] lines =
                    [borders.Left, borders.Right, borders.Top, borders.Bottom, borders.InsideHorizontal, borders.InsideVertical, borders.DiagonalDown, borders.DiagonalUp];
                writer.StartElement(Prefix, "tcBdr");
                for (int i = 0; i < lines.Length; i++)
                {
                    WriteLine(writer, BorderNames[i], lines[i]);
                }

                writer.EndElement();
            }

            WriteFill(writer, cell.Fill, blipHost);
            if (cell.Cell3D is { } cell3D)
            {
                WriteCell3D(writer, cell3D);
            }

            writer.EndElement();
        }

        writer.EndElement();
    }

    private static void WriteOnOff(PptxXmlWriter writer, string name, OnOffStyle? value)
    {
        if (value is { } declared)
        {
            writer.WriteAttribute(name, declared switch { OnOffStyle.On => "on", OnOffStyle.Off => "off", _ => "def" });
        }
    }

    private static void WriteFontStyle(PptxXmlWriter writer, TableFontStyle? font)
    {
        switch (font)
        {
            case TypefaceTableFontStyle typefaces:
                writer.StartElement(Prefix, "font");
                WriteFont(writer, "latin", typefaces.Latin);
                WriteFont(writer, "ea", typefaces.EastAsian);
                WriteFont(writer, "cs", typefaces.ComplexScript);
                writer.EndElement();
                break;
            case ReferencedTableFontStyle reference:
                writer.StartElement(Prefix, "fontRef", s_indexOrder);
                writer.WriteAttribute("idx", reference.Index switch { TableFontIndex.Major => "major", TableFontIndex.Minor => "minor", _ => "none" });
                WriteColor(writer, reference.Color);
                writer.EndElement();
                break;
            default:
                break;
        }
    }

    // The three fonts are required by CT_FontCollection; an absent one is written empty, as PowerPoint does.
    private static void WriteFont(PptxXmlWriter writer, string name, TextFont? font)
    {
        writer.StartElement(Prefix, name, s_fontOrder);
        writer.WriteAttribute("typeface", font?.Typeface ?? string.Empty);
        if (font?.Panose is { } panose)
        {
            writer.WriteAttribute("panose", panose);
        }

        if (font?.PitchFamily is { } pitch)
        {
            writer.WriteAttribute("pitchFamily", unchecked((sbyte)pitch).ToString(CultureInfo.InvariantCulture));
        }

        if (font?.Charset is { } charset)
        {
            writer.WriteAttribute("charset", unchecked((sbyte)charset).ToString(CultureInfo.InvariantCulture));
        }

        writer.EndElement();
    }

    private static void WriteColor(PptxXmlWriter writer, ColorSpec? color)
    {
        if (color is { } declared)
        {
            DrawingColorWriter.WriteChoice(writer, declared, Prefix);
        }
    }

    private static void WriteReference(PptxXmlWriter writer, string name, int index, ColorSpec? color)
    {
        writer.StartElement(Prefix, name, s_indexOrder);
        writer.WriteInt32("idx", index);
        WriteColor(writer, color);
        writer.EndElement();
    }

    private static void WriteFill(PptxXmlWriter writer, StyledFill? fill, IBlipWriteHost blipHost)
    {
        if (fill is DirectStyledFill direct)
        {
            writer.StartElement(Prefix, "fill");
            _ = FillWriter.Write(writer, direct.Fill, blipHost, details: null, Prefix);
            writer.EndElement();
        }
        else if (fill is ReferencedStyledFill reference)
        {
            WriteReference(writer, "fillRef", reference.Index, reference.Color);
        }
    }

    private static void WriteLine(PptxXmlWriter writer, string name, StyledLine? line)
    {
        if (line is null)
        {
            return;
        }

        writer.StartElement(Prefix, name);
        if (line is DirectStyledLine direct)
        {
            _ = LineWriter.Write(writer, direct.Line, details: null, Prefix);
        }
        else if (line is ReferencedStyledLine reference)
        {
            WriteReference(writer, "lnRef", reference.Index, reference.Color);
        }

        writer.EndElement();
    }

    private static void WriteCell3D(PptxXmlWriter writer, Cell3D cell3D)
    {
        writer.StartElement(Prefix, "cell3D", s_materialOrder);
        if (cell3D.Material is { } material
            && ((uint)material < (uint)PresetMaterialTokens.Count ? PresetMaterialTokens.GetToken(material) : cell3D.RawMaterialToken) is { } token)
        {
            writer.WriteAttribute("prstMaterial", token);
        }

        // The schema requires the bevel.
        ThreeDWriter.WriteBevel(writer, "bevel", cell3D.Bevel ?? new Bevel3D(null, null, null), ThreeDReadDetails.Empty, Prefix);
        if (cell3D.LightRig is { } lightRig)
        {
            ThreeDWriter.WriteLightRig(writer, lightRig, ThreeDReadDetails.Empty, Prefix);
        }

        writer.EndElement();
    }

    private static void WriteBackground(PptxXmlWriter writer, TableBackgroundStyle background, IBlipWriteHost blipHost)
    {
        writer.StartElement(Prefix, "tblBg");
        WriteFill(writer, background.Fill, blipHost);
        if (background.Effect is DirectStyledEffect direct)
        {
            writer.StartElement(Prefix, "effect");
            _ = EffectListWriter.Write(writer, direct.Effects, blipHost, details: null, Prefix);
            writer.EndElement();
        }
        else if (background.Effect is ReferencedStyledEffect reference)
        {
            WriteReference(writer, "effectRef", reference.Index, reference.Color);
        }

        writer.EndElement();
    }

    // The part is written without relationships: a style of the part cannot be given a picture.
    private sealed class NoImages : IBlipWriteHost
    {
        public static NoImages Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return null;
        }

        public string AddLinkRelationship(Uri link)
        {
            return string.Empty;
        }

        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }
    }
}
