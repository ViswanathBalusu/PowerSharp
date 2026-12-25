// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Themes;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>
/// Brings a chart of a workbook to a slide (spec 31 FR-IMP-452 to FR-IMP-460, SR-IMP-112). It is used inside <see cref="Workbook.Read{T}"/>.
/// </summary>
/// <remarks>
/// The chart part and the parts that it needs go into a presentation in memory with the theme of the workbook, where the readers of charts of presentations read them. The chart is
/// then cloned to the target as any shape of another presentation is.
/// </remarks>
internal sealed class ChartImport
{
    private const string Relationships = OoxmlNamespaces.RelationshipsTransitional;
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string PresentationNamespace = OoxmlNamespaces.PresentationMlTransitional;
    private const string DrawingNamespace = OoxmlNamespaces.DrawingMlTransitional;
    private const string InternalNames = "_xlchart.";

    private static readonly XNamespace s_chart = ChartPartFamilies.ChartGraphicDataUri;
    private static readonly XNamespace s_extended = ChartPartFamilies.ChartExGraphicDataUri;
    private static readonly string[] s_accents = ["accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];
    private static readonly PackageReadOptions s_readOptions = new() { NormalizeStrictRelationshipTypes = true };
    private static readonly PackageWriteOptions s_writeOptions = new() { CompressionLevel = 1 };
    private static readonly Lazy<byte[]> s_blank = new(MakeBlank, LazyThreadSafetyMode.PublicationOnly);

    // The size of a chart that has none in the workbook.
    private static readonly Size2D s_defaultSize = new(Length.FromInches(5), Length.FromInches(3));

    private readonly Workbook _workbook;
    private readonly WorkbookSheet _sheet;
    private readonly WorkbookChart _chart;
    private readonly WorkbookChartImportOptions _options;
    private int _images;
    private XElement? _theme;

    // The charts of the newer kinds have no values in a workbook, only names of cells.
    private bool _needsValues;

    /// <summary>Initializes the import.</summary>
    internal ChartImport(Workbook workbook, WorkbookSheet sheet, WorkbookChart chart, WorkbookChartImportOptions options)
    {
        _workbook = workbook;
        _sheet = sheet;
        _chart = chart;
        _options = options;
        Policy = options.EmbedWorkbook ?? (workbook.WasEncrypted ? EmbeddedWorkbookPolicy.ReferencedRangesOnly : EmbeddedWorkbookPolicy.Full);
    }

    /// <summary>Gets which workbook the chart keeps.</summary>
    internal EmbeddedWorkbookPolicy Policy { get; }

    /// <summary>Adds the chart as the frontmost shape.</summary>
    /// <param name="shapes">The shapes that get it.</param>
    /// <param name="presentation">Their presentation.</param>
    /// <exception cref="FeatureNotSupportedException">The chart is of a type that the model does not have, or its part is damaged.</exception>
    internal ChartFrame AddTo(ShapeCollection shapes, Presentation presentation)
    {
        return Use(frame =>
        {
            if (EmbeddedWorkbookBuilder.Build(_workbook, frame.Chart, Policy) is { } workbook)
            {
                frame.Chart.Data.AttachWorkbook(workbook);
            }

            Rect2D bounds = GetBounds(shapes, presentation);
            ChartFrame clone = shapes.InsertClone(shapes.Count, frame);
            clone.Transform = new DeclaredTransform(bounds.Location, bounds.Size, null, null, null);
            return clone;
        });
    }

    /// <summary>Reads the chart into a presentation of its own, which exists as long as the call.</summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="use">Uses the chart. Its values are those that the options ask for, and it has no workbook.</param>
    /// <returns>What <paramref name="use"/> returns.</returns>
    /// <exception cref="FeatureNotSupportedException">The chart is of a type that the model does not have, or its part is damaged.</exception>
    internal T Use<T>(Func<ChartFrame, T> use)
    {
        byte[] package = BuildPackage();
        using var stream = new MemoryStream(package, writable: false);
        using var source = Presentation.Load(stream, new LoadOptions { Format = DocumentFormat.Pptx, Limits = _workbook.Scope.Limits });
        ChartFrame frame = source.Slides[0].Shapes.Descendants().OfType<ChartFrame>().FirstOrDefault() ?? throw Unsupported();
        Chart chart = frame.Chart;
        if (!chart.IsReadable || chart.PlotArea.Groups.Count == 0)
        {
            throw Unsupported();
        }

        if (_options.RefreshCaches || _needsValues)
        {
            ChartCacheRefresher.Refresh(chart, _workbook);
        }

        return use(frame);
    }

    private Rect2D GetBounds(ShapeCollection shapes, Presentation presentation)
    {
        Rect2D anchor = _chart.Info.AnchorBounds;
        Length width = Positive(anchor.Width, s_defaultSize.Width);
        Length height = Positive(anchor.Height, s_defaultSize.Height);
        return _options.Bounds is { } bounds
            ? new Rect2D(bounds.Location, new Size2D(Positive(bounds.Width, width), Positive(bounds.Height, height)))
            : new Rect2D(ContentArea.GetTopLeft(shapes, presentation), new Size2D(width, height));
    }

    private static Length Positive(Length length, Length other)
    {
        return length > Length.Zero ? length : other;
    }

    private FeatureNotSupportedException Unsupported()
    {
        DiagnosticLocation location = Locate();
        var exception = new FeatureNotSupportedException(
            DiagnosticDescriptors.WorkbookChartUnsupported.Code, "The chart '" + _chart.Info.Name + "' of the sheet '" + _sheet.Name + "' has a type that is not supported, or its part is damaged.", location);
        _workbook.Diagnostics.ReportAndThrow(DiagnosticDescriptors.WorkbookChartUnsupported, exception, location);
        return exception;
    }

    private DiagnosticLocation Locate()
    {
        return new DiagnosticLocation(PartName: _chart.Part.Name.Value, XmlPath: _chart.IsExtended ? "/cx:chartSpace" : "/c:chartSpace");
    }

    private static byte[] MakeBlank()
    {
        using var presentation = Presentation.Create();
        while (presentation.Slides.Count == 0)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private byte[] BuildPackage()
    {
        using OperationScope scope = _workbook.Scope.BeginNested();
        using var blank = new MemoryStream(s_blank.Value, writable: false);
        using var package = OpcPackage.Open(blank, s_readOptions, scope);
        OpcPart chart = AddChart(package);
        OpcPart slide = package.GetPart(PartName.Parse(SlidePart))!;
        string id = slide.Relationships.AddInternal(_chart.IsExtended ? ChartRelationshipTypes.ChartEx : ChartRelationshipTypes.Chart, chart.Name).Id;
        Write(slide, MakeSlide(id));
        AddTheme(package, slide);
        using var output = new MemoryStream();
        package.Save(output, s_writeOptions, null, scope);
        scope.Complete();
        return output.ToArray();
    }

    private XDocument MakeSlide(string relationshipId)
    {
        XNamespace p = PresentationNamespace;
        XNamespace a = DrawingNamespace;
        XNamespace c = _chart.IsExtended ? s_extended : s_chart;
        Rect2D anchor = _chart.Info.AnchorBounds;
        return new XDocument(new XElement(
            p + "sld",
            new XAttribute(XNamespace.Xmlns + "p", PresentationNamespace),
            new XAttribute(XNamespace.Xmlns + "a", DrawingNamespace),
            new XAttribute(XNamespace.Xmlns + "r", Relationships),
            new XElement(p + "cSld", new XElement(
                p + "spTree",
                new XElement(p + "nvGrpSpPr", new XElement(p + "cNvPr", new XAttribute("id", 1), new XAttribute("name", string.Empty)), new XElement(p + "cNvGrpSpPr"), new XElement(p + "nvPr")),
                new XElement(p + "grpSpPr"),
                new XElement(
                    p + "graphicFrame",
                    new XElement(
                        p + "nvGraphicFramePr",
                        new XElement(
                            p + "cNvPr", new XAttribute("id", 2), new XAttribute("name", _chart.Info.Name), _chart.Description is { Length: > 0 } text ? new XAttribute("descr", text) : null),
                        new XElement(p + "cNvGraphicFramePr"),
                        new XElement(p + "nvPr")),
                    new XElement(
                        p + "xfrm",
                        new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(a + "ext", new XAttribute("cx", Positive(anchor.Width, s_defaultSize.Width).Emu), new XAttribute("cy", Positive(anchor.Height, s_defaultSize.Height).Emu))),
                    new XElement(a + "graphic", new XElement(
                        a + "graphicData", new XAttribute("uri", c.NamespaceName), new XElement(c + "chart", new XAttribute(XName.Get("id", Relationships), relationshipId)))))))));
    }

    // The chart is read with the theme of the workbook, so that what is taken from the theme is that of the workbook.
    private void AddTheme(OpcPackage package, OpcPart slide)
    {
        if (Follow(slide, "slideLayout") is not { } layout || Follow(layout, "slideMaster") is not { } master || Follow(master, "theme") is not { } target)
        {
            return;
        }

        XNamespace a = DrawingNamespace;
        Write(target, new XDocument(new XElement(
            a + "theme", new XAttribute(XNamespace.Xmlns + "a", DrawingNamespace), new XAttribute("name", "Workbook"), new XElement(a + "themeElements", GetTheme().Elements()))));

        OpcPart? Follow(OpcPart part, string type)
        {
            return part.Relationships.GetByType(OoxmlNamespaces.TransitionalRelationshipTypePrefix + type).FirstOrDefault()?.ResolvedTarget is { } name ? package.GetPart(name) : null;
        }
    }

    // The colors, fonts and style matrix of the workbook as an a:themeOverride.
    private XElement GetTheme()
    {
        if (_theme is null)
        {
            ThemeOverride whole = ThemeColorResolver.Copy(_workbook.Palette.Theme);
            using var stream = new MemoryStream(ChartThemeOverrideMapper.Write(whole, _workbook.Scope, "/ppt/theme/themeOverride1.xml"), writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, _workbook.Scope);
            _theme = XElement.Load(reader);
        }

        return _theme;
    }

    private OpcPart AddChart(OpcPackage package)
    {
        XDocument? xml = TryRead(_chart.Part);
        if (xml?.Root is not { } root || root.Name != (_chart.IsExtended ? s_extended : s_chart) + "chartSpace")
        {
            throw Unsupported();
        }

        RemovePivotSource(root);
        bool isLinked = RemoveExternalData(root);
        isLinked |= FixFormulas(root);
        if (isLinked)
        {
            _workbook.Report(DiagnosticDescriptors.WorkbookExternalLink, Locate());
        }

        ThemeColorResolver? colors = _options.ThemeColors == ThemeColorPolicy.KeepSourceColors ? new ThemeColorResolver(_workbook.Palette.Theme, GetTheme(), root) : null;
        colors?.Resolve(root);
        string name = _chart.IsExtended ? "/ppt/charts/chartEx1.xml" : "/ppt/charts/chart1.xml";
        OpcPart part = package.AddPart(PartName.Parse(name), _chart.Part.ContentType);
        CopyRelated(package, _chart.Part, part, colors);
        if (colors is not null && !part.Relationships.GetByType(ChartRelationshipTypes.ThemeOverride).Any())
        {
            // What the chart does not say itself, such as the colors of its series, comes from the style of the chart and the theme.
            AddThemeOverride(package, part, root);
        }

        Write(part, xml);
        return part;
    }

    private void RemovePivotSource(XElement root)
    {
        XElement[] pivot = [.. root.Elements(s_chart + "pivotSource"), .. root.Elements(s_chart + "chart").Elements(s_chart + "pivotFmts")];
        if (pivot.Any(static element => element.Name.LocalName == "pivotSource"))
        {
            _workbook.Report(DiagnosticDescriptors.WorkbookChartUnsupported, Locate());
            pivot.Remove();
        }
    }

    // The part of the workbook never holds its data. A link to another workbook is not followed.
    private static bool RemoveExternalData(XElement root)
    {
        XElement[] data = [.. root.Elements(s_chart + "externalData"), .. root.Elements(s_extended + "chartData").Elements(s_extended + "externalData")];
        data.Remove();
        root.Elements(s_chart + "printSettings").Elements(s_chart + "legacyDrawingHF").Remove();
        return data.Length > 0;
    }

    // Returns whether a formula refers to another workbook.
    private bool FixFormulas(XElement root)
    {
        bool isLinked = false;
        foreach (XElement element in root.Descendants().Where(static element => element.Name.LocalName == "f" && (element.Name.Namespace == s_chart || element.Name.Namespace == s_extended)))
        {
            string formula = element.Value;

            // [0] is the workbook itself.
            string own = formula.Replace("[0]!", string.Empty, StringComparison.Ordinal);
            if (own.StartsWith(InternalNames, StringComparison.OrdinalIgnoreCase))
            {
                own = _workbook.Book.DefinedNames.FirstOrDefault(name => string.Equals(name.Name, own, StringComparison.OrdinalIgnoreCase))?.Formula ?? own;
                _needsValues = true;
            }

            if (own != formula)
            {
                element.Value = own;
            }

            isLinked |= WorkbookQualifiers.Remove(own) != own;
        }

        return isLinked;
    }

    private void CopyRelated(OpcPackage package, OpcPart source, OpcPart target, ThemeColorResolver? colors)
    {
        foreach (Relationship relationship in source.Relationships)
        {
            bool isExternal = relationship.TargetMode == TargetMode.External;
            if (!ChartPartFamilies.TryGetByRelationshipType(relationship.Type, isExternal, out ChartPartFamilyRow? row))
            {
                continue;
            }

            string type = ChartRelationshipTypes.Translate(relationship.Type);
            if (isExternal)
            {
                if (row.Family is ChartPartFamily.Hyperlink or ChartPartFamily.Image)
                {
                    _ = target.Relationships.Add(type, relationship.Target, TargetMode.External, relationship.Id);
                }

                continue;
            }

            if (relationship.ResolvedTarget is not { } name || _workbook.Book.Source!.Package!.GetPart(name) is not { } part || GetName(row.Family, part) is not { } newName)
            {
                continue;
            }

            OpcPart copy = package.AddPart(PartName.Parse(newName), part.ContentType);
            _ = target.Relationships.AddInternal(type, copy.Name, relationship.Id);
            if (row.Family == ChartPartFamily.ChartUserShapes)
            {
                CopyRelated(package, part, copy, colors);
                if (TryRead(part) is { Root: { } root } drawing)
                {
                    colors?.Resolve(root);
                    Write(copy, drawing);
                    continue;
                }
            }

            using Stream input = part.OpenRead();
            using Stream output = copy.OpenWrite();
            input.CopyTo(output);
        }
    }

    // The parts of a chart that are copied. The data of the chart gets a new workbook.
    private string? GetName(ChartPartFamily family, OpcPart part)
    {
        return family switch
        {
            ChartPartFamily.ChartStyle => "/ppt/charts/style1.xml",
            ChartPartFamily.ChartColorStyle => "/ppt/charts/colors1.xml",
            ChartPartFamily.ChartUserShapes => "/ppt/drawings/drawing1.xml",
            ChartPartFamily.ThemeOverride => "/ppt/theme/themeOverride1.xml",
            ChartPartFamily.Image => "/ppt/media/chartImage" + (++_images).ToString(CultureInfo.InvariantCulture) + "." + (part.Name.Extension is { Length: > 0 } extension ? extension : "bin"),
            _ => null,
        };
    }

    private void AddThemeOverride(OpcPackage package, OpcPart chart, XElement root)
    {
        OpcPart part = package.AddPart(PartName.Parse("/ppt/theme/themeOverride1.xml"), "application/vnd.openxmlformats-officedocument.themeOverride+xml");
        Write(part, new XDocument(new XElement(GetTheme())));
        _ = chart.Relationships.AddInternal(ChartRelationshipTypes.ThemeOverride, part.Name);
        XNamespace c = root.Name.Namespace;
        if (root.Element(c + "clrMapOvr") is null)
        {
            var map = new XElement(
                c + "clrMapOvr",
                ThemeColorResolver.DefaultMap.Select(static pair => new XAttribute(pair.Key, pair.Value)),
                s_accents.Select(static slot => new XAttribute(slot, slot)));

            // Its place is before the pivot source, the protection and the chart (CT_ChartSpace), and after the chart and its texts in CT_ChartSpace of the extended charts.
            if (_chart.IsExtended)
            {
                (root.Elements().LastOrDefault(static element => element.Name.LocalName is "chart" or "spPr" or "txPr") ?? root.Elements().Last()).AddAfterSelf(map);
            }
            else
            {
                root.Elements().First(static element => element.Name.LocalName is "protection" or "chart").AddBeforeSelf(map);
            }
        }
    }

    private XDocument? TryRead(OpcPart part)
    {
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, _workbook.Scope, part.Name.Value));
            return XDocument.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            return null;
        }
    }

    private static void Write(OpcPart part, XDocument xml)
    {
        using Stream stream = part.OpenWrite();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new System.Text.UTF8Encoding(false), Indent = false });
        xml.Save(writer);
    }
}
