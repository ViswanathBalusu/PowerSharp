// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Raster.Output.PostProcessing;

/// <summary>A step between the rendered surface and the output image.</summary>
internal enum PostProcessingStage
{
    /// <summary>The vision simulation.</summary>
    Simulation,

    /// <summary>The removal of transparency.</summary>
    Flattening,

    /// <summary>The conversion to the pixel format, which also unpremultiplies.</summary>
    PixelFormat,
}

/// <summary>Turns the rendered surface into the output pixels, the same way for every engine (FR-RAS-305, T25.09.08).</summary>
internal static class PostProcessor
{
    /// <summary>Lists the stages of an output in the order in which they run.</summary>
    internal static PostProcessingStage[] Plan(RasterOptions options, BackgroundPolicy policy)
    {
        return (VisionSimulator.IsPostProcess(options.Simulation), policy.FlattenOnto is not null) switch
        {
            (true, true) => [PostProcessingStage.Simulation, PostProcessingStage.Flattening, PostProcessingStage.PixelFormat],
            (true, false) => [PostProcessingStage.Simulation, PostProcessingStage.PixelFormat],
            (false, true) => [PostProcessingStage.Flattening, PostProcessingStage.PixelFormat],
            _ => [PostProcessingStage.PixelFormat],
        };
    }

    /// <summary>Runs the stages. The surface is changed and still belongs to the caller.</summary>
    /// <param name="surface">The rendered surface.</param>
    /// <param name="options">The options of the output.</param>
    /// <param name="format">The pixel format that the file format supports.</param>
    /// <param name="policy">The background policy of the page.</param>
    /// <param name="size">The size, for the resolution.</param>
    /// <param name="imageBudget">The budget of the caller, which outlives the image, or <see langword="null"/>.</param>
    /// <param name="diagnostics">The reporter.</param>
    /// <param name="location">The page, for the diagnostics.</param>
    /// <param name="ct">The token that stops the work.</param>
    internal static ConvertedPixels Run(
        IRasterSurface surface,
        RasterOptions options,
        RasterPixelFormat format,
        BackgroundPolicy policy,
        RasterSize size,
        ResourceBudget? imageBudget,
        DiagnosticsReporter diagnostics,
        DiagnosticLocation? location,
        CancellationToken ct)
    {
        ConvertedPixels result = default;
        foreach (PostProcessingStage stage in Plan(options, policy))
        {
            ct.ThrowIfCancellationRequested();
            switch (stage)
            {
                case PostProcessingStage.Simulation:
                    VisionSimulator.Apply(surface, options.Simulation, ct);
                    break;
                case PostProcessingStage.Flattening:
                    Rgba32 onto = policy.FlattenOnto.GetValueOrDefault();
                    if (AlphaFlattener.Flatten(surface, onto) && options.PixelFormat == RasterPixelFormat.Rgba32)
                    {
                        // The pixel format has alpha and the file format has not.
                        diagnostics.Report(DiagnosticDescriptors.OutputAlphaFlattened, location);
                    }

                    break;
                default:
                    result = Convert(surface, options, format, policy.FlattenOnto is not null, size, imageBudget, ct);
                    break;
            }
        }

        return result;
    }

    private static ConvertedPixels Convert(IRasterSurface surface, RasterOptions options, RasterPixelFormat format, bool opaque, RasterSize size, ResourceBudget? imageBudget, CancellationToken ct)
    {
        switch (format)
        {
            case RasterPixelFormat.Rgba32:
                return new ConvertedPixels(Copy(PixelFormat.Rgba32, imageBudget));
            case RasterPixelFormat.Rgb24:
                return new ConvertedPixels(Copy(PixelFormat.Rgb24, imageBudget));
            case RasterPixelFormat.Gray8:
                return new ConvertedPixels(Copy(PixelFormat.Gray8, imageBudget));
            case RasterPixelFormat.Indexed1:
                using (RasterImage gray = Copy(PixelFormat.Gray8, null))
                {
                    return BlackWhiteConverter.Convert(gray, options.BlackWhite, ct);
                }

            case RasterPixelFormat.Indexed8 when options.PixelFormat == RasterPixelFormat.Gray8:
                using (RasterImage gray = Copy(PixelFormat.Gray8, null))
                {
                    return IndexedConverter.FromGray(gray);
                }

            default:
                using (RasterImage colours = Copy(PixelFormat.Rgba32, null))
                {
                    return IndexedConverter.Quantize(
                        colours,
                        format == RasterPixelFormat.Indexed4 ? PixelFormat.Indexed4 : PixelFormat.Indexed8,
                        options.IndexedDither,
                        transparency: !opaque,
                        ct);
                }
        }

        RasterImage Copy(PixelFormat pixels, ResourceBudget? budget)
        {
            return PixelFormatConverter.Convert(surface, pixels, opaque, size.DpiX, size.DpiY, budget, ct);
        }
    }
}
