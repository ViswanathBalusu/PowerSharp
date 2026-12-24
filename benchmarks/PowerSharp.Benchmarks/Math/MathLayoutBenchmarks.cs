// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;

namespace PowerSharp.Benchmarks.Equations;

/// <summary>
/// The layout of an equation of 50 characters against NFR-MTH-002 (T19.23.02, TR-MTH-011). The public way to it is the measurement of a text box, so the result is the difference between a text box with the equation and
/// the same one with a single letter; the equation changes before each measurement, so that no layout is reused.
/// </summary>
public static class MathLayoutBenchmarks
{
    /// <summary>Runs the benchmark.</summary>
    /// <param name="runs">The number of counted runs; the warm-up that the budget leaves out comes first.</param>
    /// <param name="warmup">The number of measurements of the warm-up, which load the fonts and let the compiler finish.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Measure(int runs = 200, int warmup = 200)
    {
        (double plainTime, long plainBytes) = Measure(null, runs, warmup);
        (double time, long bytes) = Measure(MathBenchmarkFormulas.FiftyAtoms, runs, warmup);
        return new BudgetResult("NFR-MTH-002 layout of 50 characters", System.Math.Max(time - plainTime, 0), bytes - plainBytes, 0.5, 0);
    }

    private static (double Milliseconds, long Bytes) Measure(string? latex, int runs, int warmup)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        TextBody body = slide.Shapes.Shapes
            .AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(700), Length.FromPoints(200)), "x").EnsureTextBody();
        MathRun? run = null;
        if (latex is not null)
        {
            var item = MathItem.FromLatex(latex);
            run = (MathRun)((MathZone)item.Content).Nodes[0];
            body.Paragraphs[0].RemoveItemAt(0);
            body.Paragraphs[0].InsertMath(0, item);
        }

        int edit = 0;
        TextBody Edit()
        {
            edit++;
            if (run is not null)
            {
                run.Text = edit % 2 == 0 ? "y=" : "w=";
            }
            else
            {
                ((Run)body.Paragraphs[0].Items[0]).Text = edit % 2 == 0 ? "x" : "y";
            }

            return body;
        }

        for (int i = 0; i < warmup; i++)
        {
            _ = Edit().MeasureText();
        }

        return BudgetResult.Best(runs, Edit, static target => GC.KeepAlive(target.MeasureText()), dispose: false);
    }
}
