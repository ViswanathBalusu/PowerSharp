// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Charts;
using PowerSharp.CorpusGen;
using PowerSharp.Rendering.Raster;
using PowerSharp.SmartArt;

namespace PowerSharp.Benchmarks.Rendering;

/// <summary>T35.05.02: a clustered column chart of 4 series and 12 categories, and a SmartArt diagram of 10 nodes, at 1080p (NFR-NFR-027).</summary>
internal static class RichContentRenderBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        RasterOptions options = RenderBenchmarks.Options(1920, 1080, RasterBackendKind.Managed);
        yield return RenderBenchmarks.Render(Input.Built("built/chart-slide.pptx", "XS", ChartDeck), "render.chart.1080p", options, "managed", "NFR-NFR-027");
        yield return RenderBenchmarks.Render(Input.Built("built/smartart-slide.pptx", "XS", SmartArtDeck), "render.smartart.1080p", options, "managed", "NFR-NFR-027");
    }

    private static byte[] ChartDeck()
    {
        (Presentation presentation, Slide slide) = Input.OneSlide();
        using Presentation owned = presentation;
        var random = new CorpusRandom(1);
        string?[] categories = [.. Enumerable.Range(1, 12).Select(i => "Month " + i.ToString(System.Globalization.CultureInfo.InvariantCulture))];
        NewChartSeries[] series =
        [
            .. Enumerable.Range(1, 4).Select(i => new NewChartSeries(
                "Series " + i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                [.. Enumerable.Range(0, 12).Select(_ => (double?)(1 + random.Next(100)))])),
        ];
        _ = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, TypicalSlide.Box(40, 40, 880, 460), new NewChartData(categories, series));
        return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
    }

    private static byte[] SmartArtDeck()
    {
        (Presentation presentation, Slide slide) = Input.OneSlide();
        using Presentation owned = presentation;
        var random = new CorpusRandom(1);
        SmartArtNodeSpec[] nodes = [.. Enumerable.Range(0, 10).Select(_ => new SmartArtNodeSpec(random.Words(6)))];
        _ = slide.Shapes.Shapes.AddSmartArt(TypicalSlide.Box(40, 40, 880, 460), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = nodes });
        return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
    }
}
