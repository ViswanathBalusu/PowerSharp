// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Determinism;

/// <summary>The slides as pictures (FR-TST-280): pixels as they are, and in PNG files, whose filters and compression come after them.</summary>
internal static class RasterSubjects
{
    internal static readonly DeterminismSubject[] All = [new("render-pixels", Pixels), new("render-png", Png)];

    public static byte[] Pixels(byte[] input)
    {
        using Presentation presentation = Load(input);
        using var output = new MemoryStream();
        presentation.SaveAsTiff(output, new TiffOptions { Compression = TiffOutputCompression.None, PixelFormat = RasterPixelFormat.Rgba32, Render = Render() });
        return output.ToArray();
    }

    public static byte[] Png(byte[] input)
    {
        using Presentation presentation = Load(input);
        using var output = new MemoryStream();
        presentation.SaveAsImages(_ => output, render: Render());
        return output.ToArray();
    }

    private static Presentation Load(byte[] input)
    {
        return Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    // The clock stands still: a date field shows the day of its time zone.
    private static RenderOptions Render()
    {
        return new RenderOptions { Fonts = DeterminismFonts.Options, Time = new TestClock(), MaxDegreeOfParallelism = EnvironmentVariation.CurrentMaxDegreeOfParallelism };
    }
}
