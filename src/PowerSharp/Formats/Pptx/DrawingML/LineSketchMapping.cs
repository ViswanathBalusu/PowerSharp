// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// What <see cref="LineSketchMapping.Read(LineExtension)"/> finds in an <c>a:ext</c> of <c>a:ln/a:extLst</c>: the sketch of the model and the content of the element that the model has no member for.
/// </summary>
/// <param name="Sketch">The sketched style: the <c>ask:type</c> and the seed.</param>
/// <param name="GeometryXml">The geometry child (<c>a:prstGeom</c> or <c>a:custGeom</c>) as self-contained XML, or <see langword="null"/> when the element has none.</param>
/// <param name="ExtensionListXml">The <c>a:extLst</c> child of the element as self-contained XML, or <see langword="null"/> when the element has none.</param>
internal sealed record LineSketchRead(LineSketch Sketch, string? GeometryXml, string? ExtensionListXml);

/// <summary>
/// Maps <c>ask:lineSketchStyleProps</c> of <c>a:ln/a:extLst</c> ([MS-ODRAWXML] 2.38, <c>CT_LineSketchStyleProperties</c>) to a <see cref="LineSketch"/> and back (spec 10 FR-FMT-097,
/// SR-FMT-055). The class is self-contained: it works on the <see cref="LineExtension"/> that <see cref="LineReader"/> keeps and on an <see cref="PptxXmlWriter"/> that the line writer owns.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which extension.</b> [MS-ODRAWXML] defines the element and its namespace (<c>http://schemas.microsoft.com/office/drawing/2018/sketchyshapes</c>, prefix <c>ask</c>) but no
/// <c>uri</c> for the <c>a:ext</c> that holds it under <c>a:ln</c>. Files that Office writes use <see cref="ExtensionUri"/>; this class does not depend on it for reading: an
/// <c>a:ext</c> is the sketch extension when its first element child is <c>ask:lineSketchStyleProps</c>, whatever its <c>uri</c>, and a written extension keeps the <c>uri</c> that the
/// file had.
/// </para>
/// <para>
/// <b>Reading.</b> The attribute <c>sd</c> (<c>ST_LineSketchSeed</c>, an unsigned 32-bit integer) is the seed; a seed that only the <c>ask:seed</c> child declares is read as the seed too
/// (the attribute wins when both are present). A value that is not an unsigned integer is reported with PS0410, a value above 4,294,967,295 is clamped with PS0411, and the seed is then null
/// or the clamped value. The <c>ask:type</c> choice maps to <see cref="LineSketchType"/>: <c>ask:lineSketchNone</c>, <c>ask:lineSketchCurved</c>, <c>ask:lineSketchFreehand</c> and
/// <c>ask:lineSketchScribble</c>; an absent <c>ask:type</c>, an empty one, or one whose first child is not in the choice reads as <see cref="LineSketchType.None"/>, the last with PS1002.
/// The geometry child and the <c>a:extLst</c> child of the element are kept as XML text for <see cref="Write"/>; any other content is not mapped.
/// </para>
/// <para>
/// <b>Writing (how the line writer calls it).</b> The line writer writes <c>a:extLst</c> of <c>a:ln</c> from the extensions of <see cref="LineReadDetails.Extensions"/> in file order. For each
/// extension it asks <see cref="IsSketchExtension"/>: the first sketch extension is written by <see cref="Write"/> when <see cref="LineProperties.Sketch"/> is not null, and left out when it is null (the sketch was
/// removed); a second sketch extension and every other extension are copied with <c>WriteRaw</c> as before. When the file had no sketch extension and
/// the line has a sketch, the line writer calls <see cref="Write"/> with <see langword="null"/> as <c>original</c> after the extensions that were read, and starts <c>a:extLst</c> if no
/// extension started it. <see cref="Write"/> writes the whole <c>a:ext</c>. A sketch that is equal to the one of the original is written as the original XML, so that nothing of it is lost;
/// a changed or new one is written in the form of Office: <c>sd</c> when the seed is declared, the geometry child that the original had (a new sketch has none unless the caller names one),
/// <c>ask:type</c> with the element of the choice, and the <c>a:extLst</c> that the original had.
/// </para>
/// </remarks>
internal static class LineSketchMapping
{
    /// <summary>The namespace of <c>ask:lineSketchStyleProps</c> ([MS-ODRAWXML] 2.38).</summary>
    internal const string Namespace = "http://schemas.microsoft.com/office/drawing/2018/sketchyshapes";

    /// <summary>The prefix that Office gives <see cref="Namespace"/>.</summary>
    internal const string Prefix = "ask";

    /// <summary>
    /// The <c>uri</c> of the <c>a:ext</c> of <c>a:ln</c> that holds the sketch, as Office writes it. [MS-ODRAWXML] does not publish it, so it is observed, not confirmed (spec 21 section 5.6
    /// calls such a row <c>Observed</c>).
    /// </summary>
    internal const string ExtensionUri = "{C807C97D-BFC1-408E-A445-0C87EB9F89A2}";

    private const string PropertiesName = "lineSketchStyleProps";
    private const string TypeName = "type";
    private const string SeedName = "seed";
    private const string SeedAttribute = "sd";

    private static readonly XNamespace s_ask = Namespace;

    // The raw XML of an extension is well-formed and has no document type declaration; it is looked into with the framework reader, as the other extensions are.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = false,
    };

    // ---- reading -------------------------------------------------------------------------------------------------------------------------

    /// <summary>Tells whether an extension of <c>a:ln</c> holds <c>ask:lineSketchStyleProps</c> as its first element child.</summary>
    /// <param name="extension">The extension as <see cref="LineReader"/> kept it.</param>
    /// <returns><see langword="true"/> when the extension is the sketch extension; <see langword="false"/> for any other, and for XML that cannot be read on its own.</returns>
    public static bool IsSketchExtension(LineExtension extension)
    {
        return FindProperties(extension.RawXml) is not null;
    }

    /// <summary>Reads the sketched style of an extension of <c>a:ln</c> (SR-FMT-055).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, which locates the diagnostics at the extension that it has just read.</param>
    /// <param name="values">The value reader of <paramref name="reader"/>.</param>
    /// <param name="extension">The extension as <see cref="LineReader"/> kept it.</param>
    /// <returns>The sketch and what is kept beside it, or <see langword="null"/> when the extension is not a sketch extension.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static LineSketchRead? Read(PptxReadContext context, PptxPartReader reader, PptxValueReader values, LineExtension extension)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(values);
        return Map(extension.RawXml, new Diagnostics(context, reader, values));
    }

    /// <summary>Reads the sketched style of an extension of <c>a:ln</c> without reporting.</summary>
    /// <param name="extension">The extension as <see cref="LineReader"/> kept it.</param>
    /// <returns>The sketch and what is kept beside it, or <see langword="null"/> when the extension is not a sketch extension.</returns>
    public static LineSketchRead? Read(LineExtension extension)
    {
        return Map(extension.RawXml, null);
    }

    private static LineSketchRead? Map(string rawXml, Diagnostics? diagnostics)
    {
        if (FindProperties(rawXml) is not { } properties)
        {
            return null;
        }

        uint? seed = null;
        if (properties.Attribute(SeedAttribute) is { } attribute)
        {
            seed = ReadSeed(diagnostics, attribute.Value, SeedAttribute, isAttribute: true);
        }

        LineSketchType type = LineSketchType.None;
        bool hasType = false;
        string? geometry = null;
        string? extensionList = null;
        string? seedText = null;
        foreach (XElement child in properties.Elements())
        {
            if (IsDrawingMl(child.Name) && child.Name.LocalName is "prstGeom" or "custGeom")
            {
                geometry ??= Serialize(child);
            }
            else if (IsDrawingMl(child.Name) && child.Name.LocalName == "extLst")
            {
                extensionList ??= Serialize(child);
            }
            else if (child.Name == s_ask + TypeName && !hasType)
            {
                hasType = true;
                type = ReadType(diagnostics, child);
            }
            else if (child.Name == s_ask + SeedName)
            {
                seedText ??= child.Value;
            }
        }

        if (seed is null && seedText is not null && properties.Attribute(SeedAttribute) is null)
        {
            seed = ReadSeed(diagnostics, seedText, SeedName, isAttribute: false);
        }

        return new LineSketchRead(new LineSketch(type, seed), geometry, extensionList);
    }

    // CT_LineSketchTypeProperties: a choice of four empty elements, minOccurs 0. The first child decides.
    private static LineSketchType ReadType(Diagnostics? diagnostics, XElement type)
    {
        foreach (XElement child in type.Elements())
        {
            if (child.Name.Namespace == s_ask)
            {
                switch (child.Name.LocalName)
                {
                    case "lineSketchNone":
                        return LineSketchType.None;
                    case "lineSketchCurved":
                        return LineSketchType.Curved;
                    case "lineSketchFreehand":
                        return LineSketchType.Freehand;
                    case "lineSketchScribble":
                        return LineSketchType.Scribble;
                    default:
                        break;
                }
            }

            diagnostics?.ReportUnknownType();
            return LineSketchType.None;
        }

        return LineSketchType.None;
    }

    // ST_LineSketchSeed: xsd:unsignedInt. A value above the range is clamped by the value reader; text that is no integer is reported and gives no seed.
    private static uint? ReadSeed(Diagnostics? diagnostics, string text, string name, bool isAttribute)
    {
        if (diagnostics is null)
        {
            ValueParseResult<long> result = OoxmlValues.ParseInteger(text, 0, uint.MaxValue, ParseStrictness.Lenient);
            return result.Status is ValueParseStatus.Invalid or ValueParseStatus.Empty ? null : (uint)result.Value;
        }

        return diagnostics.Values.TryParseInteger(text, name, 0, uint.MaxValue, out long value, isAttribute: isAttribute) ? (uint)value : null;
    }

    private static bool IsDrawingMl(XName name)
    {
        return name.NamespaceName is OoxmlNamespaces.DrawingMlTransitional or OoxmlNamespaces.DrawingMlStrict;
    }

    // The first element child of the a:ext, when it is ask:lineSketchStyleProps; null when the XML cannot be read on its own (a prefix that only an ancestor declared).
    private static XElement? FindProperties(string rawXml)
    {
        XElement extension;
        try
        {
            using var text = new StringReader(rawXml);
            using var xml = XmlReader.Create(text, s_rawSettings);
            extension = XElement.Load(xml, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }
        catch (XmlException)
        {
            return null;
        }

        if (!IsDrawingMl(extension.Name) || extension.Name.LocalName != "ext")
        {
            return null;
        }

        foreach (XElement child in extension.Elements())
        {
            return child.Name == s_ask + PropertiesName ? child : null;
        }

        return null;
    }

    // XML text that declares the namespaces its names use, so that it can be put back anywhere.
    private static string Serialize(XElement element)
    {
        return element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    // ---- writing -------------------------------------------------------------------------------------------------------------------------

    /// <summary>Writes the <c>a:ext</c> that holds the sketched style of a line, inside the <c>a:extLst</c> that the caller started.</summary>
    /// <param name="writer">The part writer.</param>
    /// <param name="prefix">The prefix of the DrawingML main namespace in the part, normally <c>a</c>.</param>
    /// <param name="sketch">The sketch of the line.</param>
    /// <param name="original">The extension that the sketch was read from, or <see langword="null"/> when the line has a new sketch. Its <c>uri</c>, geometry and <c>a:extLst</c> are kept.</param>
    /// <param name="geometryXml">The geometry child for a sketch without an original, as self-contained XML (<c>a:prstGeom</c> or <c>a:custGeom</c>), or <see langword="null"/> to write none; ignored when the original has one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="prefix"/> or <paramref name="sketch"/> is <see langword="null"/>.</exception>
    /// <exception cref="XmlException"><paramref name="geometryXml"/> is not well-formed.</exception>
    public static void Write(PptxXmlWriter writer, string prefix, LineSketch sketch, LineExtension? original = null, string? geometryXml = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(sketch);
        LineSketchRead? read = original is { } extension ? Read(extension) : null;
        if (original is { } kept && read is not null && read.Sketch == sketch)
        {
            // Unchanged: the extension as the file wrote it, with whatever the model does not hold.
            writer.Writer.WriteRaw(kept.RawXml);
            return;
        }

        writer.StartElement(prefix, PptxNames.Ext, s_extensionOrder);
        writer.WriteAttribute("uri", original?.Uri ?? ExtensionUri);
        XmlWriter xml = writer.Writer;
        xml.WriteStartElement(Prefix, PropertiesName, Namespace);
        if (sketch.Seed is { } seed)
        {
            xml.WriteAttributeString(SeedAttribute, seed.ToString(CultureInfo.InvariantCulture));
        }

        WriteFragment(xml, read?.GeometryXml ?? geometryXml);
        xml.WriteStartElement(Prefix, TypeName, Namespace);
        xml.WriteStartElement(Prefix, ElementName(sketch.Type), Namespace);
        xml.WriteEndElement();
        xml.WriteEndElement();
        WriteFragment(xml, read?.ExtensionListXml);
        xml.WriteEndElement();
        writer.EndElement();
    }

    private static readonly PptxAttributeOrder s_extensionOrder = new("uri");

    private static string ElementName(LineSketchType type)
    {
        return type switch
        {
            LineSketchType.Curved => "lineSketchCurved",
            LineSketchType.Freehand => "lineSketchFreehand",
            LineSketchType.Scribble => "lineSketchScribble",
            _ => "lineSketchNone",
        };
    }

    // Copies stored XML through the writer, so that the namespaces of the part are applied to it as to the rest.
    private static void WriteFragment(XmlWriter xml, string? fragment)
    {
        if (fragment is null)
        {
            return;
        }

        using var text = new StringReader(fragment);
        using var reader = XmlReader.Create(text, s_rawSettings);
        XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace).WriteTo(xml);
    }

    // ---- diagnostics ---------------------------------------------------------------------------------------------------------------------

    private sealed class Diagnostics(PptxReadContext context, PptxPartReader reader, PptxValueReader values)
    {
        public PptxValueReader Values { get; } = values;

        public void ReportUnknownType()
        {
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.UnknownPresetToken, reader.CurrentLocation(), default, "lineSketchStyleProps/type");
        }
    }
}
