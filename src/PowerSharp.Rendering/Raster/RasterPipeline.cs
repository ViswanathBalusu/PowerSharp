// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Raster.Output.Tiff;

namespace PowerSharp.Rendering.Raster;

/// <summary>
/// Renders a page to an image (spec 25 section 3.2, T25.09.08): sizes and fills the surface, lets an engine draw the commands, and turns the
/// surface into the output pixels. It has no state, so different threads can render different pages with one engine.
/// </summary>
internal static class RasterPipeline
{
    /// <summary>Renders one page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The options of the output.</param>
    /// <param name="engine">The engine that draws; it stays with the caller.</param>
    /// <param name="backend">The options that the engine was created with: limits, budget and diagnostics.</param>
    /// <param name="presentationVersion">The version of the presentation that the page shows, or 0 for a display list without one.</param>
    /// <param name="ct">The token that stops the render.</param>
    /// <param name="drawn">Sees the surface after the engine has drawn and before post-processing.</param>
    /// <returns>The image; the caller disposes it.</returns>
    internal static RenderedImage Render(DisplayList page, RasterOptions options, IRasterEngine engine, RasterBackendOptions backend, long presentationVersion, CancellationToken ct, Action<IRasterSurface>? drawn = null)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        ResourceBudget? owned = null;
        ResourceBudget budget = backend.Budget ?? (owned = CreateBudget(backend, ct));
        long timer = PowerSharpTelemetry.StartOperationTimer();
        using Activity? activity = RasterBackendTelemetry.StartPage(page.Info.Index, engine);
        try
        {
            var location = new DiagnosticLocation(PageIndex: page.Info.Index);
            RectangleF region = options.Region ?? new RectangleF(0, 0, page.PageSize.Width, page.PageSize.Height);
            RasterSize size = RasterSizing.Resolve(region.Size, options, backend.Limits, budget, location);
            if (TiffPageEncoder.NeedsBilevel(options.Format, options.PixelFormat, options.TiffCompression))
            {
                options = options with { PixelFormat = RasterPixelFormat.Indexed1 };
                budget.Diagnostics.Report(DiagnosticDescriptors.PageConvertedToBilevel, location);
            }

            var policy = BackgroundPolicy.Resolve(options, page.Background);
            RasterPixelFormat format = PixelFormatCompatibility.Resolve(options.Format, options.PixelFormat, BackgroundPolicy.HasAlpha(options));
            PixelFormatCompatibility.Report(budget.Diagnostics, options.Format, options.PixelFormat, format, location);

            ConvertedPixels pixels;
            using (IRasterSurface surface = engine.RentSurface(size.Width, size.Height, budget))
            {
                policy.Begin(surface);
                engine.Draw(
                    page,
                    surface,
                    new RasterDrawParameters
                    {
                        Budget = budget,
                        DeviceTransform = Matrix3x2.CreateTranslation(-region.X, -region.Y) * size.DeviceTransform,
                        Antialias = options.Antialias,
                        InterpolationOverride = options.InterpolationOverride,
                        SkipBackgroundArtifacts = policy.SkipBackgroundArtifacts,
                    },
                    ct);
                drawn?.Invoke(surface);
                pixels = PostProcessor.Run(surface, options, format, policy, size, backend.Budget, budget.Diagnostics, location, ct);
            }

            PowerSharpTelemetry.AddPagesRendered(1, RasterBackendTelemetry.Token(engine.Kind));
            PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.RenderPage, timer);
            return new RenderedImage(pixels, format, size.Dpi, options, presentationVersion, engine.Kind, backend.Diagnostics);
        }
        catch (Exception exception)
        {
            PowerSharpTelemetry.RecordFailure(activity, exception);
            throw;
        }
        finally
        {
            owned?.Dispose();
        }
    }

    /// <summary>Draws a page at a pixel size into a premultiplied image that starts transparent, for <see cref="IDisplayListRasterizer"/>.</summary>
    internal static RasterImage Rasterize(DisplayList list, PixelSize size, IRasterEngine engine, RasterBackendOptions backend, CancellationToken ct, bool skipGlyphs = false)
    {
        ct.ThrowIfCancellationRequested();
        ResourceBudget? owned = null;
        ResourceBudget budget = backend.Budget ?? (owned = CreateBudget(backend, ct));
        try
        {
            var exact = new RasterOptions { Width = size.Width, Height = size.Height, PreserveAspectRatio = false };
            RasterSize used = RasterSizing.Resolve(list.PageSize, exact, backend.Limits, budget);
            if (used.Width != size.Width || used.Height != size.Height)
            {
                // The caller places the pixels by the size it asked for, so a smaller image would be wrong.
                long requested = (long)size.Width * size.Height;
                bool pixels = requested > backend.Limits.MaxRenderPixels;
                budget.Diagnostics.ThrowLimitExceeded(
                    pixels ? LimitIds.MaxRenderPixels : LimitIds.MaxRenderDimension,
                    pixels ? backend.Limits.MaxRenderPixels : backend.Limits.MaxRenderDimension,
                    pixels ? requested : Math.Max(size.Width, size.Height));
            }

            using IRasterSurface surface = engine.RentSurface(size.Width, size.Height, budget);
            engine.Draw(list, surface, new RasterDrawParameters { Budget = budget, DeviceTransform = used.DeviceTransform, SkipGlyphs = skipGlyphs }, ct);
            return PixelFormatConverter.Convert(surface, PixelFormat.Rgba32Premultiplied, opaque: false, used.DpiX, used.DpiY, backend.Budget, ct);
        }
        finally
        {
            owned?.Dispose();
        }
    }

    private static ResourceBudget CreateBudget(RasterBackendOptions backend, CancellationToken ct)
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(backend.Diagnostics ?? DiagnosticsSinks.Null), ct);
    }
}
