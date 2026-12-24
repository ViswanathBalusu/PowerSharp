// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>Draws a page with an engine alone: no background, post-processing or encoding, so that a test sees what the engine did.</summary>
internal static class EngineDrawing
{
    /// <summary>Draws a page over nothing.</summary>
    /// <param name="page">The page.</param>
    /// <param name="engine">The engine, which is disposed.</param>
    /// <param name="sink">What receives the diagnostics.</param>
    /// <param name="scale">The pixels of a point.</param>
    /// <param name="cancellation">Cancels the drawing.</param>
    /// <returns>The premultiplied pixels, row by row.</returns>
    public static byte[] Draw(DisplayList page, IRasterEngine engine, IDiagnosticsSink? sink = null, float scale = 1f, CancellationToken cancellation = default)
    {
        using IRasterEngine owned = engine;
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink ?? DiagnosticsSinks.Null), CancellationToken.None);
        int width = Math.Max((int)(page.PageSize.Width * scale), 1);
        int height = Math.Max((int)(page.PageSize.Height * scale), 1);
        using IRasterSurface surface = engine.RentSurface(width, height, budget);
        engine.Draw(page, surface, new RasterDrawParameters { Budget = budget, DeviceTransform = Matrix3x2.CreateScale(scale) }, cancellation);
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            surface.GetRow(y).CopyTo(pixels.AsSpan(y * width * 4));
        }

        return pixels;
    }
}
