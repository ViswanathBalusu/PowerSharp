// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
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
        if (RasterSimulation.RequiresGrayscaleScene(raster))
        {
            scene = scene with { ColorMode = OutputColorMode.Grayscale };
        }

        RasterBackendOptions given = raster.BackendOptions ?? RasterBackendOptions.Default;
        var diagnostics = new DiagnosticsReporter(given.Diagnostics ?? scene.Diagnostics ?? DiagnosticsSinks.Null);
        RasterEncoder.RequireSupported(raster.Format, diagnostics);
        Session = RenderSession.Create(presentation, scene, fonts);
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

    public void Dispose()
    {
        _engine.Dispose();
        Session.Dispose();
    }

    /// <summary>Builds and draws a page.</summary>
    internal RenderedImage Render(PageRef page, CancellationToken ct)
    {
        return Render(Session.BuildPage(page, ct), ct);
    }

    /// <summary>Draws a page of the session.</summary>
    internal RenderedImage Render(ScenePage page, CancellationToken ct)
    {
        return RasterPipeline.Render(page.DisplayList, _raster, _engine, _backend, Session.PresentationVersion, ct);
    }
}
