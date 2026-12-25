// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Benchmarks.Shapes;

/// <summary>
/// Times the routes of connectors between shapes at opposite corners of a slide that is full of other shapes, against NFR-SHP-006 (T09.25.06): as PowerPoint routes them, and around the
/// shapes in between.
/// </summary>
public static class RoutingBenchmarks
{
    /// <summary>The time budget of a route around 200 shapes, in milliseconds (NFR-SHP-006).</summary>
    public const double SmartBudgetMilliseconds = 5.0;

    /// <summary>The time budget of a route as PowerPoint makes it, in milliseconds (NFR-SHP-006).</summary>
    public const double ElbowBudgetMilliseconds = 0.05;

    private const int Columns = 20;

    /// <summary>Times routing one connector around the other shapes.</summary>
    /// <param name="obstacles">The shapes that are in the way, beside the two that are joined.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes of one connector.</returns>
    public static BudgetResult Smart(int obstacles = 200, int runs = 9)
    {
        return Measure(ConnectorRouting.Smart, obstacles, runs, 1, SmartBudgetMilliseconds);
    }

    /// <summary>Times routing one connector as PowerPoint does; the time is that of many calls, divided.</summary>
    /// <param name="obstacles">The other shapes of the slide.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes of one connector.</returns>
    public static BudgetResult Elbow(int obstacles = 200, int runs = 9)
    {
        return Measure(ConnectorRouting.Elbow, obstacles, runs, 100, ElbowBudgetMilliseconds);
    }

    private static BudgetResult Measure(ConnectorRouting routing, int obstacles, int runs, int calls, double budget)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(obstacles);
        var options = new RerouteOptions { Routing = routing };
        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () => Deck(obstacles),
            presentation =>
            {
                var connector = (Connector)presentation.Slides[0].Shapes.Shapes[^1];
                for (int i = 0; i < calls; i++)
                {
                    connector.Reroute(options);
                }
            });
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-SHP-006 {routing} route with {obstacles} shapes"), milliseconds / calls, bytes / calls, budget, 0);
    }

    // Rows of 20 small shapes with gaps that a route fits through, every second row half a step to the side. The connector joins the first and the last one.
    private static Presentation Deck(int obstacles)
    {
        var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Layouts[^1]).Shapes.Shapes;
        shapes.Clear();
        int count = obstacles + 2;
        int rows = ((count - 1) / Columns) + 1;
        double width = presentation.SlideSize.Width.ToPoints() / (Columns + 1);
        double height = presentation.SlideSize.Height.ToPoints() / (rows + 1);
        for (int i = 0; i < count; i++)
        {
            int row = i / Columns;
            double x = ((i % Columns) + (row % 2 * 0.5) + 0.25) * width;
            _ = shapes.AddAutoShape(
                PresetShape.Rectangle,
                new Rect2D(Length.FromPoints(x), Length.FromPoints((row + 0.5) * height), Length.FromPoints(width * 0.5), Length.FromPoints(height * 0.5)));
        }

        _ = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(shapes[0], 0), ConnectorEndpoint.To(shapes[count - 1], 0));
        return presentation;
    }
}
