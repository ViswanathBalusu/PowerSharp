// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>
/// Charts of 500 × 300 points whose plot area is at (50, 30) and 400 × 240 points large, as in the decks that were measured in PowerPoint. Their axes are
/// deleted, so that only the series are drawn.
/// </summary>
internal static class FamilyTestChart
{
    /// <summary>Adds a group with axes from 0 to 10.</summary>
    public static T Add<T>(ChartTestDeck deck, T group, double min = 0, double max = 10, AxisKind categories = AxisKind.Category, bool isHorizontal = false, CrossBetween between = CrossBetween.Between)
        where T : ChartGroup
    {
        Chart chart = AddChart(deck);
        _ = ChartTestDeck.AddGroup(chart, group, 1, 2);
        ChartAxis first = ChartTestDeck.AddAxis(chart, 1, categories, 2, isHorizontal ? AxisPosition.Left : AxisPosition.Bottom);
        ChartAxis second = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, isHorizontal ? AxisPosition.Bottom : AxisPosition.Left);
        (first.IsDeleted, second.IsDeleted) = (true, true);
        second.Scaling = new AxisScaling(Minimum: min, Maximum: max);
        second.CrossBetween = between;
        if (categories == AxisKind.Value)
        {
            first.Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
        }

        return group;
    }

    /// <summary>Adds a group without axes.</summary>
    public static T AddRound<T>(ChartTestDeck deck, T group)
        where T : ChartGroup
    {
        return ChartTestDeck.AddGroup(AddChart(deck), group);
    }

    /// <summary>Adds a series with a fill, a line of 1 point, both or none; the numbers are the red of the colors.</summary>
    public static ChartSeries AddSeries(ChartGroup group, byte? fill, byte? line, params double?[] values)
    {
        int index = group.Series.Count;
        ChartSeries series = ChartTestDeck.AddSeries(group, index, "S" + index, values);
        if (fill is { } red)
        {
            series.Format.Fill = ChartTestDeck.Solid(red);
        }

        if (line is { } color)
        {
            series.Format.Line = Line(color);
        }

        return series;
    }

    /// <summary>Removes the symbols of all series, which only the symbol <c>none</c> does.</summary>
    public static void HideMarkers(ChartGroup group)
    {
        foreach (ChartSeries series in group.Series)
        {
            series.LoadMarker(new Marker { Symbol = MarkerSymbol.None });
        }
    }

    public static LineProperties Line(byte red, double width = 1)
    {
        return new LineProperties(Length.FromPoints(width), fill: ChartTestDeck.Solid(red));
    }

    /// <summary>Lays out the first group of a chart.</summary>
    public static object? LayOut(ChartTestDeck deck, Chart chart)
    {
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
        if (ChartRenderer.GetBands(input, deck.LayOut(chart, input)) is { } bands)
        {
            input = ChartRenderInputBuilder.Build(chart, bands: bands);
        }

        PlottedGroup group = input.Groups[0];
        return group.Renderer!.Layout(new ChartFamilyContext(input, group, deck.LayOut(chart, input), ChartRenderParameters.Default, deck.NewMeasurer(chart)));
    }

    /// <summary>Lists what is drawn in points of the chart: <c>fill</c> or <c>line width</c>, the color, and the path, in which <c>R</c> is a rectangle of x, y, width and height.</summary>
    public static string[] List(ScenePage page)
    {
        var items = new List<string>();
        var transforms = new Stack<Matrix3x2>([Matrix3x2.CreateTranslation(-100, -50)]);
        foreach (Command command in page.DisplayList.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    transforms.Push(command.AsPushTransform(page.DisplayList.Payloads).Transform * transforms.Peek());
                    break;
                case Opcode.PopTransform:
                    _ = transforms.Pop();
                    break;
                case Opcode.FillPath:
                    items.Add($"fill {ColorOf(page, command.AsFillPath().Paint)} {Write(page.DisplayList.Resources.Paths[command.AsFillPath().Path], transforms.Peek())}");
                    break;
                case Opcode.StrokePath:
                    string width = Text(page.DisplayList.Resources.Strokes[command.AsStrokePath().Stroke].Width);
                    items.Add($"line {width} {ColorOf(page, command.AsStrokePath().Paint)} {Write(page.DisplayList.Resources.Paths[command.AsStrokePath().Path], transforms.Peek())}");
                    break;
                default:
                    break;
            }
        }

        return [.. items];
    }

    /// <summary>Compares the drawing with the committed list of the test class.</summary>
    public static void AssertSnapshot(ChartTestDeck deck, string name, [CallerFilePath] string testFile = "")
    {
        TestSceneEnvironment.AssertSnapshot(deck.Build(), name, testFile);
        deck.Sink.AssertNone();
    }

    public static void AssertDrawn(ChartTestDeck deck, params string[] expected)
    {
        Assert.AreEqual(string.Join('\n', expected), string.Join('\n', List(deck.Build())));
        deck.Sink.AssertNone();
    }

    private static Chart AddChart(ChartTestDeck deck)
    {
        Chart chart = deck.AddChart();
        chart.DisplayBlanksAs = BlanksDisplay.Gap;
        chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.1, 0.1, 0.8, 0.8);
        return chart;
    }

    private static string Write(Graphics.Paths.Path path, Matrix3x2 transform)
    {
        var parts = new List<string>();
        Vector2[] points = [.. path.Points.ToArray().Select(point => Vector2.Transform(point, transform))];
        PathVerb[] verbs = path.Verbs.ToArray();
        int next = 0;
        for (int i = 0; i < verbs.Length; i++)
        {
            if (i + 4 < verbs.Length && verbs[(i + 1)..(i + 5)] is [PathVerb.LineTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close]
                && points[next].Y == points[next + 1].Y && points[next + 1].X == points[next + 2].X && points[next + 2].Y == points[next + 3].Y)
            {
                Vector2 size = points[next + 2] - points[next];
                parts.Add($"R {Text(points[next].X)} {Text(points[next].Y)} {Text(size.X)} {Text(size.Y)}");
                (i, next) = (i + 4, next + 4);
                continue;
            }

            (string name, int count) = verbs[i] switch { PathVerb.MoveTo => ("M", 1), PathVerb.LineTo => ("L", 1), PathVerb.CubicTo => ("C", 3), _ => ("Z", 0) };
            parts.Add(name + string.Join(' ', points.Skip(next).Take(count).Select(static point => $"{Text(point.X)},{Text(point.Y)}")));
            next += count;
        }

        return string.Join(' ', parts);
    }

    private static string Text(float value)
    {
        return (MathF.Round(value, 2) + 0f).ToString(CultureInfo.InvariantCulture);
    }

    private static string ColorOf(ScenePage page, Graphics.Resources.PaintId paint)
    {
        return page.DisplayList.Resources.Paints[paint] is SolidPaint { Color: var color }
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)MathF.Round(color.R * 255):x2}{(int)MathF.Round(color.G * 255):x2}{(int)MathF.Round(color.B * 255):x2}")
            : "other";
    }
}
