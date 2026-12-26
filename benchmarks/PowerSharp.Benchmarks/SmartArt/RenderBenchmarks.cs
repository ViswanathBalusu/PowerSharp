// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.SmartArt;

namespace PowerSharp.Benchmarks.SmartArt;

/// <summary>Times the picture of a slide whose diagrams have fresh drawings against that of the same shapes as auto shapes (T18.29.02, NFR-SMA-004): at most 10% more.</summary>
public static class RenderBenchmarks
{
    /// <summary>The largest cost next to auto shapes.</summary>
    public const double BudgetRatio = 1.1;

    /// <summary>Creates a deck of one slide with two diagrams of 10 nodes.</summary>
    /// <param name="asShapes">Whether the diagrams are converted to shapes.</param>
    /// <returns>The package.</returns>
    public static byte[] CreateDeck(bool asShapes)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        SmartArtFrame[] frames =
        [
            SmartArtBenchmarkDeck.Add(slide, SmartArtBenchmarkDeck.Box(40, 40, 430, 460), SmartArtLayout.BasicBlockList, 10),
            SmartArtBenchmarkDeck.Add(slide, SmartArtBenchmarkDeck.Box(490, 40, 430, 460), SmartArtLayout.OrganizationChart, 10),
        ];
        foreach (SmartArtFrame frame in frames)
        {
            frame.Diagram.RefreshDrawing(RenderingLayoutServices.Default.SmartArt!);
            if (asShapes)
            {
                _ = frame.ConvertToShapes();
            }
        }

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    /// <summary>Draws the first slide.</summary>
    /// <param name="presentation">The deck.</param>
    public static void Render(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        using RenderedImage image = presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1920, Height = 1080, Backend = RasterBackendKind.Managed });
    }

    /// <summary>Measures both pictures.</summary>
    /// <param name="runs">The number of counted runs of each.</param>
    /// <returns>The time with diagrams, whose budget is that of the shapes and 10% more.</returns>
    public static BudgetResult Measure(int runs = 50)
    {
        using var shapes = Presentation.Load(CreateDeck(asShapes: true));
        using var diagrams = Presentation.Load(CreateDeck(asShapes: false));
        double without = double.MaxValue;
        double with = double.MaxValue;
        long bytes = 0;

        // In turns, so that both see the same load of the machine.
        for (int i = 0; i < Math.Max(1, runs / 5); i++)
        {
            without = Math.Min(without, BudgetResult.Best(5, () => shapes, Render, dispose: false).Milliseconds);
            (double time, long allocated) = BudgetResult.Best(5, () => diagrams, Render, dispose: false);
            (with, bytes) = time < with ? (time, allocated) : (with, bytes);
        }

        return new BudgetResult("NFR-SMA-004 fresh drawings", with, bytes, without * BudgetRatio, 0);
    }
}
