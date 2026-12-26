// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Reads and writes <c>cs:chartStyle</c> (SR-CHM-090, spec 16 tables 5.10.1 and 5.10.2). The content of the entries is read with the readers of DrawingML, each element in a document
/// of its own. A part is written as it was read, with the number that was set: the entries of the model cannot be changed.
/// </summary>
/// <param name="open">Makes a read context for a fragment of the part.</param>
internal sealed class ChartStylePartMapper(Func<XElement, Func<ChartReadContext, object?>, object?> open)
{
    internal const string Cs = "http://schemas.microsoft.com/office/drawing/2012/chartStyle";

    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string C = ChartExNamespaces.C;

    private const int MaxDepth = 64;

    private const int MaxCharacters = 1 << 22;

    private static readonly string[] s_schemeColors = ["tx1", "tx2", "bg1", "bg2", "dk1", "dk2", "lt1", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink", "phClr"];

    private static readonly ImmutableArray<(string Name, ChartStyleElement Element)> s_entries =
    [
        ("axisTitle", ChartStyleElement.AxisTitle), ("categoryAxis", ChartStyleElement.CategoryAxis), ("chartArea", ChartStyleElement.ChartArea), ("dataLabel", ChartStyleElement.DataLabel),
        ("dataLabelCallout", ChartStyleElement.DataLabelCallout), ("dataPoint", ChartStyleElement.DataPoint), ("dataPoint3D", ChartStyleElement.DataPoint3D), ("dataPointLine", ChartStyleElement.DataPointLine),
        ("dataPointMarker", ChartStyleElement.DataPointMarker), ("dataPointMarkerLayout", ChartStyleElement.DataPointMarkerLayout), ("dataPointWireframe", ChartStyleElement.DataPointWireframe),
        ("dataTable", ChartStyleElement.DataTable), ("downBar", ChartStyleElement.DownBar), ("dropLine", ChartStyleElement.DropLine), ("errorBar", ChartStyleElement.ErrorBar), ("floor", ChartStyleElement.Floor),
        ("gridlineMajor", ChartStyleElement.GridlineMajor), ("gridlineMinor", ChartStyleElement.GridlineMinor), ("hiLoLine", ChartStyleElement.HighLowLine), ("leaderLine", ChartStyleElement.LeaderLine),
        ("legend", ChartStyleElement.Legend), ("plotArea", ChartStyleElement.PlotArea), ("plotArea3D", ChartStyleElement.PlotArea3D), ("seriesAxis", ChartStyleElement.SeriesAxis),
        ("seriesLine", ChartStyleElement.SeriesLine), ("title", ChartStyleElement.Title), ("trendline", ChartStyleElement.Trendline), ("trendlineLabel", ChartStyleElement.TrendlineLabel),
        ("upBar", ChartStyleElement.UpBar), ("valueAxis", ChartStyleElement.ValueAxis), ("wall", ChartStyleElement.Wall),
    ];

    // The entries of a style have the same few scheme colors, each of which would take a reader of its own.
    private readonly Dictionary<string, ColorSpec?> _colors = new(StringComparer.Ordinal);

    /// <summary>Reads the part.</summary>
    /// <param name="content">The bytes of the part.</param>
    /// <returns>The model, or <see langword="null"/> when the part is no chart style.</returns>
    public ChartStylePart? Read(byte[] content)
    {
        XElement root = LoadToRead(content);
        if (root.Name != XName.Get("chartStyle", Cs) || !int.TryParse((string?)root.Attribute("id"), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
        {
            return null;
        }

        var entries = new List<ChartStyleEntry>();
        foreach (XElement element in root.Elements().Where(static element => element.Name.NamespaceName == Cs))
        {
            foreach ((string name, ChartStyleElement of) in s_entries)
            {
                if (name == element.Name.LocalName)
                {
                    entries.Add(ReadEntry(element, of));
                    break;
                }
            }
        }

        return new ChartStylePart(id, entries, content);
    }

    /// <summary>Writes the part of a model.</summary>
    /// <param name="part">The model.</param>
    /// <returns>The bytes, or <see langword="null"/> when nothing was changed.</returns>
    public static byte[]? Write(ChartStylePart part)
    {
        if (part.Id == part.LoadedId)
        {
            return null;
        }

        XElement root = Load(part.Content);
        root.SetAttributeValue("id", part.Id.ToString(CultureInfo.InvariantCulture));
        return Save(root);
    }

    // A style part is small and shallow. One that is not is refused before a tree is built from it, because trees are copied by recursion.
    internal static XElement Load(byte[] content)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxCharacters };
        using (var scan = XmlReader.Create(new MemoryStream(content, writable: false), settings))
        {
            while (scan.Read())
            {
                if (scan.Depth > MaxDepth)
                {
                    throw new XmlException("The style part is nested too deeply.");
                }
            }
        }

        using var reader = XmlReader.Create(new MemoryStream(content, writable: false), settings);
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    // The part of a Strict package has the DrawingML namespace of that class. It is read with the Transitional one, as every other part is.
    internal static XElement LoadToRead(byte[] content)
    {
        XElement root = Load(content);
        foreach (XElement element in root.DescendantsAndSelf().Where(static element => OoxmlNamespaces.IsStrict(element.Name.NamespaceName)))
        {
            element.Name = XName.Get(element.Name.LocalName, OoxmlNamespaces.ToTransitional(element.Name.NamespaceName));
        }

        foreach (XElement element in root.DescendantsAndSelf().Where(static element => element.Attributes().Any(static attribute => OoxmlNamespaces.IsStrict(attribute.Name.NamespaceName))))
        {
            element.ReplaceAttributes(element.Attributes().Select(static attribute => OoxmlNamespaces.IsStrict(attribute.Name.NamespaceName)
                ? new XAttribute(XName.Get(attribute.Name.LocalName, OoxmlNamespaces.ToTransitional(attribute.Name.NamespaceName)), attribute.Value)
                : attribute).ToArray());
        }

        return root;
    }

    internal static byte[] Save(XElement root)
    {
        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
        {
            writer.WriteStartDocument(true);
            root.WriteTo(writer);
        }

        return output.ToArray();
    }

    private ChartStyleEntry ReadEntry(XElement entry, ChartStyleElement of)
    {
        XElement? Child(string name)
        {
            return entry.Element(XName.Get(name, Cs));
        }

        XElement? line = Child("lnRef");
        XElement? fill = Child("fillRef");
        XElement? effect = Child("effectRef");
        XElement? font = Child("fontRef");
        (RunProperties? run, TextBodyProperties? body) = ReadText(Child("defRPr"), Child("bodyPr"));
        ChartStyleEntryModifiers modifiers = ChartStyleEntryModifiers.None;
        foreach (string token in ((string?)entry.Attribute("mods") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            modifiers |= token == "allowNoFillOverride" ? ChartStyleEntryModifiers.AllowNoFillOverride
                : token == "allowNoLineOverride" ? ChartStyleEntryModifiers.AllowNoLineOverride : ChartStyleEntryModifiers.None;
        }

        MarkerLayout? marker = of == ChartStyleElement.DataPointMarkerLayout
            ? new MarkerLayout(MarkerOf((string?)entry.Attribute("symbol")), int.TryParse((string?)entry.Attribute("size"), NumberStyles.None, CultureInfo.InvariantCulture, out int size) ? size : null)
            : null;
        return new ChartStyleEntry(
            of,
            Matrix(line),
            Matrix(fill),
            Matrix(effect),
            font is null ? null : new FontReference(
                (string?)font.Attribute("idx") switch { "major" => ThemeFontCollectionIndex.Major, "minor" => ThemeFontCollectionIndex.Minor, _ => ThemeFontCollectionIndex.None },
                ReadColor(font)),
            Child("spPr") is { } shape ? ReadShape(shape) : null,
            run,
            body,
            marker,
            modifiers,
            double.TryParse(Child("lineWidthScale")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double scale) ? scale : null,
            StyleColor(line),
            StyleColor(fill),
            StyleColor(effect),
            StyleColor(font));
    }

    private static MarkerSymbol? MarkerOf(string? token)
    {
        return token is not null && Enum.TryParse(token, ignoreCase: true, out MarkerSymbol symbol) && Enum.IsDefined(symbol) ? symbol : null;
    }

    private StyleMatrixReference? Matrix(XElement? reference)
    {
        return reference is not null && int.TryParse((string?)reference.Attribute("idx"), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? new StyleMatrixReference(index, ReadColor(reference))
            : null;
    }

    private ChartStyleColor? StyleColor(XElement? reference)
    {
        if (reference?.Element(XName.Get("styleClr", Cs)) is not { } color)
        {
            return null;
        }

        int? index = int.TryParse((string?)color.Attribute("val"), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;
        bool ignores = ((string?)reference.Attribute("mods"))?.Contains("ignoreCSTransforms", StringComparison.Ordinal) == true;
        return new ChartStyleColor(index, ignores, ReadTransforms(color));
    }

    // The color element among the children of an element.
    internal ColorSpec? ReadColor(XElement holder)
    {
        if (holder.Elements().FirstOrDefault(static child => child.Name.NamespaceName == A) is not { } color)
        {
            return null;
        }

        string? key = GetKey(color);
        if (key is not null && _colors.TryGetValue(key, out ColorSpec? known))
        {
            return known;
        }

        var read = (ColorSpec?)open(new XElement(XName.Get("holder", A), color), static content => DrawingColorReader.ReadChoice(content.Reader, new PptxValueReader(content.Context, content.Reader)));
        if (key is not null)
        {
            _colors.Add(key, read);
        }

        return read;
    }

    // Names a scheme color whose transforms are plain numbers. Any other color, which can have something to report, is read each time that it stands in the part.
    private static string? GetKey(XElement color)
    {
        if (color.Name.LocalName != "schemeClr" || color.Attribute("val") is not { NextAttribute: null, PreviousAttribute: null } name || !s_schemeColors.Contains(name.Value))
        {
            return null;
        }

        var key = new StringBuilder(name.Value);
        foreach (XNode node in color.Nodes())
        {
            if (node is not XElement { HasElements: false } transform || transform.Name.NamespaceName != A || transform.Name.LocalName is not ("lumMod" or "lumOff")
                || transform.Attribute("val") is not { NextAttribute: null, PreviousAttribute: null } amount || amount.Value.Length is 0 or > 6 || !amount.Value.All(char.IsAsciiDigit) || !transform.IsEmpty)
            {
                return null;
            }

            _ = key.Append(' ').Append(transform.Name.LocalName).Append(' ').Append(amount.Value);
        }

        return key.ToString();
    }

    // Transforms are read as those of a color.
    internal IReadOnlyList<ColorTransform> ReadTransforms(XElement holder)
    {
        var color = new XElement(XName.Get("schemeClr", A), new XAttribute("val", "accent1"), holder.Elements().Where(static child => child.Name.NamespaceName == A));
        ColorSpec? read = ReadColor(new XElement(XName.Get("holder", A), color));
        return read is null ? [] : [.. read.Transforms];
    }

    private ShapeFormat ReadShape(XElement shape)
    {
        var wrapped = new XElement(XName.Get("spPr", C), shape.Attributes(), shape.Nodes());
        return (ShapeFormat)open(wrapped, static content =>
        {
            var format = new ChartElementFormat();
            _ = content.ReadFormat(format);
            return format.Shape;
        })!;
    }

    private (RunProperties? Run, TextBodyProperties? Body) ReadText(XElement? run, XElement? body)
    {
        if (run is null && body is null)
        {
            return (null, null);
        }

        var wrapped = new XElement(
            XName.Get("txPr", C),
            new XElement(XName.Get("bodyPr", A), body?.Attributes(), body?.Nodes()),
            new XElement(XName.Get("p", A), new XElement(XName.Get("pPr", A), new XElement(XName.Get("defRPr", A), run?.Attributes(), run?.Nodes()))));
        var text = (TextBody)open(wrapped, static content => content.ReadBody())!;
        return (run is null ? null : text.Paragraphs[0].Properties.DefaultRunProperties, body is null ? null : text.Properties);
    }
}
