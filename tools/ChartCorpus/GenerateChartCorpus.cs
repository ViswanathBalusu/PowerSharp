#!/usr/bin/env dotnet
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// Makes the decks of the visual corpus of charts (T17.27.01, T17.27.04, T17.27.05) and the list of their slides:
//   dotnet run tools/ChartCorpus/GenerateChartCorpus.cs -- <folder> <manifest.json>
// Then tools/ChartCorpus/Export-ChartCorpus.ps1 opens the decks in PowerPoint, saves them, exports a picture of each slide and reads the boxes of its object model.
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:property ImplicitUsings=enable
#:project ../../src/PowerSharp/PowerSharp.csproj
using System.Globalization;
using System.Text.Json;
using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

string folder = args[0];
List<Entry> entries = [];
ChartType[] types = [.. Enum.GetValues<ChartType>().Where(static type => type != ChartType.Unknown)];

Write("charts-default", types.Select(static type => new Page(type, "default", static _ => { })));
Write("charts-labels", types.Select(static type => new Page(type, "labels", Labels)));
Write("charts-axes", types.Select(static type => new Page(type, "axes", Axes)));
Write("charts-title-legend", TitleLegend());
Write("charts-view3d", View3DGrid());

await using (FileStream file = File.Create(args[1]))
{
    await JsonSerializer.SerializeAsync(file, new
    {
        license = "MIT",
        author = "PowerSharp team",
        generator = "tools/ChartCorpus/GenerateChartCorpus.cs",
        slides = entries,
    }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, NewLine = "\n" });
}

void Write(string deck, IEnumerable<Page> pages)
{
    using var presentation = Presentation.Create();
    SlideLayout blank = presentation.Masters[0].Layouts.First(static layout => layout.Name!.Contains("Blank", StringComparison.OrdinalIgnoreCase));
    int number = 0;
    foreach (Page page in pages)
    {
        Slide slide = presentation.Slides.Add(blank);
        var bounds = new Rect2D(Length.FromPoints(60), Length.FromPoints(30), Length.FromPoints(840), Length.FromPoints(480));
        Chart chart = page.Type == ChartType.Combination
            ? AddCombination(slide, bounds, page.Variant)
            : slide.Shapes.Shapes.AddChart(page.Type, bounds, page.Data ?? (page.Variant is "labels" or "axes" ? Data(page.Type) : null)).Chart;
        page.Change(chart);
        string kind = page.Type == ChartType.Combination ? "Combination" : chart.Kind == ChartKind.Extended ? "Extended" : chart.Series[0].Group.Kind.ToString();
        entries.Add(new Entry(deck, ++number, page.Type.ToString(), kind, page.Variant));
    }

    using FileStream file = File.Create(Path.Combine(folder, deck + ".pptx"));
    presentation.Save(file, DocumentFormat.Pptx);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{deck}: {number} slides"));
}

static Chart AddCombination(Slide slide, Rect2D bounds, string variant)
{
    Chart chart = slide.Shapes.Shapes.AddChart(variant == "axes" ? ChartType.StackedColumn : ChartType.ClusteredColumn, bounds, Data(ChartType.ClusteredColumn)).Chart;
    chart.Series[1].SetType(variant == "labels" ? ChartType.Area : ChartType.LineWithMarkers);
    chart.Series[2].SetType(ChartType.LineWithMarkers, variant == "default" ? AxisGroup.Primary : AxisGroup.Secondary);
    return chart;
}

// Other values than those of the samples: more points, negative ones and a wider range.
static NewChartData? Data(ChartType type)
{
    string name = type.ToString();
    string[] months = ["January", "February", "March", "April", "May", "June", "July"];
    bool isWhole = name.Contains("Pie", StringComparison.Ordinal) || name.Contains("Doughnut", StringComparison.Ordinal);
    if (isWhole)
    {
        return new NewChartData(["North", "South", "East", "West", "Center", "Islands"], [new NewChartSeries("Share", [310, 220, 180, 90, 60, 25])]);
    }

    if (name.StartsWith("Scatter", StringComparison.Ordinal))
    {
        return new NewChartData([new NewChartSeries("First", [12, 18, 9, 27, 31, 22]), new NewChartSeries("Second", [5, 7, 15, 11, 19, 26])]) { XValues = [1, 2.5, 4, 6, 7.5, 9] };
    }

    if (name.StartsWith("Bubble", StringComparison.Ordinal))
    {
        return new NewChartData([new NewChartSeries("Projects", [12, 18, 9, 27], [4, 9, 2, 6])]) { XValues = [1, 3, 5, 7] };
    }

    // The samples of stock charts and of the extended types already have the structure that those need.
    if (name.EndsWith("Close", StringComparison.Ordinal) || type is >= ChartType.Treemap and <= ChartType.RegionMap)
    {
        return null;
    }

    bool canBeNegative = !name.Contains("Stacked", StringComparison.Ordinal) && !name.Contains("Radar", StringComparison.Ordinal) && !name.Contains("Area", StringComparison.Ordinal);
    return new NewChartData(months,
    [
        new NewChartSeries("Revenue", [120, 135, 98, 160, 172, 149, 181]),
        new NewChartSeries("Costs", [80, 92, 85, 101, 96, 110, 104]),
        new NewChartSeries("Margin", canBeNegative ? [40, 43, -13, 59, 76, -21, 77] : [40, 43, 13, 59, 76, 39, 77]),
    ]);
}

static bool Is3D(ChartType type)
{
    string name = type.ToString();
    return name.EndsWith("3D", StringComparison.Ordinal) || name.Contains("Cylinder", StringComparison.Ordinal) || name.Contains("Cone", StringComparison.Ordinal) || name.Contains("Pyramid", StringComparison.Ordinal);
}

static bool IsExtended(Chart chart)
{
    return chart.Type is >= ChartType.Treemap and <= ChartType.RegionMap;
}

// A title, the legend at the right, the values beside the points, another style.
static void Labels(Chart chart)
{
    _ = chart.SetTitle("Results by month");
    if (IsExtended(chart))
    {
        return;
    }

    chart.ApplyStyle(new ChartStyle(10));
    _ = chart.ShowLegend(LegendPosition.Right);
    if (!chart.Type.ToString().Contains("Contour", StringComparison.Ordinal) && !chart.Type.ToString().Contains("Surface", StringComparison.Ordinal))
    {
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
    }
}

// No title, the legend at the top, titles and minor gridlines of the axes, a number format, another 3D view.
static void Axes(Chart chart)
{
    chart.RemoveTitle();
    if (IsExtended(chart))
    {
        chart.HideLegend();
        return;
    }

    _ = chart.ShowLegend(LegendPosition.Top);
    if (chart.PlotArea.GetAxis(AxisRole.PrimaryCategory) is { } category && !chart.Type.ToString().Contains("Radar", StringComparison.Ordinal))
    {
        _ = category.SetTitle("Period");
    }

    if (chart.PlotArea.GetAxis(AxisRole.PrimaryValue) is { } value)
    {
        value.NumberFormat = new AxisNumberFormat("#,##0.0", false);
        if (!chart.Type.ToString().Contains("Radar", StringComparison.Ordinal))
        {
            _ = value.SetTitle("Amount");
            value.SetGridlines(major: true, minor: true);
        }
    }

    if (Is3D(chart.Type) && chart.Type != ChartType.BubbleWith3D)
    {
        bool isPie = chart.Type.ToString().Contains("Pie", StringComparison.Ordinal);
        (chart.View3D.RotationX, chart.View3D.RotationY) = isPie ? (45, 60) : (25, 35);
        if (!isPie)
        {
            (chart.View3D.RightAngleAxes, chart.View3D.Perspective) = (false, 30);
        }
    }
}

// T17.27.04: titles, legends and manual layouts, with the fills that tell the boxes apart in a picture.
static IEnumerable<Page> TitleLegend()
{
    var one = new NewChartData(["A", "B", "C", "D"], [new NewChartSeries("Only series", [4, 7, 5, 9])]);
    yield return Of("title-automatic", static chart => chart.ShowAutomaticTitle(), one);
    yield return Of("title-automatic-several", static chart => chart.ShowAutomaticTitle());
    yield return Of("title-deleted", static chart => chart.RemoveTitle(), one);
    yield return Of("title-text", static chart => chart.SetTitle("A title of its own"));
    yield return Of("title-long", static chart => chart.SetTitle("A title that is so long that it does not fit into one line above the plot area of this chart and therefore has to be broken into several lines"));
    yield return Of("title-overlay", static chart => chart.SetTitle("Over the plot area").Overlay = true);
    foreach (LegendPosition position in new[] { LegendPosition.Right, LegendPosition.Left, LegendPosition.Top, LegendPosition.Bottom, LegendPosition.TopRight })
    {
        yield return Of("legend-" + position, chart => chart.ShowLegend(position));
        yield return Of("legend-" + position + "-overlay", chart => chart.ShowLegend(position).Overlay = true);
    }

    foreach (LayoutTarget target in new[] { LayoutTarget.Inner, LayoutTarget.Outer })
    {
        yield return Of("plot-" + target + "-factor", chart => chart.PlotArea.Layout = new ManualLayout(target, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.2, 0.25, 0.5, 0.45));
        yield return Of("plot-" + target + "-edge", chart => chart.PlotArea.Layout = new ManualLayout(target, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Edge, 0.2, 0.25, 0.8, 0.75));
    }

    yield return Of("title-moved", static chart => chart.SetTitle("Moved").Layout = new ManualLayout(XMode: LayoutMode.Edge, YMode: LayoutMode.Edge, X: 0.05, Y: 0.8));
    yield return Of("title-shifted", static chart => chart.SetTitle("Shifted").Layout = new ManualLayout(X: 0.1, Y: 0.05));
    yield return Of("legend-moved", static chart => chart.ShowLegend().Layout = new ManualLayout(XMode: LayoutMode.Edge, YMode: LayoutMode.Edge, X: 0.6, Y: 0.1, Width: 0.3, Height: 0.2));

    static Page Of(string variant, Action<Chart> change, NewChartData? data = null)
    {
        return new Page(ChartType.ClusteredColumn, variant, chart =>
        {
            chart.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xF2, 0xF2, 0xF2));
            chart.PlotArea.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xDD, 0xEE, 0xFF));
            if (!variant.StartsWith("legend", StringComparison.Ordinal))
            {
                chart.HideLegend();
            }

            change(chart);
        }) { Data = data };
    }
}

// T17.27.05: twelve views, with column charts of the six shapes, pies and surfaces.
static IEnumerable<Page> View3DGrid()
{
    (int X, int Y, bool RightAngle, int Perspective)[] views =
    [
        (0, 0, true, 30), (15, 20, true, 30), (30, 45, true, 30), (45, 70, true, 30),
        (0, 0, false, 0), (15, 20, false, 0), (30, 45, false, 30), (45, 135, false, 30),
        (15, 200, false, 60), (60, 290, false, 60), (75, 340, false, 100), (90, 20, false, 30),
    ];
    BarShape[] shapes = Enum.GetValues<BarShape>();
    for (int i = 0; i < views.Length; i++)
    {
        (int x, int y, bool rightAngle, int perspective) = views[i];
        BarShape shape = shapes[i % shapes.Length];
        string view = string.Create(CultureInfo.InvariantCulture, $"x{x}-y{y}-{(rightAngle ? "right" : "p" + perspective)}");
        yield return new Page(ChartType.Column3D, $"{view}-{shape}", chart =>
        {
            Turn(chart);
            ((BarChartGroup)chart.PlotArea.Groups[0]).Shape = shape;
        });
        yield return new Page(ChartType.Surface3D, view, Turn);

        // A pie has no right angles, and at least 10 degrees of elevation.
        yield return new Page(ChartType.Pie3D, view, chart => (chart.View3D.RotationX, chart.View3D.RotationY) = (Math.Max(10, x), y));

        void Turn(Chart chart)
        {
            chart.RemoveTitle();
            (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.RightAngleAxes) = (x, y, rightAngle);
            if (!rightAngle)
            {
                chart.View3D.Perspective = perspective;
            }
        }
    }
}

/// <summary>A slide with a chart.</summary>
internal sealed record Page(ChartType Type, string Variant, Action<Chart> Change)
{
    /// <summary>Gets data of its own.</summary>
    public NewChartData? Data { get; init; }
}

/// <summary>A slide in the manifest.</summary>
internal sealed record Entry(string Deck, int Slide, string Type, string Kind, string Variant);
