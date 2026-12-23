// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>A group with its geometry.</summary>
/// <param name="Context">What the group was laid out with.</param>
/// <param name="Geometry">What its renderer computed.</param>
/// <param name="Analysis">Its labels, trendlines and error bars, or <see langword="null"/> without any.</param>
internal sealed record ChartGroupRun(ChartFamilyContext Context, object? Geometry, ChartGroupAnalysis? Analysis)
{
    internal PlottedGroup Group => Context.Group;

    internal IChartFamilyRenderer Renderer => Context.Group.Renderer!;

    /// <summary>Gets the limit that cut a surface, or <see langword="null"/>.</summary>
    internal ChartLimitHit? LimitHit => Geometry switch
    {
        PlottedSurface { IsReduced: true } => new ChartLimitHit(nameof(ChartRenderLimits.MaxSurfaceCells), Math.Min(Surface3DFamilyRenderer.MaxCells, Context.Input.Limits.MaxSurfaceCells)),
        PlottedContour { IsReduced: true } => new ChartLimitHit(nameof(ChartRenderLimits.MaxSurfaceCells), Math.Min(ContourFamilyRenderer.MaxCells, Context.Input.Limits.MaxSurfaceCells)),
        _ => null,
    };
}

/// <summary>Everything that is computed for a chart before it is drawn. Drawing, layouts, snapshots, marks and lint rules all start with it, so that their numbers are the same (IR-CHR-001).</summary>
/// <param name="Input">The chart.</param>
/// <param name="Layout">The frame of the drawing.</param>
/// <param name="Groups">The groups that can be drawn, in drawing order; empty when the plot area has no room.</param>
/// <param name="Settings">The settings.</param>
internal sealed record ChartRun(ChartRenderInput Input, ChartFrameLayout Layout, ImmutableArray<ChartGroupRun> Groups, ChartRenderSettings Settings)
{
    private const int MaxBandPasses = 2;

    /// <summary>Lays out a chart that is on no page.</summary>
    internal static ChartRun Create(ChartFrame frame, IFontProvider fonts, ChartLayoutOptions options, CancellationToken ct)
    {
        return Create(frame, fonts, new ChartRenderSettings { Parameters = options.Parameters, Strings = options.Strings, Limits = options.Limits }, ct);
    }

    /// <summary>Lays out a chart that is on no page.</summary>
    internal static ChartRun Create(ChartFrame frame, IFontProvider fonts, ChartRenderSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(settings);
        _ = SceneComponents.Default.Transforms.GetShapeTransform(frame, out SizeF size);
        ChartRenderInput input = ChartRenderInputBuilder.Build(frame.Chart, settings.Strings, settings.Limits, ct: ct);
        var text = ChartTextMeasurer.Create(fonts, frame, input.Theme, ct);
        (input, ChartFrameLayout layout) = LayOutFrame(frame.Chart, input, size, text, settings, ct);
        return new ChartRun(input, layout, LayOutGroups(input, layout, text, settings.Parameters.For(input), ct), settings);
    }

    /// <summary>Lays out the frame of a chart. The bands of a surface change the input once the scale of the values is known.</summary>
    internal static (ChartRenderInput Input, ChartFrameLayout Layout) LayOutFrame(Chart chart, ChartRenderInput input, SizeF size, ChartTextMeasurer text, ChartRenderSettings settings, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ChartFrameLayout layout = ChartLayoutEngine.Layout(input, size.Width, size.Height, text, settings.Parameters, ct);
        SurfaceBands? known = null;
        for (int pass = 0; pass < MaxBandPasses && ChartRenderer.GetBands(input, layout) is { } bands && bands != known; pass++)
        {
            // A surface and its legend show the parts of the value axis, whose scale is known only now. Its size can change the scale once more.
            known = bands;
            input = ChartRenderInputBuilder.Build(chart, settings.Strings, settings.Limits, bands, ct);
            layout = ChartLayoutEngine.Layout(input, size.Width, size.Height, text, settings.Parameters, ct);
        }

        return (input, layout);
    }

    /// <summary>Lays out the groups in drawing order.</summary>
    internal static ImmutableArray<ChartGroupRun> LayOutGroups(ChartRenderInput input, ChartFrameLayout layout, ChartTextMeasurer text, ChartRenderParameters parameters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.PlotInner.IsEmpty)
        {
            return [];
        }

        ImmutableArray<ChartGroupRun>.Builder groups = ImmutableArray.CreateBuilder<ChartGroupRun>();
        foreach (PlottedGroup group in ChartDrawOrder.Sort(input.Groups).Where(static group => group.Renderer is { IsAvailable: true }))
        {
            ct.ThrowIfCancellationRequested();
            var context = new ChartFamilyContext(input, group, layout, parameters, text);
            groups.Add(new ChartGroupRun(context, group.Renderer!.Layout(context), ChartGroupAnalysis.Create(context, ct)));
        }

        return groups.ToImmutable();
    }
}