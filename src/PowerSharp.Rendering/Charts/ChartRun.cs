// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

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
        PlottedSurface { IsReduced: true } => new ChartLimitHit(nameof(ChartRenderLimits.MaxSurfaceCells), Math.Min(Surface3DFamilyRenderer.MaxCells, Context.Input.Limits.MaxSurfaceCells), CountCells()),
        PlottedContour { IsReduced: true } => new ChartLimitHit(nameof(ChartRenderLimits.MaxSurfaceCells), Math.Min(ContourFamilyRenderer.MaxCells, Context.Input.Limits.MaxSurfaceCells), CountCells()),
        _ => null,
    };

    private long CountCells()
    {
        return Math.Max(0L, Group.Series.Length - 1) * Math.Max(0, Group.Series.Max(static series => series.Values.Length) - 1);
    }
}

/// <summary>Everything that is computed for a chart before it is drawn. Drawing, layouts, snapshots, marks and lint rules all start with it, so that their numbers are the same (IR-CHR-001).</summary>
/// <param name="Input">The chart.</param>
/// <param name="Layout">The frame of the drawing.</param>
/// <param name="Groups">The groups that can be drawn, in drawing order; empty when the plot area has no room.</param>
/// <param name="Settings">The settings.</param>
internal sealed record ChartRun(ChartRenderInput Input, ChartFrameLayout Layout, ImmutableArray<ChartGroupRun> Groups, ChartRenderSettings Settings)
{
    private const int MaxBandPasses = 2;

    /// <summary>Gets what the layout decided, or <see langword="null"/> when that was not recorded.</summary>
    internal ImmutableArray<ChartLayoutDecision>? Trace { get; init; }

    /// <summary>Gets a value indicating whether a drawing with tags describes the chart with its summary, because the file has no description.</summary>
    internal bool HasGeneratedAltText { get; init; }

    /// <summary>Gets the theme of the chart, or <see langword="null"/> for a chart on no page and in a drawing.</summary>
    internal EffectiveTheme? Theme { get; init; }

    /// <summary>Gets the color of the slide behind the chart, or <see langword="null"/> when it is not one color, or another shape is there.</summary>
    internal ColorF? Background { get; init; }

    /// <summary>Gets how large a point of the chart is on its page; a group can scale its charts.</summary>
    internal double Scale { get; init; } = 1;

    /// <summary>Lays out a chart that is on no page.</summary>
    internal static ChartRun Create(ChartFrame frame, IFontProvider fonts, ChartLayoutOptions options, CancellationToken ct)
    {
        return Create(frame, fonts, new ChartRenderSettings { Parameters = options.Parameters, Strings = options.Strings, Limits = options.Limits, Options = options.Charts }, ct, options.IncludeTrace ? new ChartLayoutTrace() : null);
    }

    /// <summary>Lays out a chart that is on no page.</summary>
    internal static ChartRun Create(ChartFrame frame, IFontProvider fonts, ChartRenderSettings settings, CancellationToken ct, ChartLayoutTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(settings);
        _ = SceneComponents.Default.Transforms.GetShapeTransform(frame, out SizeF size);
        ChartRenderInput input = ChartRenderInputBuilder.Build(frame.Chart, settings.Strings, settings.Limits, hasOverlays: settings.Options.ColorVisionSafe, ct: ct);
        var text = ChartTextMeasurer.Create(fonts, frame, input.Theme, ct);
        (input, ChartFrameLayout layout) = LayOutFrame(frame.Chart, input, size, text, settings, ct, trace);
        ImmutableArray<ChartGroupRun> groups = LayOutGroups(input, layout, text, settings.Parameters.For(input), ct, trace, settings.Options.ResolveLabelCollisions);
        SlideBase? page = frame.FindAncestor<SlideBase>();
        EffectiveTheme? theme = input.Theme ?? page?.GetEffectiveTheme();
        return new ChartRun(input, layout, groups, settings)
        {
            Trace = trace?.GetDecisions(),
            HasGeneratedAltText = ChartTagging.NeedsAltText(frame, settings.Options),
            Theme = theme,
            Background = page is null || input.ChartArea.Fill is not (null or NoFill) ? null : GetBackground(page, frame),
            Scale = page is not null && size.Height > 0 ? frame.GetSlideBounds(BoundsKind.Frame).Height.ToPoints() / size.Height : 1,
        };
    }

    private static ColorF? GetBackground(SlideBase page, ChartFrame frame)
    {
        if (ChartColors.GetSolid(page.GetEffectiveBackground().Fill.Value) is not { } color || page.GetEffectiveTheme().Resolve(color) is not { A: >= 1 } solid)
        {
            return null;
        }

        Rect2D own = frame.GetSlideBounds(BoundsKind.Frame);
        foreach (Shape shape in page.Shapes.Shapes)
        {
            if (ReferenceEquals(shape, frame))
            {
                return solid;
            }

            Rect2D other = shape.GetSlideBounds(BoundsKind.Frame);
            if (shape is GroupShape || (other.X < own.X + own.Width && own.X < other.X + other.Width && other.Y < own.Y + own.Height && own.Y < other.Y + other.Height))
            {
                return null;
            }
        }

        return null;
    }

    // About as many texts as the layout measures; more than these find room when they come.
    private static int CountTexts(ChartRenderInput input)
    {
        const int Others = 24;
        int count = Others + Math.Min(input.Categories.Length, Others);
        foreach (PlottedGroup group in input.Groups)
        {
            foreach (PlottedSeries series in group.Series)
            {
                count += series.Labels?.Labels.Length ?? 0;
            }
        }

        return count;
    }

    /// <summary>Lays out the frame of a chart. The bands of a surface change the input once the scale of the values is known.</summary>
    internal static (ChartRenderInput Input, ChartFrameLayout Layout) LayOutFrame(Chart chart, ChartRenderInput input, SizeF size, ChartTextMeasurer text, ChartRenderSettings settings, CancellationToken ct, ChartLayoutTrace? trace = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(text);
        ChartRenderParameters parameters = settings.Parameters.For(input);
        text.Reserve(CountTexts(input));
        ChartFrameLayout layout = ChartLayoutEngine.Layout(input, size.Width, size.Height, text, parameters, trace, ct);
        SurfaceBands? known = null;
        for (int pass = 0; pass < MaxBandPasses && ChartRenderer.GetBands(input, layout) is { } bands && bands != known; pass++)
        {
            // A surface and its legend show the parts of the value axis, whose scale is known only now. Its size can change the scale once more.
            known = bands;
            input = ChartRenderInputBuilder.Build(chart, settings.Strings, settings.Limits, bands, settings.Options.ColorVisionSafe, ct);
            layout = ChartLayoutEngine.Layout(input, size.Width, size.Height, text, parameters, trace, ct);
        }

        return (input, layout);
    }

    /// <summary>Lays out the groups in drawing order.</summary>
    internal static ImmutableArray<ChartGroupRun> LayOutGroups(ChartRenderInput input, ChartFrameLayout layout, ChartTextMeasurer text, ChartRenderParameters parameters, CancellationToken ct, ChartLayoutTrace? trace = null, bool resolvesLabels = false)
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
            var context = new ChartFamilyContext(input, group, layout, parameters, text) { Trace = trace };
            var run = new ChartGroupRun(context, group.Renderer!.Layout(context), ChartGroupAnalysis.Create(context, ct));
            if (run.LimitHit is { } hit)
            {
                trace?.AddLimit(hit);
            }

            groups.Add(run);
        }

        return resolvesLabels ? LabelCollisionResolver.Resolve(groups.ToImmutable(), layout, ct) : groups.ToImmutable();
    }
}
