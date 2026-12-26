// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>
/// Makes a chart of a chart document in a presentation (FR-ODP-270 to FR-ODP-279). The local table becomes the workbook of the chart, and the series refer to its cells.
/// </summary>
/// <remarks>
/// The document itself is kept with the frame. As long as nobody changes the chart, a save writes the document as it was, with everything that the model has no
/// place for. A chart whose class or data the model cannot hold stays a picture, which is reported as PS2318.
/// </remarks>
internal sealed class OdfChartReader
{
    private readonly OdfPartContext _part;
    private readonly Chart _chart = new();
    private readonly OdfChartNode _root;
    private readonly OdfChartNode _plot;
    private readonly OdfChartStyle _plotStyle;
    private readonly LocalTable _table;
    private readonly string _class;

    private OdfChartReader(OdfPartContext part, OdfChartNode root, OdfChartNode plot, LocalTable table)
    {
        _part = part;
        _root = root;
        _plot = plot;
        _plotStyle = plot.GetStyle();
        _table = table;
        string name = root.Get("class") ?? string.Empty;
        _class = StripPrefix(name);
    }

    /// <summary>Reads a chart document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="outer">The context of the document that it is in.</param>
    /// <param name="location">Where the frame is, or <see langword="null"/>.</param>
    /// <returns>The detached frame, or <see langword="null"/> when the frame shows the replacement picture instead (PS2318).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The chart has more cells or series than the limits allow (PS0511).</exception>
    public static ChartFrame? Read(OdfSubdocumentContent document, OdfReadContext outer, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(outer);
        ChartFrame? frame = null;
        try
        {
            frame = Parse(document, outer) is { } reader && reader.TryBuild() ? new ChartFrame(ChartFactory.GetGraphicDataUri(ChartKind.Classic), reader._chart) : null;
        }
        catch (XmlException)
        {
            // The presentation is whole; only the chart is damaged.
        }

        if (frame is null)
        {
            outer.Losses.Report(DiagnosticDescriptors.ChartClassNotMapped, location, deduplicationKey: "odf.chart:" + document.Path);
            return null;
        }

        if (document.Pack() is { } package)
        {
            frame.OdfDocument = new OleEmbeddedData(package, OleDataKind.Unknown) { ContentType = document.MediaType, Extension = document.Extension, Home = outer.Presentation };
        }

        frame.Chart.MarkLoaded();
        return frame;
    }

    private static OdfChartReader? Parse(OdfSubdocumentContent document, OdfReadContext outer)
    {
        var index = new OdfStyleIndex(outer.Scope, document.Path + "/");
        using (XmlReader? styles = document.OpenPart("styles.xml"))
        {
            if (styles is not null)
            {
                index.ReadPart(styles, OdfStyleSource.Styles);
            }
        }

        // The styles stand in front of the chart, but nothing says that they must.
        using (XmlReader? content = document.OpenPart("content.xml"))
        {
            if (content is null)
            {
                return null;
            }

            index.ReadPart(content, OdfStyleSource.Content);
        }

        var context = new OdfReadContext(outer.Presentation, outer.Scope, index, outer.Options, outer.Generator)
        {
            Losses = outer.Losses,
            ImageLookup = href => outer.ImageLookup?.Invoke(document.Path + "/" + (href.StartsWith("./", StringComparison.Ordinal) ? href[2..] : href)),
        };
        var part = new OdfPartContext(context, OdfStyleSource.Content, document.Path + "/content.xml");
        using XmlReader reader = document.OpenPart("content.xml")!;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && OdfNamespaces.IsElement(reader, OdfNamespace.Chart, "chart"))
            {
                var root = OdfChartNode.Read(reader, part);
                return root.Find("plot-area") is { } plot && root.Table is { } table ? new OdfChartReader(part, root, plot, table) : null;
            }
        }

        return null;
    }

    private static string StripPrefix(string name)
    {
        // The class is a qualified name; one of another namespace is an extension that has no type here.
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? name : name[..colon] == "chart" ? name[(colon + 1)..] : string.Empty;
    }

    private bool TryBuild()
    {
        if (!TryPlan(out List<SeriesPlan> plans))
        {
            return false;
        }

        int limit = _part.Scope.Limits.MaxChartSeries;
        if (plans.Count > limit)
        {
            _part.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxChartSeries, limit, plans.Count, _plot.Location);
        }

        bool hasDates = false;
        ChartDataEditor.Run(_chart, editor =>
        {
            Worksheet sheet = editor.Workbook.Worksheets[0];
            _table.CopyTo(sheet, _part.Scope.Cancellation);
            DataBlock? categories = FindCategories(sheet.Name);
            hasDates = categories is { } dates && FormatDates(sheet, dates);
            foreach (SeriesPlan plan in plans)
            {
                AddSeries(editor, sheet, plan, categories);
            }
        });

        // The caches are there now, and with them the number of points.
        ChartDataEditor.Run(_chart, editor =>
        {
            string sheet = editor.Workbook.Worksheets[0].Name;
            var mapper = new SeriesMapper(editor, address => Resolve(sheet, address));
            foreach (SeriesPlan plan in plans)
            {
                mapper.Map(plan.Node, plan.Series!);
            }
        });
        MapGroups();
        MapAxes(hasDates);
        MapFrame();
        return true;
    }

    // Decides all types before anything is made, so that a chart that does not work out leaves nothing behind.
    private bool TryPlan(out List<SeriesPlan> plans)
    {
        plans = [];
        List<OdfChartNode> nodes = [.. _plot.FindAll("series")];
        if (nodes.Count == 0)
        {
            return false;
        }

        if (_class == "stock")
        {
            return TryPlanStock(nodes, plans);
        }

        var groups = new List<ChartGroup>();
        bool hasPrimary = nodes.Exists(static node => !IsOnSecondary(node));
        foreach (OdfChartNode node in nodes.OrderBy(node => hasPrimary && IsOnSecondary(node)))
        {
            OdfChartStyle style = node.GetStyle();
            string own = StripPrefix(node.Get("class") ?? string.Empty);

            // Programs call the series of a ring circles.
            own = own.Length == 0 || (own == "circle" && _class == "ring") ? _class : own;
            if (ChartClassMapper.ToType(GetTraits(own, style), out bool isApproximated) is not { } type)
            {
                return false;
            }

            if (isApproximated)
            {
                Report("class", node.Location);
            }

            AxisGroup axes = hasPrimary && IsOnSecondary(node) ? AxisGroup.Secondary : AxisGroup.Primary;
            ChartGroup prototype = ChartPresets.Find(type)!.CreateGroup();
            if (ChartCombinationRules.Find(groups, prototype, axes) is not null)
            {
                return false;
            }

            if (!groups.Exists(group => group.AxisGroup == axes && ChartCombinationRules.CanJoin(group, prototype)))
            {
                // The rules look at the axes of the groups; two groups on the same axes share these.
                if (axes == AxisGroup.Secondary)
                {
                    return TryPlanCombination(nodes, plans);
                }

                groups.Add(prototype);
            }

            plans.Add(new SeriesPlan(node, type, axes) { Index = nodes.IndexOf(node) });
        }

        return true;
    }

    // A combination is tried out in a chart of its own, because the rules ask the plot area which axes a group has.
    private bool TryPlanCombination(List<OdfChartNode> nodes, List<SeriesPlan> plans)
    {
        plans.Clear();
        var trial = new Chart();
        foreach (OdfChartNode node in nodes.OrderBy(static node => IsOnSecondary(node)))
        {
            string own = StripPrefix(node.Get("class") ?? string.Empty);
            ChartType? type = ChartClassMapper.ToType(GetTraits(own.Length == 0 ? _class : own, node.GetStyle()), out _);
            AxisGroup axes = IsOnSecondary(node) ? AxisGroup.Secondary : AxisGroup.Primary;
            if (type is not { } known || ChartCombinationRules.Find([.. trial.PlotArea.GroupList], ChartPresets.Find(known)!.CreateGroup(), axes) is not null)
            {
                return false;
            }

            // A group without a series would be a hole in the plot area for the next one.
            ChartGroup group = ChartGroupMover.FindOrCreate(trial, known, axes);
            group.SeriesList.AttachLast(new ChartSeries(plans.Count, plans.Count));
            plans.Add(new SeriesPlan(node, known, axes) { Index = nodes.IndexOf(node) });
        }

        return true;
    }

    // The series are open, low, high and close, with bars for the volume before them; without open they are low, high and close.
    private static bool TryPlanStock(List<OdfChartNode> nodes, List<SeriesPlan> plans)
    {
        bool hasVolume = StripPrefix(nodes[0].Get("class") ?? string.Empty) == "bar" || nodes.Count == 5;
        List<OdfChartNode> prices = hasVolume ? nodes[1..] : nodes;
        if (prices.Exists(static node => StripPrefix(node.Get("class") ?? string.Empty) is not ("" or "stock" or "line"))
            || ChartClassMapper.ToStockType(prices.Count, hasVolume: false) is not { } type)
        {
            return false;
        }

        if (hasVolume)
        {
            plans.Add(new SeriesPlan(nodes[0], ChartType.ClusteredColumn, AxisGroup.Primary));
        }

        int[] order = prices.Count == 4 ? [0, 2, 1, 3] : [1, 0, 2];
        AxisGroup axes = hasVolume ? AxisGroup.Secondary : AxisGroup.Primary;
        foreach (int index in order)
        {
            plans.Add(new SeriesPlan(prices[index], type, axes) { IsClose = index == prices.Count - 1 });
        }

        for (int index = 0; index < plans.Count; index++)
        {
            plans[index].Index = index;
        }

        return true;
    }

    private static bool IsOnSecondary(OdfChartNode node)
    {
        return node.Get("attached-axis")?.StartsWith("secondary", StringComparison.Ordinal) == true;
    }

    private ChartClassTraits GetTraits(string name, OdfChartStyle style)
    {
        // Lines over bars are not stacked with them.
        bool isOwn = name == _class || _class is not "bar" || name is not "line";
        string? symbols = style.Get("symbol-type") ?? _plotStyle.Get("symbol-type");
        string? stroke = style.GetGraphic(OdfNamespace.Draw, "stroke");
        bool? lines = style.GetFlag("lines") ?? _plotStyle.GetFlag("lines");

        // LibreOffice leaves chart:lines out of scatter charts and hides the line of the series.
        lines = stroke == "none" ? false : lines ?? (stroke is not null || style.GetGraphic(OdfNamespace.Svg, "stroke-color") is not null ? true : null);
        return new ChartClassTraits(name)
        {
            IsVertical = _plotStyle.GetFlag("vertical") == true,
            IsStacked = isOwn && _plotStyle.GetFlag("stacked") == true,
            IsPercentage = isOwn && _plotStyle.GetFlag("percentage") == true,
            Is3D = _plotStyle.GetFlag("three-dimensional") == true,
            IsDeep = _plotStyle.GetFlag("deep") == true,
            Solid = _plotStyle.Get("solid-type"),
            HasSymbols = symbols is null ? null : symbols != "none",
            HasLines = lines,
            Interpolation = style.Get("interpolation") ?? _plotStyle.Get("interpolation"),
        };
    }

    private void AddSeries(ChartDataEditor editor, Worksheet sheet, SeriesPlan plan, DataBlock? categories)
    {
        ChartGroup group = ChartGroupMover.FindOrCreate(_chart, plan.Type, plan.Axes);
        bool isXy = group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;
        var series = new ChartSeries(plan.Index, plan.Index, isXy);
        group.SeriesList.AttachLast(series);
        ChartPresets.ApplyTo(series, ChartPresets.Find(plan.Type)!, plan.IsClose);
        plan.Series = series;

        OdfChartNode node = plan.Node;
        List<OdfChartNode> domains = [.. node.FindAll("domain")];
        DataBlock? values = Resolve(sheet.Name, node.Get("values-cell-range-address"));
        DataBlock? name = Resolve(sheet.Name, node.Get("label-cell-address"));
        if (values is null && _table.RowCount > 0)
        {
            // The addresses are of a table that is not here; the columns of the local table are in the order of the series.
            (values, name) = Guess(sheet.Name, node, domains.Count, name);
            Report("dataAddress", node.Location);
        }

        if (name is { } label)
        {
            editor.Refer(series.Name, label);
        }

        if (isXy)
        {
            // The last domain has the X values; a bubble chart has the Y values before them, and its values are the sizes.
            bool isBubble = group.Kind == ChartGroupKind.Bubble;
            DataBlock? y = isBubble ? ResolveDomain(sheet.Name, domains, 0) : values;
            DataBlock? x = ResolveDomain(sheet.Name, domains, isBubble ? 1 : 0) ?? ShareDomain(sheet.Name, isBubble ? 1 : 0) ?? categories;
            if (x is { } horizontal)
            {
                editor.Refer(series.XValues, horizontal);
            }

            if (y is { } vertical)
            {
                editor.Refer(ChartDataLayout.GetOrCreateMain(series), vertical);
            }

            if (isBubble && values is { } sizes)
            {
                editor.Refer(series.GetOrCreateDimension(ChartDimension.BubbleSizes), sizes);
            }
        }
        else
        {
            if (categories is { } shared)
            {
                editor.Refer(series.Categories, shared);
            }

            if (values is { } own)
            {
                editor.Refer(ChartDataLayout.GetOrCreateMain(series), own);
            }
        }

        OdfChartStyle style = node.GetStyle();
        if (group is LineChartGroup { Is3D: false })
        {
            series.Smooth = ChartClassMapper.IsSmooth(style.Get("interpolation") ?? _plotStyle.Get("interpolation"));
        }

        if (values is { } block && FindValueFormat(style, plan.Axes) is { } code and not NumberStyleConverter.General)
        {
            Format(sheet, block, code);
        }
    }

    // The format of the series is that of its values, unless its labels do not take theirs from the values; then the axis may still do so.
    private string? FindValueFormat(OdfChartStyle style, AxisGroup axes)
    {
        bool hasLabels = style.Get("data-label-number") is not (null or "none");
        if (!hasLabels || style.GetFlag("link-data-style-to-source") != false)
        {
            return style.GetNumberFormat();
        }

        return FindAxisStyle(axes) is { } axis && axis.GetFlag("link-data-style-to-source") == true ? axis.GetNumberFormat() : null;
    }

    private static void Format(Worksheet sheet, DataBlock block, string code)
    {
        for (int row = block.FirstRow; row <= block.LastRow; row++)
        {
            for (int column = block.FirstColumn; column <= block.LastColumn; column++)
            {
                if (sheet[row, column].Value.Kind == CellValueKind.Number)
                {
                    sheet[row, column].SetNumberFormat(code);
                }
            }
        }
    }

    private DataBlock? ResolveDomain(string sheet, List<OdfChartNode> domains, int index)
    {
        return index < domains.Count ? Resolve(sheet, domains[index].Get(OdfNamespace.Table, "cell-range-address")) : null;
    }

    // A series without a domain of its own has that of the first one.
    private DataBlock? ShareDomain(string sheet, int index)
    {
        foreach (OdfChartNode node in _plot.FindAll("series"))
        {
            List<OdfChartNode> domains = [.. node.FindAll("domain")];
            if (domains.Count > 0)
            {
                return ResolveDomain(sheet, domains, index);
            }
        }

        return null;
    }

    private DataBlock? Resolve(string sheet, string? address)
    {
        return LocalRange.ParseList(address) is { } ranges && _table.Contains(ranges[0]) && ranges[0].FirstRow < Math.Max(_table.RowCount, 1)
            ? _table.ToBlock(sheet, ranges[0] with { LastRow = Math.Min(ranges[0].LastRow, Math.Max(_table.RowCount - 1, ranges[0].FirstRow)) })
            : null;
    }

    private (DataBlock? Values, DataBlock? Name) Guess(string sheet, OdfChartNode wanted, int domains, DataBlock? name)
    {
        int column = Math.Max(_table.HeaderColumns, 1);
        foreach (OdfChartNode node in _plot.FindAll("series"))
        {
            int own = node.FindAll("domain").Count();
            if (ReferenceEquals(node, wanted))
            {
                break;
            }

            column += own + 1;
        }

        column += domains;
        int header = Math.Max(_table.HeaderRows, 1);
        if (column >= _table.ColumnCount || header >= _table.RowCount)
        {
            return (null, name);
        }

        return (_table.ToBlock(sheet, new LocalRange(null, header, column, _table.RowCount - 1, column)), name ?? _table.ToBlock(sheet, new LocalRange(null, header - 1, column, header - 1, column)));
    }

    private DataBlock? FindCategories(string sheet)
    {
        foreach (OdfChartNode axis in _plot.FindAll("axis"))
        {
            if (axis.Get("dimension") == "x" && axis.Find("categories") is { } categories)
            {
                string? address = categories.Get(OdfNamespace.Table, "cell-range-address");
                if (Resolve(sheet, address) is { } block)
                {
                    return block;
                }

                if (address is not null)
                {
                    Report("dataAddress", categories.Location);
                }

                break;
            }
        }

        // The header column of the table has the categories, also when no axis names them.
        int first = Math.Max(_table.HeaderRows, 0);
        return _table.HeaderColumns > 0 && _table.RowCount > first && HasValue(first)
            ? _table.ToBlock(sheet, new LocalRange(null, first, 0, _table.RowCount - 1, _table.HeaderColumns - 1))
            : null;

        bool HasValue(int from)
        {
            return Enumerable.Range(from, _table.RowCount - from).Any(row => _table[row, 0].Kind != LocalCellKind.Empty);
        }
    }

    // Categories are dates when the table says so, or when they are numbers that the axis shows as dates.
    private bool FormatDates(Worksheet sheet, DataBlock block)
    {
        if (block.FirstColumn != block.LastColumn || block.FirstColumn != 0)
        {
            return false;
        }

        bool hasDate = false;
        bool hasNumber = false;
        for (int row = block.FirstRow; row <= block.LastRow; row++)
        {
            LocalCellKind kind = _table[row, 0].Kind;
            if (kind is not (LocalCellKind.Date or LocalCellKind.Number or LocalCellKind.Empty))
            {
                return false;
            }

            hasDate |= kind == LocalCellKind.Date;
            hasNumber |= kind == LocalCellKind.Number;
        }

        if (_plot.FindAll("axis").FirstOrDefault(static axis => axis.Get("dimension") == "x")?.GetStyle().GetNumberFormat() is not { } code || code == NumberStyleConverter.General)
        {
            return hasDate && !hasNumber;
        }

        Format(sheet, block, code);
        return (hasDate || hasNumber) && NumberFormatCode.Parse(code).IsDateTime;
    }

    private void MapGroups()
    {
        foreach (ChartGroup group in _chart.PlotArea.GroupList)
        {
            // The width of the gaps is a property of the value axis.
            OdfChartStyle? axis = FindAxisStyle(group.AxisGroup);
            switch (group)
            {
                case BarChartGroup bars:
                    bars.GapWidth = Math.Clamp(axis?.GetInteger("gap-width") ?? _plotStyle.GetInteger("gap-width") ?? 100, 0, 500);
                    if (!bars.Is3D)
                    {
                        int overlap = axis?.GetInteger("overlap") ?? _plotStyle.GetInteger("overlap") ?? (bars.Grouping == BarGrouping.Clustered ? 0 : 100);
                        bars.Overlap = Math.Clamp(overlap, -100, 100);
                    }

                    break;
                case LineChartGroup { Is3D: true } ribbons:
                    // No type of chart stands for stacked ribbons, but a group can have them.
                    ribbons.Grouping = _plotStyle.GetFlag("percentage") == true ? LineGrouping.PercentStacked : _plotStyle.GetFlag("stacked") == true ? LineGrouping.Stacked : LineGrouping.Standard;
                    break;
                case PieChartGroup { Is3D: false } pie:
                    pie.FirstSliceAngle = GetFirstSliceAngle();
                    break;
                case DoughnutChartGroup ring:
                    ring.FirstSliceAngle = GetFirstSliceAngle();
                    break;
                case StockChartGroup stock:
                    MapStock(stock);
                    break;
                default:
                    break;
            }
        }
    }

    // ODF counts from the right against the clock; the model from the top with it.
    private int GetFirstSliceAngle()
    {
        double offset = _plotStyle.GetDegrees(OdfNamespace.Chart, "angle-offset") ?? 90;
        if (_plot.FindAll("axis").FirstOrDefault(static axis => axis.Get("dimension") == "y")?.GetStyle().GetFlag("reverse-direction") != true && _chart.Series.Any(static series => series.PointCount > 1))
        {
            // The slices follow each other against the clock, which the model cannot do.
            Report("pieDirection", _plot.Location);
        }

        return ((450 - (int)Math.Round(offset)) % 360 + 360) % 360;
    }

    private void MapStock(StockChartGroup stock)
    {
        if (stock.UpDownBars is not null && _plotStyle.GetFlag("japanese-candle-stick") == false)
        {
            stock.HideUpDownBars();
        }

        if (stock.UpDownBars is { } bars)
        {
            if (_plot.Find("stock-gain-marker") is { } gain)
            {
                ChartFormattingMapper.ApplyArea(gain.GetStyle(), bars.UpBars);
            }

            if (_plot.Find("stock-loss-marker") is { } loss)
            {
                ChartFormattingMapper.ApplyArea(loss.GetStyle(), bars.DownBars);
            }
        }

        if (stock.HighLowLines is { } lines && _plot.Find("stock-range-line") is { } range)
        {
            ChartFormattingMapper.ApplyLine(range.GetStyle(), lines.Format);
        }
    }

    private OdfChartStyle? FindAxisStyle(AxisGroup group)
    {
        OdfChartNode? axis = _plot.FindAll("axis").FirstOrDefault(node => node.Get("dimension") == "y" && node.Get("name")?.StartsWith("secondary", StringComparison.Ordinal) == true == (group == AxisGroup.Secondary));
        return axis?.GetStyle();
    }

    private void MapAxes(bool hasDates)
    {
        PlotArea plotArea = _chart.PlotArea;
        var mapped = new HashSet<ChartAxis>(ReferenceEqualityComparer.Instance);
        foreach (ChartAxis axis in plotArea.AxisList)
        {
            // The axes were made as those of a new chart, which has no tick marks; a document that does not name them means the default of the model.
            axis.MajorTickMark = TickMark.Cross;
            axis.MinorTickMark = TickMark.Cross;
        }

        foreach (OdfChartNode node in _plot.FindAll("axis"))
        {
            if (AxisMapper.Find(node, plotArea) is { } axis && mapped.Add(axis))
            {
                AxisMapper.Map(node, axis, hasDates);
                MapDirection(node, axis);
            }
        }

        // An axis that the document does not have is not shown.
        foreach (ChartAxis axis in plotArea.AxisList)
        {
            if (!mapped.Contains(axis))
            {
                axis.IsDeleted = true;
                axis.SetGridlines(major: false, minor: false);
            }
        }
    }

    // Where the categories begin, and which way round they go, depends on the groups of the axis.
    private void MapDirection(OdfChartNode node, ChartAxis axis)
    {
        if (axis.Role is not (AxisRole.PrimaryCategory or AxisRole.SecondaryCategory))
        {
            return;
        }

        List<ChartGroup> groups = [.. _chart.PlotArea.GroupList.Where(group => group.Axes.Contains(axis))];
        if (groups.Exists(static group => group is RadarChartGroup))
        {
            // The categories of a radar run against the clock, unless the axis is reversed; those of the model run with it.
            bool isReversed = axis.Scaling.Orientation == AxisOrientation.MaxMin;
            axis.Scaling = axis.Scaling with { Orientation = isReversed ? AxisOrientation.MinMax : AxisOrientation.MaxMin };
            if (!isReversed)
            {
                Report("axisDirection", node.Location);
            }
        }
        else if (groups.TrueForAll(static group => group is LineChartGroup or AreaChartGroup) && axis.CrossAxis is { } values)
        {
            // Lines and areas begin at the value axis, unless the marks stand half a category from it.
            values.CrossBetween = node.GetStyle().GetNumber("major-origin") is > 0 ? CrossBetween.Between : CrossBetween.MidpointOfCategory;
        }
    }

    private void MapFrame()
    {
        OdfChartStyle style = _root.GetStyle();
        ChartFormattingMapper.ApplyArea(style, _chart.Format);
        style.ApplyText(_chart.TextFormat);

        // The area of an ODF chart has square corners.
        _chart.RoundedCorners = false;
        Size2D? size = _root.GetLength(OdfNamespace.Svg, "width") is { } width && _root.GetLength(OdfNamespace.Svg, "height") is { } height && width > Length.Zero && height > Length.Zero
            ? new Size2D(width, height)
            : null;

        OdfChartNode? title = _root.Find("title");
        TextBody? text = title?.TakeText();
        if (_root.Find("subtitle") is { } subtitle && subtitle.TakeText() is { } second)
        {
            Report("subtitle", subtitle.Location);
            if (text is null)
            {
                (title, text) = (subtitle, second);
            }
            else
            {
                foreach (Paragraph paragraph in second.Paragraphs)
                {
                    _ = text.AddParagraph(paragraph.Clone());
                }
            }
        }

        if (title is not null && text is not null)
        {
            ChartLayoutMapper.MapTitle(title, text, _chart.SetTitle(string.Empty), size);
        }
        else
        {
            _chart.RemoveTitle();
        }

        if (_root.Find("footer") is { } footer && footer.TakeText() is not null)
        {
            Report("footer", footer.Location);
        }

        if (_root.Find("legend") is { } legend && legend.Get("legend-position") != "none")
        {
            ChartLayoutMapper.MapLegend(legend, _chart, size);
        }
        else
        {
            _chart.HideLegend();
        }

        ChartLayoutMapper.MapPlotArea(_plot, _chart, size);
        if (_chart.PlotArea.GroupList.Any(static group => group is PieChartGroup { Is3D: true }))
        {
            // The turn of a 3D pie is where its first slice starts.
            _chart.View3D.RotationY = GetFirstSliceAngle();
        }
    }

    private void Report(string feature, DiagnosticLocation? location)
    {
        _part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, location, deduplicationKey: "odf.chart." + feature);
    }

    private sealed class SeriesPlan(OdfChartNode node, ChartType type, AxisGroup axes)
    {
        public OdfChartNode Node { get; } = node;

        public ChartType Type { get; } = type;

        public AxisGroup Axes { get; } = axes;

        public int Index { get; set; }

        public bool IsClose { get; init; }

        public ChartSeries? Series { get; set; }
    }
}
