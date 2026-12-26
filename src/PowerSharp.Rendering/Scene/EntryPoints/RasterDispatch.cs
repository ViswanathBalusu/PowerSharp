// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Scene;

/// <summary>What every raster entry point shares: the session that builds the pages and the engine that draws them (FR-SCN-491, FR-RAS-353).</summary>
internal sealed class RasterDispatch : IDisposable
{
    private readonly RasterOptions _raster;
    private readonly RasterBackendOptions _backend;
    private readonly IRasterEngine _engine;

    internal RasterDispatch(Presentation presentation, RasterOptions raster, RenderOptions scene, IFontProvider? fonts = null)
    {
        // An image has no place for a table that is only read out.
        scene = scene.WithoutChartDataTables();
        if (RasterSimulation.RequiresGrayscaleScene(raster))
        {
            scene = scene with { ColorMode = OutputColorMode.Grayscale };
        }

        // The store has the pictures; the pages that they are drawn from are not kept too.
        scene = scene with { Cache = null };
        RasterBackendOptions given = raster.BackendOptions ?? RasterBackendOptions.Default;
        var diagnostics = new DiagnosticsReporter(given.Diagnostics ?? scene.Diagnostics ?? DiagnosticsSinks.Null);
        RasterEncoder.RequireSupported(raster.Format, diagnostics);
        Session = SessionIslands.CreateSession(presentation, scene, fonts, CacheSwitch.Enabled, given.Limits);
        try
        {
            _backend = given with
            {
                ImageMaterializer = given.ImageMaterializer ?? Session.ImageMaterializer,
                Diagnostics = given.Diagnostics ?? scene.Diagnostics,
            };
            _raster = raster with { BackendOptions = _backend };
            _engine = RasterBackendSelector.Select(_raster, diagnostics);
        }
        catch
        {
            Session.Dispose();
            throw;
        }
    }

    internal RenderSession Session { get; }

    /// <summary>Gets the options of the pixels, with what the session added to them.</summary>
    internal RasterOptions Raster => _raster;

    internal RasterBackendOptions BackendOptions => _backend;

    internal RasterBackendKind EngineKind => _engine.Kind;

    public void Dispose()
    {
        _engine.Dispose();
        Session.Dispose();
    }

    /// <summary>Builds and draws a page.</summary>
    internal RenderedImage Render(PageRef page, CancellationToken ct)
    {
        // The time of this span without that of the render span inside it is the time of building the scene.
        string format = FormatToken(_raster.Format);
        long timer = PowerSharpTelemetry.StartOperationTimer();
        using Activity? activity = PowerSharpTelemetry.StartExportPage(format, page.Index);
        try
        {
            RenderedImage image = Render(Session.BuildPage(page, ct), ct);
            PowerSharpTelemetry.RecordOperationDuration(PowerSharpTelemetry.SpanNames.ExportPage, timer, format);
            return image;
        }
        catch (Exception exception)
        {
            PowerSharpTelemetry.RecordFailure(activity, exception);
            throw;
        }
    }

    /// <summary>Draws a page of the session.</summary>
    internal RenderedImage Render(ScenePage page, CancellationToken ct)
    {
        return Render(page.DisplayList, null, ct);
    }

    /// <summary>Renders a display list that has the size of a page.</summary>
    /// <param name="list">The display list, made from pages of <see cref="Session"/>.</param>
    /// <param name="options">The options of the output, or <see langword="null"/> for those of the dispatch.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal RenderedImage Render(DisplayList list, RasterOptions? options, CancellationToken ct)
    {
        return RasterPipeline.Render(list, options ?? _raster, _engine, _backend, Session.PresentationVersion, ct);
    }

    /// <summary>Renders a part of a page to an image of a size.</summary>
    /// <param name="page">The page, built by <see cref="Session"/>.</param>
    /// <param name="region">The part in points.</param>
    /// <param name="width">The width of the image in pixels.</param>
    /// <param name="height">The height of the image in pixels.</param>
    /// <param name="ct">A token that cancels the rendering.</param>
    internal RenderedImage Render(ScenePage page, RectangleF region, int width, int height, CancellationToken ct)
    {
        RasterOptions sized = _raster with { Width = width, Height = height, PreserveAspectRatio = false, Region = region };
        return RasterPipeline.Render(page.DisplayList, sized, _engine, _backend, Session.PresentationVersion, ct);
    }

    /// <summary>Renders a display list that is no page of the presentation, one pixel for each point.</summary>
    internal RenderedImage RenderList(DisplayList list, CancellationToken ct)
    {
        return RasterPipeline.Render(list, _raster with { Scale = 1 }, _engine, _backend, Session.PresentationVersion, ct);
    }

    private static string FormatToken(RasterFormat format)
    {
        return format switch
        {
            RasterFormat.Png => "png",
            RasterFormat.Jpeg => "jpeg",
            RasterFormat.Bmp => "bmp",
            RasterFormat.Gif => "gif",
            RasterFormat.Tiff => "tiff",
            _ => "webp",
        };
    }
}
