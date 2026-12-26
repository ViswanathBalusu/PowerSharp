// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws the page of one chart and encodes it (T17.23.02 to T17.23.04).</summary>
internal static class ChartSnapshotRenderer
{
    private static readonly ColorF s_white = new(1, 1, 1, 1);

    /// <summary>Returns whether a chart has an area and only kinds that are drawn.</summary>
    internal static bool CanRender(ChartFrame frame, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(frame);
        SizeF size = GetSize(frame);
        return size.Width > 0 && size.Height > 0 && frame.Presentation is not null && ElementRef.TryOf(frame, out _) && ChartRenderInputBuilder.Build(frame.Chart, ct: ct).IsDrawn;
    }

    internal static ChartSnapshot Render(ChartFrame frame, ChartSnapshotRequest request, IFontProvider? fonts, Func<ChartFrame, ChartSnapshotRequest, CancellationToken, byte[]>? vectors, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        (Presentation presentation, ElementRef reference) = SlidePages.Find(frame);
        SizeF size = GetSize(frame);
        if (!(size.Width > 0 && size.Height > 0))
        {
            throw new ArgumentException("The frame has no area.", nameof(frame));
        }

        long version = presentation.Version;
        IFontProvider? provider = request.Fonts is null ? fonts : null;
        ThrowIfLimited(frame, request, provider, ct);
        (int width, int height) = (ToPixels(size.Width, request.Dpi), ToPixels(size.Height, request.Dpi));
        byte[] bytes = request.Format == ChartSnapshotFormat.Png ? RenderPng(presentation, reference, request, provider, width, height, ct) : vectors!(frame, request, ct);
        return new ChartSnapshot(request.Format, bytes, width, height, version);
    }

    private static byte[] RenderPng(Presentation presentation, ElementRef reference, ChartSnapshotRequest request, IFontProvider? fonts, int width, int height, CancellationToken ct)
    {
        var raster = new RasterOptions
        {
            Width = width,
            Height = height,
            PreserveAspectRatio = false,
            Dpi = (float)request.Dpi,
            Backend = RasterBackendKind.Managed,
            Background = request.TransparentBackground ? RasterBackground.Transparent : RasterBackground.Color,
            BackgroundColor = request.TransparentBackground ? null : s_white,
        };
        var render = new RenderOptions { Fonts = request.Fonts ?? FontOptions.Default, ChartLimits = request.Limits };
        using var dispatch = new RasterDispatch(presentation, raster, render, fonts);
        ScenePage page = dispatch.Session.BuildShapePage(reference, new ShapePageOptions(ShapeImageBounds.Frame, IncludeBackground: false, ApplyRotation: false), ct);
        using RenderedImage image = dispatch.Render(page, ct);
        ct.ThrowIfCancellationRequested();
        return image.Encode(RasterFormat.Png).ToArray();
    }

    // The layout tells what a drawing would leave out.
    private static void ThrowIfLimited(ChartFrame frame, ChartSnapshotRequest request, IFontProvider? fonts, CancellationToken ct)
    {
        var options = new ChartLayoutOptions { Fonts = request.Fonts, Limits = request.Limits, IncludePoints = false, IncludeLabels = false };
        ChartRun run = ChartLayoutCache.Get(frame, options, fonts ?? ChartLayoutCache.GetFonts(request.Fonts, frame.Presentation), ct).Run!;
        foreach (ChartLimitHit hit in run.Input.LimitHits.Concat(run.Groups.Select(static group => group.LimitHit).OfType<ChartLimitHit>()).Take(1))
        {
            new DiagnosticsReporter(DiagnosticsSinks.Null).ThrowLimitExceeded(new LimitId(hit.Name), hit.Value, hit.Value + 1);
        }
    }

    private static SizeF GetSize(ChartFrame frame)
    {
        _ = SceneComponents.Default.Transforms.GetShapeTransform(frame, out SizeF size);
        return size;
    }

    private static int ToPixels(float points, double dpi)
    {
        return (int)Math.Clamp(Math.Round(points * dpi / 72, MidpointRounding.AwayFromZero), 1, int.MaxValue);
    }
}
