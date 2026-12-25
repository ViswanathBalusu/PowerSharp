// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The files of a chart document that is written.</summary>
/// <param name="Files">The files, with their paths in the document.</param>
/// <param name="IsOriginal">Whether they are those that the chart was read from.</param>
internal sealed record OdfChartDocument(IReadOnlyList<OdfObjectFile> Files, bool IsOriginal);

/// <summary>
/// Writes charts as chart documents: the chart with its styles and its values in a local table (spec 23 FR-ODP-383, FR-ODP-406).
/// </summary>
/// <remarks>
/// <para>
/// A chart that was read from an ODF document and has not changed is written with the files that it was read from, when the target may contain them. Every other
/// chart is written anew with its effective formatting, since the automatic colors and texts of the model mean nothing to other programs. The embedded workbook
/// has no place in ODF; the values that the chart shows are in the local table (PS2365).
/// </para>
/// <para>What the classes and properties of ODF cannot say is reported as PS2325 with the feature <c>chart.*</c>. A chart without a class becomes a picture, which the caller writes.</para>
/// </remarks>
internal sealed class OdfChartWriter
{
    private const string XmlMediaType = "text/xml";
    private readonly Presentation _presentation;
    private readonly OdfTargetProfile _profile;
    private readonly IChartSnapshotService? _snapshots;
    private readonly OdfSaveLosses _losses;
    private readonly OperationScope _scope;

    /// <summary>Initializes the writer for one save.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="profile">What the target may contain.</param>
    /// <param name="snapshots">Draws the pictures of charts, or <see langword="null"/>.</param>
    /// <param name="losses">Receives what cannot be written as it is.</param>
    /// <param name="scope">The operation.</param>
    public OdfChartWriter(Presentation presentation, OdfTargetProfile profile, IChartSnapshotService? snapshots, OdfSaveLosses losses, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(losses);
        ArgumentNullException.ThrowIfNull(scope);
        _presentation = presentation;
        _profile = profile;
        _snapshots = snapshots;
        _losses = losses;
        _scope = scope;
    }

    /// <summary>Draws a chart.</summary>
    /// <param name="frame">The chart.</param>
    /// <returns>A PNG picture, or <see langword="null"/> when nothing can draw it.</returns>
    public IBlobSource? Draw(ChartFrame frame)
    {
        ReadOnlyMemory<byte> picture = _snapshots?.RenderPicture(frame, 192, _scope.Cancellation) ?? default;
        return picture.IsEmpty ? null : new OdfMediaWriter.BytesSource(picture.ToArray());
    }

    /// <summary>Makes the document of a chart.</summary>
    /// <param name="frame">The chart.</param>
    /// <param name="theme">The colors of the page.</param>
    /// <returns>The document, or <see langword="null"/> for a chart that ODF has no form for.</returns>
    public OdfChartDocument? Prepare(ChartFrame frame, OdfThemeResolver theme)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(theme);
        if (ReadOriginal(frame) is { } original)
        {
            return original;
        }

        Chart chart = frame.Chart;
        if (chart.Kind != ChartKind.Classic || !chart.IsReadable || chart.Series.Count == 0)
        {
            return null;
        }

        if ((chart.ThemeOverride is not null || chart.ColorMapOverride is not null) && chart.GetEffective().Theme is { } own)
        {
            theme = new OdfThemeResolver(own, font => own.ResolveTypeface(font, null), null);
        }

        ShapeFrame bounds = frame.GetEffectiveFrame().Value;
        var size = new Size2D(bounds.Width, bounds.Height);
        var document = new Document(this, chart, new OdfChartStyleWriter(_presentation, _profile, theme, size, _losses), size);
        return document.Write();
    }

    private static MemoryStream ReadEntry(ZipPackageReader zip, ZipPackageEntry entry)
    {
        var content = new MemoryStream();
        using Stream stream = zip.OpenEntry(entry);
        stream.CopyTo(content);
        content.Position = 0;
        return content;
    }

    private static bool TryReadVersion(XmlReader reader, out OdfVersion version)
    {
        version = OdfVersion.Odf12;
        string? text = reader.MoveToContent() == XmlNodeType.Element ? reader.GetAttribute("version", OdfNamespaces.OfficeUri) : null;
        switch (text)
        {
            case null or "1.0" or "1.1" or "1.2":
                return true;
            case "1.3":
                version = OdfVersion.Odf13;
                return true;
            case "1.4":
                version = OdfVersion.Odf14;
                return true;
            default:
                return false;
        }
    }

    // The files that an unchanged chart was read from, when they fit the target.
    private OdfChartDocument? ReadOriginal(ChartFrame frame)
    {
        if (frame.OdfDocument is not { } source || !ReferenceEquals(source.Home, _presentation) || frame.Chart.IsChanged || !_profile.WritesLibreOfficeExtensions)
        {
            return null;
        }

        using Stream stream = _presentation.Blobs.Get(source.Data).OpenRead();
        using var zip = ZipPackageReader.Open(stream, _scope);
        var files = new List<OdfObjectFile>();
        bool hasContent = false;
        foreach (ZipPackageEntry entry in zip.Entries)
        {
            if (entry.IsFolder || entry.Name == OdfFormatDetection.MimetypeEntryName || entry.Name.StartsWith("META-INF/", StringComparison.Ordinal))
            {
                continue;
            }

            bool isXml = entry.Name.EndsWith(".xml", StringComparison.Ordinal);
            if (entry.Name.EndsWith("/content.xml", StringComparison.Ordinal))
            {
                // A document in the document needs its folder in the manifest; the chart is written anew instead.
                return null;
            }

            using MemoryStream content = ReadEntry(zip, entry);
            if (entry.Name == "content.xml")
            {
                using XmlReader reader = OdfXmlReaderFactory.Create(content, _scope, entry.Name);
                if (!TryReadVersion(reader, out OdfVersion version) || version > _profile.Version)
                {
                    return null;
                }

                hasContent = true;
            }

            byte[] data = content.ToArray();
            files.Add(new OdfObjectFile(entry.Name, isXml ? XmlMediaType : OdfMediaWriter.PictureMediaType(FlatOdfResourceNames.PictureExtension(data)), new OdfMediaWriter.BytesSource(data)));
        }

        return hasContent ? new OdfChartDocument(files, IsOriginal: true) : null;
    }

    private void Report(string feature)
    {
        _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, "odf.chart." + feature);
    }

    /// <summary>One chart while it is written.</summary>
    private sealed class Document(OdfChartWriter owner, Chart chart, OdfChartStyleWriter styles, Size2D size)
    {
        private readonly EffectiveChart _effective = chart.GetEffective();
        private readonly OdfChartTable _table = new();
        private readonly Dictionary<ChartSeries, EffectiveChartSeries> _looks = chart.GetEffective().Series.ToDictionary(static series => series.Index).Join(
            chart.Series, static look => look.Key, static series => series.Index, static (look, series) => (series, look.Value)).ToDictionary(static pair => pair.series, static pair => pair.Value);

        private readonly List<SeriesColumns> _columns = [];
        private ChartGroup _main = null!;
        private ChartClassTraits _traits = null!;
        private StockChartGroup? _stock;
        private string? _categories;
        private ChartValues? _categoryValues;

        public OdfChartDocument? Write()
        {
            if (!TryPlan())
            {
                return null;
            }

            // The styles get their names while the chart is written, and stand in front of it.
            using var body = new MemoryStream();
            OdfXmlPartWriter.Write(body, OdfRootKind.Content, owner._profile.Version, owner._profile.Filter(WriteBody), owner._scope);
            byte[] fragment = body.ToArray();
            ReportUnwritten();

            using var content = new MemoryStream();
            OdfXmlPartWriter.Write(
                content,
                OdfRootKind.Content,
                owner._profile.Version,
                xml =>
                {
                    owner._profile.Filter(filtered =>
                    {
                        MasterPageWriter.Start(filtered, OdfNamespace.Office, "automatic-styles");
                        styles.WriteAutomaticStyles(filtered);
                        filtered.WriteEndElement();
                    })(xml);
                    MasterPageWriter.ReplayChildren(fragment, xml, owner._scope, "content.xml");
                },
                owner._scope);
            using var common = new MemoryStream();
            OdfXmlPartWriter.Write(
                common,
                OdfRootKind.Styles,
                owner._profile.Version,
                owner._profile.Filter(xml =>
                {
                    MasterPageWriter.Start(xml, OdfNamespace.Office, "styles");
                    styles.WriteCommonStyles(xml);
                    xml.WriteEndElement();
                }),
                owner._scope);
            using var meta = new MemoryStream();
            OdfXmlPartWriter.Write(
                meta,
                OdfRootKind.Meta,
                owner._profile.Version,
                static xml =>
                {
                    MasterPageWriter.Start(xml, OdfNamespace.Office, "meta");
                    MasterPageWriter.Start(xml, OdfNamespace.Meta, "generator");
                    xml.WriteString(OdfMetaWriter.Generator);
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                },
                owner._scope);
            return new OdfChartDocument(
                [
                    new OdfObjectFile("content.xml", XmlMediaType, new OdfMediaWriter.BytesSource(content.ToArray())),
                    new OdfObjectFile("styles.xml", XmlMediaType, new OdfMediaWriter.BytesSource(common.ToArray())),
                    new OdfObjectFile("meta.xml", XmlMediaType, new OdfMediaWriter.BytesSource(meta.ToArray())),
                    .. styles.Pictures,
                ],
                IsOriginal: false);
        }

        private static void Start(XmlWriter xml, string localName, string? style = null)
        {
            MasterPageWriter.Start(xml, OdfNamespace.Chart, localName);
            Attribute(xml, "style-name", style);
        }

        private static void Attribute(XmlWriter xml, string localName, string? value)
        {
            if (value is not null)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Chart, localName, value);
            }
        }

        private static bool IsXy(ChartSeries series)
        {
            return series.Group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        }

        private static string Range(ChartValues values)
        {
            return values.FormatCode is { Length: > 0 } code ? code : NumberStyleConverter.General;
        }

        // ---- What is written ----

        // Finds the class of the whole chart and the order of its series, and puts the values into the table.
        private bool TryPlan()
        {
            IReadOnlyList<ChartGroup> groups = [.. chart.PlotArea.Groups.Where(static group => group.Series.Count > 0)];
            _stock = groups.OfType<StockChartGroup>().FirstOrDefault();
            _main = _stock ?? groups.FirstOrDefault(static group => group is BarChartGroup) ?? groups[0];
            if (groups.Any(static group => ChartClassMapper.FromGroup(group, out _) is null))
            {
                return false;
            }

            _traits = ChartClassMapper.FromGroup(_main, out bool isApproximated)!;
            if (isApproximated)
            {
                owner.Report("class");
            }

            List<ChartSeries> order = [.. chart.Series];
            if (_stock is not null && !TryOrderStock(groups, order))
            {
                return false;
            }

            _categoryValues = order.Where(static series => !IsXy(series)).Select(static series => series.Categories).FirstOrDefault(static values => values.PointCount > 0);
            if (_categoryValues is { } categories)
            {
                _categories = _table.SetCategories(categories);
                if (order.Any(series => !IsXy(series) && series.Categories.PointCount > 0 && !HasSameValues(series.Categories, categories)))
                {
                    // The table has one column of categories for all series.
                    owner.Report("categories");
                }
            }

            foreach (ChartSeries series in order)
            {
                _columns.Add(AddColumns(series));
                if (_table.CellCount > OdfChartTable.MaxCells)
                {
                    return false;
                }
            }

            return true;
        }

        // ODF wants the volume, then open, low, high and close.
        private bool TryOrderStock(IReadOnlyList<ChartGroup> groups, List<ChartSeries> order)
        {
            IReadOnlyList<ChartSeries> prices = _stock!.Series;
            List<ChartGroup> others = [.. groups.Where(group => group != _stock)];
            if (prices.Count is not (3 or 4) || others.Count > 1 || (others.Count == 1 && others[0] is not BarChartGroup { Series.Count: 1 }))
            {
                return false;
            }

            int high = prices.Count - 3;
            order.Clear();
            if (others.Count == 1)
            {
                order.Add(others[0].Series[0]);
            }

            if (high == 1)
            {
                order.Add(prices[0]);
            }

            order.Add(prices[high + 1]);
            order.Add(prices[high]);
            order.Add(prices[high + 2]);
            return true;
        }

        private static bool HasSameValues(ChartValues left, ChartValues right)
        {
            if (ReferenceEquals(left, right) || (left.Formula is not null && left.Formula == right.Formula))
            {
                return true;
            }

            if (left.PointCount != right.PointCount || left.LevelCount != right.LevelCount)
            {
                return false;
            }

            for (int index = 0; index < left.PointCount; index++)
            {
                if (!left[index].Equals(right[index]))
                {
                    return false;
                }
            }

            return true;
        }

        private SeriesColumns AddColumns(ChartSeries series)
        {
            string name = series.GetEffectiveName();
            var domains = new List<string>();
            (string Values, string Name) main;
            if (series.Group.Kind == ChartGroupKind.Bubble && series.BubbleSizes is { } sizes)
            {
                domains.Add(_table.Add(series.YValues, null).Values);
                domains.Add(AddXValues(series));
                main = _table.Add(sizes, name);
            }
            else if (IsXy(series))
            {
                domains.Add(AddXValues(series));
                main = _table.Add(series.YValues, name);
            }
            else
            {
                main = _table.Add(series.Values, name);
            }

            var errors = new List<(ErrorBars Bars, string? Plus, string? Minus)>();
            foreach (ErrorBars bars in series.ErrorBars)
            {
                bool isCustom = bars.ValueType == ErrorBarValueType.Custom;
                errors.Add((
                    bars,
                    isCustom && bars.Plus is { PointCount: > 0 } plus ? _table.Add(plus, null).Values : null,
                    isCustom && bars.Minus is { PointCount: > 0 } minus ? _table.Add(minus, null).Values : null));
            }

            return new SeriesColumns(series, domains, main.Values, main.Name, errors);
        }

        // Without horizontal values, and with texts, the points stand at 1, 2, 3.
        private string AddXValues(ChartSeries series)
        {
            ChartValues values = series.XValues;
            return values.IsNumeric
                ? _table.Add(values, null).Values
                : _table.Add(static index => ChartValue.FromNumber(index + 1), series.YValues.PointCount, null).Values;
        }

        private void WriteBody(XmlWriter xml)
        {
            MasterPageWriter.Start(xml, OdfNamespace.Office, "body");
            MasterPageWriter.Start(xml, OdfNamespace.Office, "chart");
            MasterPageWriter.Start(xml, OdfNamespace.Chart, "chart");
            WriteLength(xml, "width", size.Width);
            WriteLength(xml, "height", size.Height);
            Attribute(xml, "class", "chart:" + _traits.Class);
            Attribute(xml, "style-name", styles.Begin().Area(_effective.ChartArea).Text(_effective.Text).GetName());
            if (chart.GetEffectiveTitle() is { } title)
            {
                WriteTitle(xml, chart.Title, title, 0, isMovable: true);
            }

            if (chart.Legend is { } legend)
            {
                WriteLegend(xml, legend);
            }

            WritePlotArea(xml);
            _table.Write(xml);
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        // ---- Titles, legend, places ----

        private void WriteTitle(XmlWriter xml, ChartTitle? title, string text, double rotation, bool isMovable)
        {
            TextBody? rich = title?.Text?.Rich;
            Angle? declared = rich?.Properties.Rotation ?? title?.TextFormat.Body.Rotation;
            double degrees = declared is { } angle && angle != ChartTextFormat.AutomaticRotation ? angle.Degrees : rotation;
            EffectiveRunProperties look = title?.TextFormat.GetEffective() ?? _effective.Text;
            OdfChartStyleWriter.Builder style = styles.Begin().Rotate(degrees).Text(look);
            ManualLayout? layout = isMovable ? title?.Layout : null;
            bool isPlaced = IsPlaced(layout);
            style = style.Set("auto-position", !isPlaced);
            if (title is not null)
            {
                style = style.Area(title.Format.GetEffective());
            }

            Start(xml, "title");
            if (isPlaced)
            {
                WritePosition(xml, layout!);
            }

            WriteOverlay(xml, title?.Overlay == true);
            Attribute(xml, "style-name", style.GetName());
            if (rich is null)
            {
                foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
                {
                    MasterPageWriter.Start(xml, OdfNamespace.Text, "p");
                    WriteSpan(xml, line, null);
                    xml.WriteEndElement();
                }
            }
            else
            {
                WriteRich(xml, rich);
            }

            xml.WriteEndElement();
        }

        private void WriteRich(XmlWriter xml, TextBody text)
        {
            foreach (Paragraph paragraph in text.Paragraphs)
            {
                MasterPageWriter.Start(xml, OdfNamespace.Text, "p");
                foreach (InlineItem item in paragraph.Items)
                {
                    switch (item)
                    {
                        case Run run:
                            WriteSpan(xml, run.Text, run.GetEffective());
                            break;
                        case TextField field:
                            WriteSpan(xml, field.CachedText, field.GetEffective());
                            break;
                        case LineBreak:
                            MasterPageWriter.Start(xml, OdfNamespace.Text, "line-break");
                            xml.WriteEndElement();
                            break;
                        default:
                            owner.Report("text");
                            break;
                    }
                }

                xml.WriteEndElement();
            }
        }

        private void WriteSpan(XmlWriter xml, string text, EffectiveRunProperties? look)
        {
            string clean = OdfPageText.Clean(text);
            if (look is null)
            {
                MasterPageWriter.WriteLine(xml, clean);
                return;
            }

            MasterPageWriter.Start(xml, OdfNamespace.Text, "span");
            if (styles.GetTextStyle(look) is { } name)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Text, "style-name", name);
            }

            MasterPageWriter.WriteLine(xml, clean);
            xml.WriteEndElement();
        }

        private void WriteLegend(XmlWriter xml, Legend legend)
        {
            Start(xml, "legend");
            Attribute(xml, "legend-position", legend.Position switch
            {
                LegendPosition.Left => "start",
                LegendPosition.Top => "top",
                LegendPosition.Bottom => "bottom",
                LegendPosition.TopRight => "top-end",
                _ => "end",
            });
            bool isPlaced = IsPlaced(legend.Layout);
            if (isPlaced)
            {
                WritePosition(xml, legend.Layout!);
            }

            WriteOverlay(xml, legend.Overlay);
            Attribute(
                xml,
                "style-name",
                styles.Begin().Set("auto-position", !isPlaced).Area(legend.Format.GetEffective()).Text(legend.TextFormat.GetEffective()).GetName());
            xml.WriteEndElement();
            if (legend.Overrides.Any(static entry => entry.IsDeleted || entry.TextFormat is not null))
            {
                owner.Report("legendEntry");
            }
        }

        // A distance from the automatic place needs the layout of the program that shows the chart.
        private bool IsPlaced(ManualLayout? layout)
        {
            if (layout is null or { X: null, Y: null })
            {
                return false;
            }

            if (layout is { X: not null, Y: not null, XMode: LayoutMode.Edge, YMode: LayoutMode.Edge })
            {
                return true;
            }

            owner.Report("layout");
            return false;
        }

        private void WritePosition(XmlWriter xml, ManualLayout layout)
        {
            WriteLength(xml, "x", new Length((long)Math.Round(layout.X!.Value * size.Width.Emu)));
            WriteLength(xml, "y", new Length((long)Math.Round(layout.Y!.Value * size.Height.Emu)));
        }

        private void WriteOverlay(XmlWriter xml, bool isOverlay)
        {
            if (!isOverlay)
            {
                return;
            }

            if (owner._profile.WritesLibreOfficeExtensions)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Loext, "overlay", "true");
            }
            else
            {
                owner.Report("overlay");
            }
        }

        private static void WriteLength(XmlWriter xml, string localName, Length length)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Svg, localName, OdfLength.Format(length));
        }

        // ---- The plot area ----

        private void WritePlotArea(XmlWriter xml)
        {
            ManualLayout? layout = chart.PlotArea.Layout;
            bool isPlaced = layout is { Width: > 0, Height: > 0 } && IsPlaced(layout);
            OdfChartStyleWriter.Builder style = styles.Begin()
                .Set("auto-position", !isPlaced)
                .Set("auto-size", !isPlaced)
                .Set("include-hidden-cells", !chart.PlotVisibleOnly)
                .Set("treat-empty-cells", chart.DisplayBlanksAs switch
                {
                    BlanksDisplay.Zero => "use-zero",
                    BlanksDisplay.Span => "ignore",
                    _ => "leave-gap",
                });
            style = AddClass(style);
            Start(xml, "plot-area");
            if (isPlaced)
            {
                WriteBox(xml, layout!);
            }

            if (_traits.Is3D)
            {
                WriteView(xml, ref style);
            }

            Attribute(xml, "style-name", style.GetName());
            if (isPlaced && layout!.Target == LayoutTarget.Inner)
            {
                MasterPageWriter.Start(xml, owner._profile.Version < OdfVersion.Odf13 ? OdfNamespace.Loext : OdfNamespace.Chart, "coordinate-region");
                WriteBox(xml, layout);
                xml.WriteEndElement();
            }

            if (_traits.Is3D)
            {
                // The elements of an ODF scene have eight lights; one of them shines, as in the charts of LibreOffice.
                for (int light = 0; light < 8; light++)
                {
                    MasterPageWriter.Start(xml, OdfNamespace.Dr3d, "light");
                    MasterPageWriter.Attribute(xml, OdfNamespace.Dr3d, "diffuse-color", light != 1 ? "#808080" : _main is PieChartGroup ? "#4c4c4c" : "#666666");
                    MasterPageWriter.Attribute(xml, OdfNamespace.Dr3d, "direction", light == 1 ? "(0.2 0.4 1)" : "(0 0 1)");
                    MasterPageWriter.Attribute(xml, OdfNamespace.Dr3d, "enabled", light == 1 ? "true" : "false");
                    MasterPageWriter.Attribute(xml, OdfNamespace.Dr3d, "specular", light == 0 ? "true" : "false");
                    xml.WriteEndElement();
                }
            }

            WriteAxes(xml);
            foreach (SeriesColumns columns in _columns)
            {
                WriteSeries(xml, columns);
            }

            WriteStockMarkers(xml);
            WriteWalls(xml);
            xml.WriteEndElement();
        }

        private void WriteBox(XmlWriter xml, ManualLayout layout)
        {
            WritePosition(xml, layout);
            double width = layout.WidthMode == LayoutMode.Edge ? layout.Width!.Value - layout.X!.Value : layout.Width!.Value;
            double height = layout.HeightMode == LayoutMode.Edge ? layout.Height!.Value - layout.Y!.Value : layout.Height!.Value;
            WriteLength(xml, "width", new Length((long)Math.Round(Math.Max(width, 0) * size.Width.Emu)));
            WriteLength(xml, "height", new Length((long)Math.Round(Math.Max(height, 0) * size.Height.Emu)));
        }

        private OdfChartStyleWriter.Builder AddClass(OdfChartStyleWriter.Builder style)
        {
            style = style.Set("three-dimensional", _traits.Is3D);
            switch (_main)
            {
                case BarChartGroup:
                    style = style.Set("vertical", _traits.IsVertical).Set("deep", _traits.IsDeep);
                    if (_traits.Solid is { } solid)
                    {
                        style = style.Set("solid-type", solid);
                    }

                    break;
                case LineChartGroup or AreaChartGroup:
                    style = style.Set("deep", _traits.IsDeep);
                    break;
                case PieChartGroup { Is3D: false } pie:
                    style = style.Set("angle-offset", (450 - pie.FirstSliceAngle) % 360);
                    break;
                case PieChartGroup:
                    style = style.Set("angle-offset", (450 - (chart.View3D.RotationY ?? 0)) % 360);
                    break;
                case DoughnutChartGroup ring:
                    style = style.Set("angle-offset", (450 - ring.FirstSliceAngle) % 360);
                    break;
                case OfPieChartGroup:
                    style = style.Set("angle-offset", 90);
                    break;
                case SurfaceChartGroup:
                    // Programs without surfaces show bars, which stand behind each other then.
                    style = style.Set("deep", true);
                    break;
                case StockChartGroup stock:
                    style = style.Set("japanese-candle-stick", stock.UpDownBars is not null);
                    break;
                default:
                    break;
            }

            if (_main is BarChartGroup or LineChartGroup or AreaChartGroup)
            {
                style = style.Set("stacked", _traits.IsStacked).Set("percentage", _traits.IsPercentage);
            }

            if (_main is ScatterChartGroup or LineChartGroup)
            {
                bool isSmooth = _main.Series.All(static series => series.Smooth);
                style = style.Set("interpolation", isSmooth ? "cubic-spline" : "none").Set("lines", _main.Series.Any(series => _looks[series].Format.Line.IsVisible));
            }

            return style;
        }

        // The camera looks along the depth, and the matrix turns the chart in front of it.
        private void WriteView(XmlWriter xml, ref OdfChartStyleWriter.Builder style)
        {
            View3D view = chart.View3D;
            bool isPie = _main is PieChartGroup;

            // A pie lies on its back in the scene of ODF.
            double x = ((view.RotationX ?? (view.IsDeclared ? 0 : 15)) - (isPie ? 90 : 0)) * Math.PI / 180;
            double y = isPie ? 0 : (view.RotationY ?? (view.IsDeclared ? 0 : 20)) * Math.PI / 180;
            bool isRight = !isPie && (view.RightAngleAxes ?? view.IsDeclared);
            style = style.Set("right-angled-axes", isRight);
            (double sinX, double cosX) = DeterministicMath.SinCos(x);
            (double sinY, double cosY) = DeterministicMath.SinCos(y);
            double[] matrix = [cosY, 0, sinY, -sinY * sinX, cosX, cosY * sinX, -sinY * cosX, -sinX, cosY * cosX];
            Write("transform", "matrix (" + string.Join(' ', matrix.Select(static value => Math.Round(value, 12).ToString("R", CultureInfo.InvariantCulture))) + " 0cm 0cm 0cm)");
            Write("vrp", "(0 0 35000)");
            Write("vpn", "(0 0 1)");
            Write("vup", "(0 1 0)");
            Write("projection", isRight || view.Perspective == 0 ? "parallel" : "perspective");
            Write("distance", "4.2cm");
            Write("focal-length", "8cm");
            Write("shadow-slant", "0");
            Write("shade-mode", "flat");
            Write("ambient-color", isPie ? "#b3b3b3" : "#cccccc");
            Write("lighting-mode", "true");

            void Write(string localName, string value)
            {
                MasterPageWriter.Attribute(xml, OdfNamespace.Dr3d, localName, value);
            }
        }

        // ---- Axes ----

        private void WriteAxes(XmlWriter xml)
        {
            if (chart.PlotArea.Axes.Count == 0)
            {
                // A pie has axes in ODF: one names the categories, and the other one turns with the clock.
                Start(xml, "axis");
                Attribute(xml, "dimension", "x");
                Attribute(xml, "name", "primary-x");
                Attribute(xml, "style-name", styles.Begin().Set("visible", false).GetName());
                WriteCategories(xml);
                xml.WriteEndElement();
                Start(xml, "axis");
                Attribute(xml, "dimension", "y");
                Attribute(xml, "name", "primary-y");
                Attribute(xml, "style-name", styles.Begin().Set("visible", false).Set("reverse-direction", true).GetName());
                xml.WriteEndElement();
                return;
            }

            foreach ((AxisRole role, string dimension, string name) in (ReadOnlySpan<(AxisRole, string, string)>)
            [
                (AxisRole.PrimaryCategory, "x", "primary-x"),
                (AxisRole.PrimaryValue, "y", "primary-y"),
                (AxisRole.Series, "z", "primary-z"),
                (AxisRole.SecondaryCategory, "x", "secondary-x"),
                (AxisRole.SecondaryValue, "y", "secondary-y"),
            ])
            {
                if (chart.PlotArea.GetAxis(role) is { } axis)
                {
                    WriteAxis(xml, axis, dimension, name);
                }
            }
        }

        private void WriteCategories(XmlWriter xml)
        {
            if (_categories is not null)
            {
                Start(xml, "categories");
                MasterPageWriter.Attribute(xml, OdfNamespace.Table, "cell-range-address", _categories);
                xml.WriteEndElement();
            }
        }

        private void WriteAxis(XmlWriter xml, ChartAxis axis, string dimension, string name)
        {
            EffectiveChartAxis look = _effective.Axes.First(item => item.Id == axis.Id);
            Start(xml, "axis");
            Attribute(xml, "dimension", dimension);
            Attribute(xml, "name", name);
            Attribute(xml, "style-name", GetAxisStyle(axis, look));
            if (axis.Title is { } title && !axis.IsDeleted)
            {
                WriteTitle(xml, title, title.GetEffectiveText(), axis.Position is AxisPosition.Left or AxisPosition.Right ? -90 : 0, isMovable: false);
                if (title.Layout is not null)
                {
                    owner.Report("layout");
                }
            }

            if (name == "primary-x")
            {
                WriteCategories(xml);
            }

            WriteGrid("major", look.MajorGridlines);
            WriteGrid("minor", look.MinorGridlines);
            xml.WriteEndElement();

            void WriteGrid(string kind, EffectiveShapeFormat? lines)
            {
                if (lines is not null)
                {
                    Start(xml, "grid", styles.Begin().Line(lines.Line).GetName());
                    Attribute(xml, "class", kind);
                    xml.WriteEndElement();
                }
            }
        }

        private string? GetAxisStyle(ChartAxis axis, EffectiveChartAxis look)
        {
            AxisScaling scaling = axis.Scaling;
            OdfChartStyleWriter.Builder style = styles.Begin()
                .Set("visible", !axis.IsDeleted)
                .Set("display-label", axis.TickLabelPosition != TickLabelPosition.None)
                .Set("logarithmic", scaling.LogBase is not null)

                // The categories of a radar run against the clock in ODF, unless the axis is reversed.
                .Set("reverse-direction", (scaling.Orientation == AxisOrientation.MaxMin) != IsRadarCategory(axis))
                .Set("tick-marks-major-inner", axis.MajorTickMark is TickMark.Inside or TickMark.Cross)
                .Set("tick-marks-major-outer", axis.MajorTickMark is TickMark.Outside or TickMark.Cross)
                .Set("tick-marks-minor-inner", axis.MinorTickMark is TickMark.Inside or TickMark.Cross)
                .Set("tick-marks-minor-outer", axis.MinorTickMark is TickMark.Outside or TickMark.Cross)
                .Set("axis-position", axis switch
                {
                    { CrossesAt: { } at } => at.ToString("R", CultureInfo.InvariantCulture),
                    { Crosses: AxisCrosses.Minimum } => "start",
                    { Crosses: AxisCrosses.Maximum } => "end",
                    _ => "0",
                })
                .Set("axis-label-position", axis.TickLabelPosition switch
                {
                    TickLabelPosition.Low => "outside-start",
                    TickLabelPosition.High => "outside-end",
                    _ => "near-axis",
                });
            if (scaling.LogBase is { } logarithm && logarithm != 10)
            {
                owner.Report("axisLogBase");
            }

            if (scaling.Minimum is { } minimum)
            {
                style = style.Set("minimum", minimum);
            }

            if (scaling.Maximum is { } maximum)
            {
                style = style.Set("maximum", maximum);
            }

            if (axis.Kind == AxisKind.Value && axis.MajorUnit is { } major)
            {
                style = style.Set("interval-major", major);
                if (axis.MinorUnit is { } minor && minor > 0 && Math.Round(major / minor) is >= 1 and <= int.MaxValue and var divisor)
                {
                    style = style.Set("interval-minor-divisor", divisor);
                }
            }
            else if (axis.MajorUnit is not null || axis.MinorUnit is not null)
            {
                owner.Report("axisUnit");
            }

            if (axis.TickLabelRotation is { } rotation)
            {
                style = style.Rotate(rotation.Degrees);
            }

            if (axis.Role is AxisRole.PrimaryCategory or AxisRole.SecondaryCategory && HasGapsAtTheEnds(axis))
            {
                if (owner._profile.WritesLibreOfficeExtensions)
                {
                    style = style.SetExtension("major-origin", "0.5");
                }
                else
                {
                    owner.Report("categoryPosition");
                }
            }

            // The bars take their distances from the axis of their values.
            if (axis.Kind == AxisKind.Value && FindBars(axis) is { } bars)
            {
                style = style.Set("gap-width", bars.GapWidth).Set("overlap", bars.Is3D ? 0 : bars.Overlap);
            }

            bool isLinked = axis.NumberFormat is not { SourceLinked: false };
            string code = isLinked ? GetSourceFormat(axis) ?? axis.NumberFormat?.FormatCode ?? NumberStyleConverter.General : axis.NumberFormat!.Value.FormatCode;
            style = style.Set("link-data-style-to-source", isLinked);
            if (!isLinked || code != NumberStyleConverter.General)
            {
                style = style.Format(code);
            }

            return style.Line(look.Format.Line).Text(look.TickLabels).GetName();
        }

        private bool IsRadarCategory(ChartAxis axis)
        {
            return axis.Role is AxisRole.PrimaryCategory or AxisRole.SecondaryCategory && chart.PlotArea.Groups.Any(group => group is RadarChartGroup && group.Axes.Contains(axis));
        }

        // Lines and areas of ODF begin at the value axis; those of the model may begin half a category later, as bars always do.
        private bool HasGapsAtTheEnds(ChartAxis axis)
        {
            return !chart.PlotArea.Groups.Any(group => group is not (LineChartGroup or AreaChartGroup) && group.Axes.Contains(axis))
                && (axis.CrossAxis?.CrossBetween ?? CrossBetween.Between) == CrossBetween.Between;
        }

        private BarChartGroup? FindBars(ChartAxis axis)
        {
            return chart.PlotArea.Groups.OfType<BarChartGroup>().FirstOrDefault(group => group.Axes.Contains(axis));
        }

        private string? GetSourceFormat(ChartAxis axis)
        {
            ChartSeries? first = chart.PlotArea.Groups.FirstOrDefault(group => group.Axes.Contains(axis) && group.Series.Count > 0)?.Series[0];
            ChartValues? values = axis.Kind == AxisKind.Value && axis.Role is AxisRole.PrimaryValue or AxisRole.SecondaryValue ? first?.Values : first?.Categories;
            return values is { IsNumeric: true, FormatCode: { Length: > 0 } code } ? code : null;
        }

        // ---- Series ----

        private void WriteSeries(XmlWriter xml, SeriesColumns columns)
        {
            ChartSeries series = columns.Series;
            EffectiveChartSeries look = _looks[series];
            Start(xml, "series");
            Attribute(xml, "values-cell-range-address", columns.Values);
            Attribute(xml, "label-cell-address", columns.Name);
            ChartClassTraits traits = ChartClassMapper.FromGroup(series.Group, out _)!;
            if (traits.Class != "stock")
            {
                // The prices of a stock chart are of its class, which no series can have; the series of a ring are circles for other programs.
                Attribute(xml, "class", "chart:" + (traits.Class == "ring" ? "circle" : traits.Class));
            }

            if (series.Group.AxisGroup == AxisGroup.Secondary)
            {
                Attribute(xml, "attached-axis", "secondary-y");
            }

            ReportClass(series, traits);
            Attribute(xml, "style-name", GetSeriesStyle(series, look));
            foreach (string domain in columns.Domains)
            {
                Start(xml, "domain");
                MasterPageWriter.Attribute(xml, OdfNamespace.Table, "cell-range-address", domain);
                xml.WriteEndElement();
            }

            foreach (Trendline line in series.Trendlines)
            {
                WriteTrendline(xml, line);
            }

            foreach ((ErrorBars bars, string? plus, string? minus) in columns.Errors)
            {
                WriteErrors(xml, bars, plus, minus);
            }

            WritePoints(xml, series, look);
            xml.WriteEndElement();
        }

        // The properties of the plot area are for the main class; the bars, lines and areas of other groups have to be like them.
        private void ReportClass(ChartSeries series, ChartClassTraits traits)
        {
            if (series.Group == _main || series.Group is StockChartGroup)
            {
                return;
            }

            bool hasOwn = traits.Class == "line" && _traits.Class == "bar";
            bool isStacked = !hasOwn && _traits.IsStacked;
            bool isPercentage = !hasOwn && _traits.IsPercentage;
            if (traits.IsStacked != isStacked || traits.IsPercentage != isPercentage || (traits.Class == "bar" && traits.IsVertical != _traits.IsVertical))
            {
                owner.Report("combination");
            }
        }

        private string? GetSeriesStyle(ChartSeries series, EffectiveChartSeries look)
        {
            OdfChartStyleWriter.Builder style = styles.Begin();
            bool isLinear = IsLinear(series);
            if (isLinear)
            {
                style = AddMarker(style.Line(look.Format.Line), look.Marker, look.Format, series.Marker);
                if (series.Smooth != (_main == series.Group && _main.Series.All(static item => item.Smooth)))
                {
                    // One property is for all lines of the chart; the readers that know better find it here.
                    style = style.Set("interpolation", series.Smooth ? "cubic-spline" : "none");
                    owner.Report("smooth");
                }
            }
            else
            {
                style = style.Area(look.Format);
                if (series.Explosion > 0)
                {
                    style = style.Set("pie-offset", Math.Min(series.Explosion, 100));
                    if (series.Explosion > 100)
                    {
                        owner.Report("explosion");
                    }
                }

                if (series.Group is BarChartGroup { Is3D: true } bars)
                {
                    style = style.Set("solid-type", ChartClassMapper.NameOf(series.Shape ?? bars.Shape));
                }
            }

            // Behind every point there is none, so this is what the series itself says.
            var labels = DataLabelResolver.Of(series, int.MaxValue);
            bool isLinked = true;
            if (labels.IsDeclared)
            {
                style = AddLabel(style, series, labels, isPoint: false, out isLinked);
            }

            ChartValues values = series.Group.Kind == ChartGroupKind.Bubble ? series.BubbleSizes ?? series.Values : series.Values;
            if (isLinked && Range(values) is var code && code != NumberStyleConverter.General)
            {
                style = style.Format(code);
            }

            return style.Set("link-data-style-to-source", isLinked).GetName();
        }

        private static bool IsLinear(ChartSeries series)
        {
            return series.Group is LineChartGroup { Is3D: false } or ScatterChartGroup or StockChartGroup or RadarChartGroup { Style: not RadarStyle.Filled };
        }

        private OdfChartStyleWriter.Builder AddMarker(OdfChartStyleWriter.Builder style, EffectiveMarker? marker, EffectiveShapeFormat line, Marker? declared)
        {
            if (marker is not { IsVisible: true })
            {
                return OdfGraphicStyleWriter.ColorOf(line.Line.Fill.Value) is { } color ? style.Set("symbol-type", "none").Symbols(new SolidFill(color)) : style.Set("symbol-type", "none");
            }

            string? name = ChartFormattingMapper.NameOf(marker.Symbol.Value);
            if (name is null || declared is { Format.Line: { Fill: not (null or NoFill) } })
            {
                // ODF has fewer symbols, and they have no outline.
                owner.Report("symbol");
            }

            string side = OdfLength.Format(Length.FromPoints(marker.Size.Value));
            style = style.Set("symbol-type", "named-symbol").Set("symbol-name", name ?? "circle").Set("symbol-width", side).Set("symbol-height", side);
            return style.Symbols(marker.Format.Fill.Value is NoFill && marker.Format.Line.IsVisible ? marker.Format.Line.Fill.Value : marker.Format.Fill.Value);
        }

        private OdfChartStyleWriter.Builder AddLabel(OdfChartStyleWriter.Builder style, ChartSeries series, DataLabelResolver label, bool isPoint, out bool isLinked)
        {
            bool showsValue = label.ShowsValue || label.ShowsBubbleSize;
            bool showsPercentage = label.ShowsPercentage;
            isLinked = true;
            style = style
                .Set("data-label-number", (showsValue, showsPercentage) switch
                {
                    (true, true) => "value-and-percentage",
                    (true, false) => "value",
                    (false, true) => "percentage",
                    _ => "none",
                })
                .Set("data-label-text", label.ShowsCategoryName)
                .Set("data-label-symbol", label.ShowsLegendKey)
                .Set("data-label-series", label.ShowsSeriesName, OdfVersion.Odf13);
            if (series.Group.Kind == ChartGroupKind.Bubble && label.ShowsValue)
            {
                // The value of a bubble is its size in ODF.
                owner.Report("bubbleLabel");
            }

            if (!(showsValue || showsPercentage || label.ShowsCategoryName || label.ShowsSeriesName || label.ShowsCells))
            {
                return style;
            }

            style = style.Separate(label.Separator);
            if (label.Position is { } position)
            {
                style = style.Set("label-position", NameOf(position));
            }

            DataLabelProperties source = (DataLabelProperties?)label.Own ?? label.Levels.Series ?? label.Levels.Group!;
            if ((label.Own?.NumberFormat ?? label.Levels.Series?.NumberFormat ?? label.Levels.Group?.NumberFormat) is { SourceLinked: false } format)
            {
                isLinked = false;
                if (showsPercentage)
                {
                    style = style.Format(format.FormatCode, isPercentage: true);
                }

                if (showsValue || !showsPercentage)
                {
                    style = style.Format(format.FormatCode);
                }
            }

            if (source.Format.IsDeclared || source.CalloutShape is not null)
            {
                owner.Report("labelFormat");
            }

            if (isPoint)
            {
                style = style.Set("link-data-style-to-source", isLinked);
            }

            return style.Text(source.TextFormat.GetEffective());
        }

        private static string NameOf(DataLabelPosition position)
        {
            return position switch
            {
                DataLabelPosition.Center => "center",
                DataLabelPosition.InsideEnd => "inside",
                DataLabelPosition.InsideBase => "near-origin",
                DataLabelPosition.OutsideEnd => "outside",
                DataLabelPosition.Top => "top",
                DataLabelPosition.Bottom => "bottom",
                DataLabelPosition.Left => "left",
                DataLabelPosition.Right => "right",
                _ => "avoid-overlap",
            };
        }

        private void WritePoints(XmlWriter xml, ChartSeries series, EffectiveChartSeries look)
        {
            int count = series.PointCount;
            bool isLinear = IsLinear(series);
            string? pending = null;
            int repeated = 0;
            for (int index = 0; index < count; index++)
            {
                EffectiveDataPoint point = look.GetPoint(index);
                DataPointFormat? format = series.PointFormatList.Find(index);
                DataLabel? own = series.DataLabels?.LabelList.Find(index);
                var label = DataLabelResolver.Of(series, index);
                bool hasText = label.IsVisible && (own?.Text is not null || label.ShowsCells);
                string? style = GetPointStyle(series, look, point, format, own is null ? null : label, isLinear);
                if (repeated > 0 && (hasText || style != pending))
                {
                    WriteRepeated();
                }

                if (!hasText)
                {
                    pending = style;
                    repeated++;
                    continue;
                }

                Start(xml, "data-point", style);
                Start(xml, "data-label");
                if (own?.Text?.Rich is { } rich && rich.Paragraphs.All(static paragraph => paragraph.Items.All(static item => item is not TextField)))
                {
                    WriteRich(xml, rich);
                }
                else
                {
                    foreach (string line in label.GetText().ReplaceLineEndings("\n").Split('\n'))
                    {
                        MasterPageWriter.Start(xml, OdfNamespace.Text, "p");
                        WriteSpan(xml, line, null);
                        xml.WriteEndElement();
                    }
                }

                xml.WriteEndElement();
                xml.WriteEndElement();
            }

            if (repeated > 0)
            {
                WriteRepeated();
            }

            void WriteRepeated()
            {
                Start(xml, "data-point", pending);
                if (repeated > 1)
                {
                    Attribute(xml, "repeated", repeated.ToString(CultureInfo.InvariantCulture));
                }

                xml.WriteEndElement();
                repeated = 0;
            }
        }

        private string? GetPointStyle(ChartSeries series, EffectiveChartSeries look, EffectiveDataPoint point, DataPointFormat? format, DataLabelResolver? own, bool isLinear)
        {

            // Programs have colors of their own for the slices of a pie that name none.
            bool hasFill = !isLinear && ((series.Group.VariesColors && ChartKindCapabilities.IsPieFamily(series.Group.Kind)) || !Equals(point.Format.Fill.Value, look.Format.Fill.Value));
            bool hasLine = !HasSameLook(point.Format.Line, look.Format.Line);
            bool hasMarker = isLinear && !HasSameMarker(point.Marker, look.Marker);
            int? explosion = format?.Explosion is { } distance && distance != series.Explosion ? distance : null;
            if (!hasFill && !hasLine && !hasMarker && explosion is null && own is null)
            {
                return null;
            }

            OdfChartStyleWriter.Builder style = styles.Begin();
            if (hasFill)
            {
                style = style.Area(point.Format);
            }
            else if (hasLine)
            {
                style = style.Line(point.Format.Line);
            }

            if (hasMarker)
            {
                style = AddMarker(style, point.Marker, point.Format, format?.Marker);
            }

            if (explosion is { } offset)
            {
                style = style.Set("pie-offset", Math.Min(offset, 100));
            }

            if (own is { } label)
            {
                // A label that was deleted says so by showing nothing.
                style = label.IsDeclared
                    ? AddLabel(style, series, label, isPoint: true, out _)
                    : style.Set("data-label-number", "none").Set("data-label-text", false).Set("data-label-symbol", false).Set("data-label-series", false, OdfVersion.Odf13);
                if (label.Own?.Layout is not null)
                {
                    owner.Report("labelLayout");
                }
            }

            return style.GetName();
        }

        private static bool HasSameLook(EffectiveLine left, EffectiveLine right)
        {
            return left.IsVisible == right.IsVisible
                && (!left.IsVisible || (left.Width.Value == right.Width.Value && Equals(left.Fill.Value, right.Fill.Value) && Equals(left.Dash.Value, right.Dash.Value) && left.Cap.Value == right.Cap.Value));
        }

        private static bool HasSameMarker(EffectiveMarker? left, EffectiveMarker? right)
        {
            return left is null || right is null
                ? ReferenceEquals(left, right)
                : left.IsVisible == right.IsVisible && (!left.IsVisible || (left.Symbol.Value == right.Symbol.Value && left.Size.Value == right.Size.Value && Equals(left.Format.Fill.Value, right.Format.Fill.Value)));
        }

        private void WriteTrendline(XmlWriter xml, Trendline line)
        {
            string type = line.Type switch
            {
                TrendlineType.Logarithmic => "logarithmic",
                TrendlineType.Exponential => "exponential",
                TrendlineType.Power => "power",
                TrendlineType.Polynomial => "polynomial",
                TrendlineType.MovingAverage => "moving-average",
                _ => "linear",
            };
            if (line.Type is TrendlineType.Polynomial or TrendlineType.MovingAverage && owner._profile.Version < OdfVersion.Odf13 && !owner._profile.WritesLibreOfficeExtensions)
            {
                // ODF 1.2 has the other four types only.
                owner.Report("regression");
                return;
            }

            OdfChartStyleWriter.Builder style = styles.Begin().Set("regression-type", type).Line(line.Format.GetEffective().Line);
            if (!string.IsNullOrEmpty(line.Name))
            {
                style = style.Set("regression-name", OdfPageText.Clean(line.Name), OdfVersion.Odf13);
            }

            if (line.Type == TrendlineType.Polynomial)
            {
                style = style.Set("regression-max-degree", line.Order, OdfVersion.Odf13);
            }

            if (line.Type == TrendlineType.MovingAverage)
            {
                style = style.Set("regression-period", line.Period, OdfVersion.Odf13);
            }

            if (line.Forward != 0)
            {
                style = style.Set("regression-extrapolate-forward", line.Forward, OdfVersion.Odf13);
            }

            if (line.Backward != 0)
            {
                style = style.Set("regression-extrapolate-backward", line.Backward, OdfVersion.Odf13);
            }

            if (line.Intercept is { } intercept)
            {
                style = style.Set("regression-force-intercept", true, OdfVersion.Odf13).Set("regression-intercept-value", intercept, OdfVersion.Odf13);
            }

            Start(xml, "regression-curve", style.GetName());
            if (line.DisplayEquation || line.DisplayRSquared)
            {
                OdfChartStyleWriter.Builder label = styles.Begin();
                if (line.Label is { } declared)
                {
                    label = label.Area(declared.Format.GetEffective()).Text(declared.TextFormat.GetEffective());
                    if (declared.NumberFormat is { SourceLinked: false } format)
                    {
                        label = label.Format(format.FormatCode);
                    }

                    if (declared.Text is not null || declared.Layout is not null)
                    {
                        owner.Report("equation");
                    }
                }

                Start(xml, "equation", label.GetName());
                Attribute(xml, "display-equation", line.DisplayEquation ? "true" : "false");
                Attribute(xml, "display-r-square", line.DisplayRSquared ? "true" : "false");
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        private void WriteErrors(XmlWriter xml, ErrorBars bars, string? plus, string? minus)
        {
            OdfChartStyleWriter.Builder style = styles.Begin()
                .Set("error-upper-indicator", bars.Type != ErrorBarType.Minus)
                .Set("error-lower-indicator", bars.Type != ErrorBarType.Plus)
                .Line(bars.Format.GetEffective().Line);
            switch (bars.ValueType)
            {
                case ErrorBarValueType.Percentage:
                    style = style.Set("error-category", "percentage").Set("error-percentage", bars.Value);
                    break;
                case ErrorBarValueType.StandardDeviation:
                    style = style.Set("error-category", "standard-deviation");
                    if (bars.Value != 1)
                    {
                        // ODF always takes the deviation once.
                        owner.Report("errorIndicator");
                    }

                    break;
                case ErrorBarValueType.StandardError:
                    style = style.Set("error-category", "standard-error");
                    break;
                case ErrorBarValueType.Custom:
                    style = style.Set("error-category", "cell-range");
                    if (plus is not null)
                    {
                        style = style.Set("error-upper-range", plus);
                    }

                    if (minus is not null)
                    {
                        style = style.Set("error-lower-range", minus);
                    }

                    break;
                default:
                    style = style.Set("error-category", "constant").Set("error-upper-limit", bars.Value).Set("error-lower-limit", bars.Value);
                    break;
            }

            if (bars.NoEndCap)
            {
                owner.Report("errorIndicatorCap");
            }

            Start(xml, "error-indicator", style.GetName());
            Attribute(xml, "dimension", bars.Direction == ErrorBarDirection.X ? "x" : "y");
            xml.WriteEndElement();
        }

        // ---- What belongs to the whole plot ----

        private void WriteStockMarkers(XmlWriter xml)
        {
            if (_stock is null)
            {
                return;
            }

            if (_stock.UpDownBars is { } bars)
            {
                Start(xml, "stock-gain-marker", styles.Begin().Area(bars.UpBars.GetEffective()).GetName());
                xml.WriteEndElement();
                Start(xml, "stock-loss-marker", styles.Begin().Area(bars.DownBars.GetEffective()).GetName());
                xml.WriteEndElement();
            }

            if (_stock.HighLowLines is { } lines)
            {
                Start(xml, "stock-range-line", styles.Begin().Line(lines.Format.GetEffective().Line).GetName());
                xml.WriteEndElement();
            }
        }

        private void WriteWalls(XmlWriter xml)
        {
            EffectiveShapeFormat wall = _traits.Is3D ? _effective.BackWall : _effective.PlotArea;
            Start(xml, "wall", styles.Begin().Area(wall).GetName());
            xml.WriteEndElement();
            if (_traits.Is3D)
            {
                Start(xml, "floor", styles.Begin().Area(_effective.Floor).GetName());
                xml.WriteEndElement();
                if (!Equals(_effective.SideWall.Fill.Value, wall.Fill.Value) || !HasSameLook(_effective.SideWall.Line, wall.Line))
                {
                    owner.Report("sideWall");
                }
            }
        }

        private void ReportUnwritten()
        {
            if (chart.Data.SourceKind != ChartDataSourceKind.None)
            {
                owner._losses.Report(DiagnosticDescriptors.ChartWorkbookDropped, "chart.workbook");
            }

            Report(chart.UserShapes is not null, "userShapes");
            Report(chart.PlotArea.DataTable is not null, "dataTable");
            Report(chart.RoundedCorners, "roundedCorners");
            Report(chart.PlotArea.Groups.Any(static group => group.FilteredSeries.Count > 0), "filteredSeries");
            foreach (ChartAxis axis in chart.PlotArea.Axes)
            {
                Report(axis.DisplayUnits is not null, "axisDisplayUnits");
                Report(axis.TickLabelSkip is not null || axis.TickMarkSkip is not null, "axisSkip");
                Report(axis.BaseTimeUnit is not null || axis.MajorTimeUnit is not null || axis.MinorTimeUnit is not null, "axisTimeUnit");
            }

            foreach (ChartGroup group in chart.PlotArea.Groups)
            {
                switch (group)
                {
                    case BarChartGroup bars:
                        Report(bars.SeriesLines is not null, "seriesLines");
                        Report(bars.Is3D && bars.Shape is BarShape.ConeToMax or BarShape.PyramidToMax, "shape");
                        break;
                    case LineChartGroup lines:
                        Report(lines.DropLines is not null, "dropLines");
                        Report(lines.HighLowLines is not null, "highLowLines");
                        Report(lines.UpDownBars is not null, "upDownBars");
                        break;
                    case AreaChartGroup areas:
                        Report(areas.DropLines is not null, "dropLines");
                        break;
                    case StockChartGroup stock:
                        Report(stock.DropLines is not null, "dropLines");
                        break;
                    case DoughnutChartGroup ring:
                        Report(ring.HoleSize != ChartPresets.HoleSize, "holeSize");
                        break;
                    case BubbleChartGroup bubbles:
                        Report(bubbles.BubbleScale != 100 || bubbles.SizeRepresents != BubbleSizeRepresents.Area || bubbles.ShowNegativeBubbles, "bubbleScale");
                        Report(bubbles.Series.Any(static series => series.Bubble3D), "bubble3D");
                        break;
                    case SurfaceChartGroup surface:
                        Report(surface.Wireframe, "wireframe");
                        Report(!surface.Is3D, "contour");
                        break;
                    default:
                        break;
                }

                Report(group.Series.Any(static series => series.DataLabels?.LeaderLines is not null), "leaderLines");
                Report(group.Series.Any(static series => series.PictureOptions is not null), "pictureOptions");
            }

            void Report(bool isLost, string feature)
            {
                if (isLost)
                {
                    owner.Report(feature);
                }
            }
        }

        private sealed record SeriesColumns(ChartSeries Series, List<string> Domains, string Values, string Name, List<(ErrorBars Bars, string? Plus, string? Minus)> Errors);
    }
}
