// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.Shapes;

/// <summary>
/// Times align, distribute and a smart-guide query on a slide with 500 shapes against NFR-SHP-007 (T09.24.03, TR-SHP-016). The smart guides have no
/// public call of their own, so their time is that of a <c>setBounds</c> operation with <c>snap</c> less that of the same operation without it.
/// </summary>
public static class ArrangementBenchmarks
{
    /// <summary>The time budget of align and distribute, in milliseconds (NFR-SHP-007).</summary>
    public const double ArrangeBudgetMilliseconds = 2.0;

    /// <summary>The time budget of a smart-guide query, in milliseconds (NFR-SHP-007).</summary>
    public const double SnapBudgetMilliseconds = 1.0;

    /// <summary>Times aligning all shapes to the left.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Align(int shapes = 500, int runs = 5)
    {
        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () => Deck(shapes),
            static presentation =>
            {
                ShapeTree tree = presentation.Slides[0].Shapes;
                tree.Align([.. tree.Shapes], ShapeAlignment.Left);
            });
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-SHP-007 align {shapes} shapes"), milliseconds, bytes, ArrangeBudgetMilliseconds, 0);
    }

    /// <summary>Times distributing all shapes horizontally.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Distribute(int shapes = 500, int runs = 5)
    {
        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () => Deck(shapes),
            static presentation =>
            {
                ShapeTree tree = presentation.Slides[0].Shapes;
                tree.Distribute([.. tree.Shapes], DistributeDirection.Horizontal);
            });
        return new BudgetResult(string.Create(CultureInfo.InvariantCulture, $"NFR-SHP-007 distribute {shapes} shapes"), milliseconds, bytes, ArrangeBudgetMilliseconds, 0);
    }

    /// <summary>Times a move of one shape with and without smart guides; the difference is the query.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="runs">The measured runs; the fastest of each is used.</param>
    /// <returns>The time of the query, which is at least 0, and the bytes that it adds.</returns>
    public static BudgetResult SmartGuideQuery(int shapes = 500, int runs = 9)
    {
        (double with, long withBytes) = Move(shapes, runs, ", \"snap\": {}");
        (double without, long withoutBytes) = Move(shapes, runs, string.Empty);
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-SHP-007 smart guides over {shapes} shapes"),
            Math.Max(0, with - without),
            withBytes - withoutBytes,
            SnapBudgetMilliseconds,
            0);
    }

    private static (double Milliseconds, long Bytes) Move(int shapes, int runs, string snap)
    {
        var engine = new OperationEngine(OperationRegistry.Core);
        return BudgetResult.Best(
            runs,
            () =>
            {
                Presentation presentation = Deck(shapes);
                if (!ElementRef.TryOf(presentation.Slides[0].Shapes.Shapes[shapes - 1], out ElementRef? target))
                {
                    throw new InvalidOperationException("The shape has no ref.");
                }

                return (presentation, Json: "{ \"ops\": [ { \"op\": \"setBounds\", \"target\": \"" + target + "\", \"x\": \"101pt\"" + snap + " } ] }");
            },
            input =>
            {
                ApplyResult result = engine.ApplyJson(input.presentation, input.Json);
                if (result.Status != ApplyStatus.Applied)
                {
                    throw new InvalidOperationException(string.Join("; ", result.Errors));
                }
            });
    }

    private static Presentation Deck(int shapes)
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        ShapeTreeBenchmarks.AddShapes(presentation.Slides[0].Shapes.Shapes, shapes);
        return presentation;
    }
}
