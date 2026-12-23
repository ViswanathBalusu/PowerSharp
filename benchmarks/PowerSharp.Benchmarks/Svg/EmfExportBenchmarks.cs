// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Svg;

namespace PowerSharp.Benchmarks.Svg;

/// <summary>The EMF export of the 50-slide reference deck (T29.17.01, NFR-SVG-004).</summary>
public static class EmfExportBenchmarks
{
    /// <summary>Measures the export with the default options.</summary>
    /// <param name="slides">The slides of the deck.</param>
    /// <param name="warmUps">The exports before the first measured one.</param>
    /// <returns>The times and sizes.</returns>
    public static PageExportResult Run(int slides = 50, int warmUps = 40)
    {
        return SvgExportBenchmarks.Measure(static (slide, output) => _ = slide.SaveAsEmf(output), slides, warmUps);
    }
}
