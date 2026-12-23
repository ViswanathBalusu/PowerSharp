// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Rendering.Scene;
using DiagnosticDescriptors = PowerSharp.Rendering.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Charts;

/// <summary>What charts are drawn with.</summary>
internal sealed record ChartRenderSettings
{
    internal static ChartRenderSettings Default { get; } = new();

    internal ChartRenderParameters Parameters { get; init; } = ChartRenderParameters.Default;

    internal ChartStrings Strings { get; init; } = ChartStrings.Default;

    internal ChartRenderLimits Limits { get; init; } = ChartRenderLimits.Default;
}

/// <summary>Draws a chart on a page: reads the model, lays out, draws and reports (T17.01.04, spec 17 section 5).</summary>
internal static class ChartRenderer
{
    private const int MaxBandPasses = 2;

    /// <summary>Draws the chart.</summary>
    /// <param name="element">The frame.</param>
    /// <param name="chart">Its chart.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="drawsStoredPicture">Draws the picture that the file has of the chart; <see langword="false"/> when it has none.</param>
    internal static void Render(ElementContext element, Chart chart, ChartRenderSettings settings, Func<bool> drawsStoredPicture)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(drawsStoredPicture);
        if (!(element.Size.Width > 0 && element.Size.Height > 0))
        {
            return;
        }

        PageBuildState page = element.Page;
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart, settings.Strings, settings.Limits, ct: page.CancellationToken);
        if (input.HasUnknownGroup)
        {
            page.ReportOnce(DiagnosticDescriptors.UnknownChartGroupOrChartExLayout, element.Ref, element.Ref);
        }

        bool isMap = input.Groups.Any(static group => group.Renderer is RegionMapFamilyRenderer);
        if (isMap)
        {
            // The borders in the file have no public description (D-037), and nothing is ever fetched.
            page.ReportOnce(DiagnosticDescriptors.RegionMapGeometryUnavailable, element.Ref, element.Ref);
        }

        if (input.HasUndrawnGroup || isMap)
        {
            if (drawsStoredPicture())
            {
                page.ReportOnce(DiagnosticDescriptors.FrameSFallbackPictureWasDrawn, element.Ref, element.Ref);
                page.Charts.Add(new ChartVectorRule(element.Ref, AllowsImages: true, AllowsEffects: false));
                return;
            }

            // The frame shows what the chart is about; one report says that its content is missing.
            if (!input.HasUnknownGroup && !isMap)
            {
                ContributorIsolation.Report(element, "chart", exception: null);
            }
        }

        Vector2 corner = GetCorner(element);
        using PageColorContext.ThemeScope colors = page.Colors.Use(input.Theme);
        var text = ChartTextMeasurer.Create(page, element.Shape, input.Theme);
        ChartRenderParameters parameters = settings.Parameters.For(input);
        ChartFrameLayout layout = ChartLayoutEngine.Layout(input, element.Size.Width, element.Size.Height, text, parameters, page.CancellationToken);
        SurfaceBands? known = null;
        for (int pass = 0; pass < MaxBandPasses && GetBands(input, layout) is { } bands && bands != known; pass++)
        {
            // A surface and its legend show the parts of the value axis, whose scale is known only now. Its size can change the scale once more.
            known = bands;
            input = ChartRenderInputBuilder.Build(chart, settings.Strings, settings.Limits, bands, page.CancellationToken);
            layout = ChartLayoutEngine.Layout(input, element.Size.Width, element.Size.Height, text, parameters, page.CancellationToken);
        }
        Report(element, input, layout);
        page.Charts.Add(new ChartVectorRule(element.Ref, ChartTagging.HasPictures(input), ChartTagging.HasEffects(input)));
        ChartSceneEmitter.Emit(new ChartScene(element, Matrix3x2.CreateTranslation(corner), input, layout, text, parameters));
    }

    /// <summary>Gets the bands of a surface from the scale of its value axis.</summary>
    internal static SurfaceBands? GetBands(ChartRenderInput input, ChartFrameLayout layout)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(layout);
        return input.Groups.Any(static group => group.Kind is ChartGroupKind.Surface or ChartGroupKind.Surface3D)
            && layout.Axes?.PrimaryValue.Scale is { } scale ? new SurfaceBands(scale.Minimum, scale.Maximum, scale.MajorUnit, scale.LogBase is not null) : null;
    }

    /// <summary>Gets the corner of a chart on the page. PowerPoint turns and flips no chart, and turning keeps the center.</summary>
    internal static Vector2 GetCorner(ElementContext element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var half = new Vector2(element.Size.Width / 2, element.Size.Height / 2);
        return Vector2.Transform(half, element.Transform) - half;
    }

    // The frame has no rotation of its own here, but the groups around it can turn it.
    private static bool IsTurned(Matrix3x2 transform)
    {
        const float Tolerance = 1e-4f;
        return Math.Abs(transform.M12) > Tolerance || Math.Abs(transform.M21) > Tolerance || transform.M11 < 0 || transform.M22 < 0;
    }

    private static void Report(ElementContext element, ChartRenderInput input, ChartFrameLayout layout)
    {
        PageBuildState page = element.Page;
        if (element.Shape.GetEffectiveFrame().Value is { } frame && (frame.Rotation != Angle.Zero || frame.FlipHorizontal || frame.FlipVertical || IsTurned(element.Transform)))
        {
            page.ReportOnce(DiagnosticDescriptors.RotationOrFlipOnChartFrame, element.Ref, element.Ref);
        }

        if (input.IsLimited)
        {
            page.ReportOnce(DiagnosticDescriptors.RenderingLimitOfSection82, element.Ref, element.Ref);
        }

        if (input.HasClampedBins)
        {
            page.ReportOnce(DiagnosticDescriptors.HistogramBinCountClampedToMaxHistogramBins, element.Ref, element.Ref);
        }

        if (input.Space is { View.IsClamped: true })
        {
            page.ReportOnce(DiagnosticDescriptors.ThreeDViewParametersClampedToTheir, element.Ref, element.Ref);
        }

        if (input.NonFiniteCount > 0)
        {
            page.ReportOnce(DiagnosticDescriptors.NonFiniteValuesOrNonPositive, element.Ref, element.Ref);
        }

        if (!layout.Converged)
        {
            page.ReportOnce(DiagnosticDescriptors.InnerPlotAreaIterationDid, element.Ref, element.Ref);
        }

        foreach (string reason in layout.Normalizations)
        {
            page.ReportOnce(DiagnosticDescriptors.InvalidLayoutInputWasNormalized, element.Ref + reason, element.Ref, [new KeyValuePair<string, string>("reason", reason)]);
        }

        if (layout.Axes is { } axes)
        {
            AxisDiagnostics.Report(page.Snapshot.Reporter, new DiagnosticLocation(PageIndex: page.Request.Page.Index), element.Ref, axes);
        }
    }
}
