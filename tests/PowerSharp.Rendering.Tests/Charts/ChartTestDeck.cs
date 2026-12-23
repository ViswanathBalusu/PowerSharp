// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Shapes;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>
/// Charts that are built in code, with a font like that of <see cref="FitTestDeck"/>: a character is half as wide as the font size and a line 1.2 times as high,
/// so with the 10 points of chart text 5 and 12 points. The charts are at (100, 50) of the slide.
/// </summary>
internal sealed class ChartTestDeck : IDisposable
{
    public const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    private readonly FitTestDeck _deck = new(ascent: 1000);

    public Presentation Presentation => _deck.Presentation;

    public Slide Slide => _deck.Slide;

    public PowerSharp.Text.Fonts.IFontProvider Fonts => _deck.Fonts;

    public RecordingDiagnosticsSink Sink { get; } = new();

    public Chart AddChart(double width = 500, double height = 300, ChartKind kind = ChartKind.Classic)
    {
        ChartFrame frame = NewFrame(width, height, kind);
        Slide.Shapes.Shapes.Add(frame);
        return frame.Chart;
    }

    public static ChartFrame NewFrame(double width = 500, double height = 300, ChartKind kind = ChartKind.Classic)
    {
        Primitives.Geometry.Rect2D box = FitTestDeck.Bounds(100, 50, width, height);
        var frame = new ChartFrame(ChartUri, new Chart(kind)) { DeclaredTransform = new DeclaredTransform(box.Location, box.Size, null, null, null) };
        frame.Chart.AutoTitleDeleted = true;
        return frame;
    }

    /// <summary>Adds a chart with a group of columns, whose points are 1, 2, 3 and so on, and its axes.</summary>
    public Chart AddColumns(int series = 1, int points = 3, double width = 500, double height = 300)
    {
        Chart chart = AddChart(width, height);
        FillColumns(chart, series, points);
        return chart;
    }

    public static void FillColumns(Chart chart, int series = 1, int points = 3)
    {
        BarChartGroup group = AddGroup(chart, new BarChartGroup(is3D: false), 1, 2);
        AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        for (int i = 0; i < series; i++)
        {
            AddSeries(group, i, "S" + (i + 1), [.. Enumerable.Range(1, points).Select(static value => (double?)value)]);
        }
    }

    public static T AddGroup<T>(Chart chart, T group, params uint[] axes)
        where T : ChartGroup
    {
        chart.PlotArea.GroupList.AttachLast(group);
        group.AxisIds = [.. axes];

        // Else a chart with one series has a legend entry for each point.
        if (group.Kind is not (ChartGroupKind.Pie or ChartGroupKind.Pie3D or ChartGroupKind.Doughnut or ChartGroupKind.OfPie))
        {
            group.VaryColors = false;
        }

        return group;
    }

    public static ChartAxis AddAxis(Chart chart, uint id, AxisKind kind, uint crossAxis, AxisPosition position)
    {
        var axis = new ChartAxis(id, kind) { CrossAxisId = crossAxis, Position = position };
        chart.PlotArea.AxisList.AttachLast(axis);
        return axis;
    }

    /// <summary>Adds a series; <see langword="null"/> is a blank, and the categories are C1, C2 and so on.</summary>
    public static ChartSeries AddSeries(ChartGroup group, int index, string? name, params double?[] values)
    {
        var series = new ChartSeries(index, index, group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble);
        if (name is not null)
        {
            series.Name.SetLiteral(name);
        }

        series.Values.SetContent(Numbers(values));
        series.Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$A$9", values.Length, [.. Enumerable.Range(1, values.Length).Select(static i => "C" + i)]));
        group.SeriesList.AttachLast(series);
        return series;
    }

    public static ChartValueContent Numbers(params double?[] values)
    {
        var store = new NumericValueStore();
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] is { } value)
            {
                _ = store.TryAdd(i, value);
            }
        }

        return ChartValueContent.OfNumbers("Sheet1!$B$2:$B$9", "General", values.Length, store);
    }

    public ChartTextMeasurer NewMeasurer(Chart chart)
    {
        return ChartTextMeasurer.Create(_deck.Fonts, chart.Frame);
    }

    /// <summary>Gets the public layout with the fonts of the deck.</summary>
    public ChartLayout GetLayout(Chart chart, ChartLayoutOptions? options = null)
    {
        return ChartLayoutCache.Get(chart.Frame, options ?? ChartLayoutOptions.Default, _deck.Fonts);
    }

    /// <summary>Gets a plain style with the 10 points of chart text.</summary>
    public static ChartTextStyle Style(double size = 10)
    {
        return new ChartTextStyle(size, false, Solid(0), []);
    }

    public ChartFrameLayout LayOut(Chart chart, ChartRenderParameters? parameters = null)
    {
        return LayOut(chart, ChartRenderInputBuilder.Build(chart), parameters);
    }

    public ChartFrameLayout LayOut(Chart chart, ChartRenderInput input, ChartRenderParameters? parameters = null)
    {
        Primitives.Geometry.SizeF size = new((float)chart.Frame.DeclaredTransform!.Extent!.Value.Width.ToPoints(), (float)chart.Frame.DeclaredTransform.Extent.Value.Height.ToPoints());
        return ChartLayoutEngine.Layout(input, size.Width, size.Height, NewMeasurer(chart), (parameters ?? ChartRenderParameters.Default).For(input));
    }

    public ScenePage Build(RenderOptions? options = null)
    {
        return Build(Rendering.Scene.SceneComponents.Default.Chart!, options);
    }

    /// <summary>Draws the slide with another part for charts.</summary>
    public ScenePage Build(Rendering.Scene.IElementPart part, RenderOptions? options = null, CancellationToken ct = default)
    {
        var builder = new Rendering.Scene.SceneBuilder(Rendering.Scene.SceneComponents.Default with { Chart = part });
        using var session = RenderSession.Create(Presentation, (options ?? new RenderOptions()) with { Diagnostics = Sink }, _deck.Fonts, builder);
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0], ct);
    }

    /// <summary>Draws the slide with fake chart kinds: <paramref name="change"/> gets the input that was read from the model.</summary>
    public ScenePage Build(Chart chart, Func<ChartRenderInput, ChartRenderInput> change, RenderOptions? options = null)
    {
        return Draw(chart, scene =>
        {
            ChartRenderInput input = change(ChartRenderInputBuilder.Build(chart));
            ChartFrameLayout layout = ChartLayoutEngine.Layout(input, scene.Element.Size.Width, scene.Element.Size.Height, scene.Text, ChartRenderParameters.Default);
            ChartSceneEmitter.Emit(new ChartScene(scene.Element, scene.ToPage, input, layout, scene.Text, ChartRenderParameters.Default));
        }, options);
    }

    /// <summary>Draws the slide with a drawing of its own in place of charts.</summary>
    public ScenePage Draw(Chart chart, Action<(Rendering.Scene.ElementContext Element, System.Numerics.Matrix3x2 ToPage, ChartTextMeasurer Text)> draw, RenderOptions? options = null)
    {
        return Build(new Part(element => draw((element, System.Numerics.Matrix3x2.CreateTranslation(ChartRenderer.GetCorner(element)), ChartTextMeasurer.Create(element.Page, chart.Frame)))), options);
    }

    /// <summary>Gets the texts of the page in drawing order.</summary>
    public static string[] Texts(ScenePage page)
    {
        var texts = new List<string>();
        foreach (Command command in page.DisplayList.Commands)
        {
            if (command.Opcode == Opcode.DrawGlyphRun)
            {
                texts.Add(((Graphics.Text.GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).SourceText);
            }
        }

        return [.. texts];
    }

    /// <summary>Compares items, joined with bars.</summary>
    public static void AssertItems<T>(string expected, IEnumerable<T> actual)
    {
        Assert.AreEqual(expected, string.Join('|', actual));
    }

    public static Fill Solid(byte red)
    {
        return Fill.Solid(ColorSpec.FromSrgb(red, 0, 0));
    }

    public static ChartElementStyle Filled(byte red)
    {
        return new ChartElementStyle(Solid(red));
    }

    public static void AssertRect(ChartRect actual, double x, double y, double width, double height, double tolerance = 0.02)
    {
        Assert.AreEqual(x, actual.X, tolerance, $"x of {actual}");
        Assert.AreEqual(y, actual.Y, tolerance, $"y of {actual}");
        Assert.AreEqual(width, actual.Width, tolerance, $"width of {actual}");
        Assert.AreEqual(height, actual.Height, tolerance, $"height of {actual}");
    }

    public void Dispose()
    {
        _deck.Dispose();
    }

    private sealed class Part(Action<Rendering.Scene.ElementContext> draw) : Rendering.Scene.IElementPart
    {
        public void Emit(Rendering.Scene.ElementContext element)
        {
            draw(element);
        }
    }
}

/// <summary>A chart kind that draws marks: the text of the step as a square whose red tells which.</summary>
internal sealed class FakeFamily(ChartPlotShape shape = ChartPlotShape.Rectangle, byte red = 1, Action<ChartScene, ChartDrawStep>? draw = null, bool clipsItself = false) : ChartFamilyRenderer
{
    public override bool IsAvailable => true;

    public override bool ClipsItself => clipsItself;

    public override ChartPlotShape PlotShape => shape;

    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        if (draw is not null)
        {
            draw(scene, step);
        }
        else if (step == ChartDrawStep.Series)
        {
            ChartRect plot = scene.Layout.PlotInner;
            scene.Paint(ChartAreaLayout.GetOutline(new ChartRect(plot.X, plot.Y, 10, 10)), ChartTestDeck.Filled(red));
        }
    }
}
