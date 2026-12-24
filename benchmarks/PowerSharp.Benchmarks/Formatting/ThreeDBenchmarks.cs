// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Benchmarks.Formatting;

/// <summary>
/// Times the Level A approximation of the 3D of one shape at 300 DPI (NFR-FMT-008; T10.24.04, TR-FMT-017): the time of rendering the slide with the
/// shape in 3D less that of rendering it flat.
/// </summary>
public static class ThreeDBenchmarks
{
    /// <summary>The budget in milliseconds (NFR-FMT-008).</summary>
    public const double BudgetMilliseconds = 3.0;

    /// <summary>Times the approximation.</summary>
    /// <param name="dpi">The resolution.</param>
    /// <param name="runs">The measured runs of each; the fastest is used.</param>
    /// <returns>The extra time and bytes of the 3D shape.</returns>
    public static BudgetResult Approximate(float dpi = 300, int runs = 7)
    {
        using Presentation flat = Deck(threeD: false);
        using Presentation solid = Deck(threeD: true);
        var options = new RasterOptions { Dpi = dpi };
        (double with, long withBytes) = BudgetResult.Best(runs, () => solid.Slides[0], slide => slide.RenderToImage(options).Dispose(), dispose: false);
        (double without, long withoutBytes) = BudgetResult.Best(runs, () => flat.Slides[0], slide => slide.RenderToImage(options).Dispose(), dispose: false);
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-FMT-008 3D approximation of one shape at {dpi} DPI"),
            Math.Max(0, with - without),
            withBytes - withoutBytes,
            BudgetMilliseconds,
            0);
    }

    private static Presentation Deck(bool threeD)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(2)));
        if (threeD)
        {
            if (!ElementRef.TryOf(shape, out ElementRef? target))
            {
                throw new InvalidOperationException("The shape has no ref.");
            }

            string json = "{ \"ops\": [ { \"op\": \"set3D\", \"targets\": [\"" + target + "\"], \"scene\": { \"camera\": { \"preset\": \"perspectiveFront\" } }, \"shape\": { \"bevelTop\": { \"preset\": \"circle\", \"width\": \"6pt\", \"height\": \"6pt\" }, \"extrusionHeight\": \"12pt\" } } ] }";
            ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(presentation, json);
            if (result.Status != ApplyStatus.Applied)
            {
                throw new InvalidOperationException(string.Join("; ", result.Errors));
            }
        }

        return presentation;
    }
}
