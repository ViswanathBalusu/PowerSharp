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

    internal ChartRenderOptions Options { get; init; } = ChartRenderOptions.Default;
}

/// <summary>Draws a chart on a page: reads the model, lays out, draws and reports (T17.01.04, spec 17 section 5).</summary>
internal static class ChartRenderer
{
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
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart, settings.Strings, settings.Limits, hasOverlays: settings.Options.ColorVisionSafe, ct: page.CancellationToken);
        if (input.HasUnknownGroup)
        {
            ChartDiagnostics.Report(element, DiagnosticDescriptors.UnknownChartGroupOrChartExLayout);
        }

        bool isMap = input.HasMapWithoutOutlines;
        if (isMap)
        {
            // The usual form of the outlines has no public description (D-037), and nothing is ever fetched.
            ChartDiagnostics.Report(element, DiagnosticDescriptors.RegionMapGeometryUnavailable);
        }

        if (input.HasUndrawnGroup || isMap)
        {
            if (drawsStoredPicture())
            {
                ChartDiagnostics.Report(element, DiagnosticDescriptors.FrameSFallbackPictureWasDrawn);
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
        (input, ChartFrameLayout layout) = ChartRun.LayOutFrame(chart, input, element.Size, text, settings, page.CancellationToken);
        if (element.Shape.GetEffectiveFrame().Value is { } frame && (frame.Rotation != Angle.Zero || frame.FlipHorizontal || frame.FlipVertical || IsTurned(element.Transform)))
        {
            ChartDiagnostics.Report(element, DiagnosticDescriptors.RotationOrFlipOnChartFrame);
        }

        var run = new ChartRun(input, layout, ChartRun.LayOutGroups(input, layout, text, parameters, page.CancellationToken, resolvesLabels: settings.Options.ResolveLabelCollisions), settings);
        ChartDiagnostics.Report(element, run);
        ChartUserShapes? drawing = ChartUserShapeRenderer.Find(chart);
        page.Charts.Add(new ChartVectorRule(element.Ref, ChartTagging.HasPictures(input) || ChartUserShapeRenderer.HasPictures(drawing), ChartTagging.HasEffects(input) || ChartUserShapeRenderer.HasEffects(drawing)));
        var scene = new ChartScene(element, Matrix3x2.CreateTranslation(corner), input, layout, text, parameters);
        if (page.Animation?.TryEmitChart(scene, element) != true)
        {
            ChartSceneEmitter.Emit(scene, run.Groups);
        }

        if (drawing is not null)
        {
            ChartUserShapeRenderer.Draw(element, drawing, corner);
        }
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
}
