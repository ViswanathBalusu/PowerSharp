// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>One chart of a slide that a rule checks, with the layout that the renderer draws (T17.25.01, FR-CHR-177).</summary>
internal sealed class ChartLintContext(LintContext lint, ChartFrame frame, ElementRef reference, ChartLayout layout, LayoutMeasurement measurement)
{
    /// <summary>The smallest size, in points, that a suggestion makes text.</summary>
    internal const double SmallestSize = 9;

    /// <summary>The JSON of the word that gives a value back to the renderer.</summary>
    internal const string Auto = "\"auto\"";

    private EffectiveTheme? _theme;

    /// <summary>Gets the rule whose fixes are asked for by another one, or <see langword="null"/>. Its findings are then not reported.</summary>
    private LintRuleDescriptor? _asked;
    private DeckOperation[]? _fixes;

    internal LintContext Lint { get; } = lint;

    internal ChartFrame Frame { get; } = frame;

    internal Chart Chart => Frame.Chart;

    /// <summary>Gets the ref of the chart.</summary>
    internal ElementRef Ref { get; } = reference;

    internal ChartLayout Layout { get; } = layout;

    /// <summary>Gets what the layout was made from.</summary>
    internal ChartRun Run => Layout.Run!;

    internal ChartRenderInput Input => Run.Input;

    internal EffectiveTheme Theme => _theme ??= Lint.Slide.GetEffectiveTheme();

    /// <summary>Gets a threshold of the rule that checks.</summary>
    internal double GetThreshold(string name)
    {
        return _asked is null ? Lint.GetThreshold(name) : _asked.Thresholds.First(threshold => threshold.Name == name).DefaultValue;
    }

    /// <summary>Gets the operations that another rule with its default thresholds suggests for its first finding; none when it finds nothing.</summary>
    internal IReadOnlyList<DeckOperation> GetFixes(ChartLayoutRule rule)
    {
        var context = new ChartLintContext(Lint, Frame, Ref, Layout, measurement) { _asked = rule.Descriptor };
        rule.Check(context);
        return context._fixes ?? [];
    }

    /// <summary>Finds what the layout decided about an element (FR-CHR-211).</summary>
    internal ChartLayoutDecision? FindDecision(ChartDecisionKind kind, params ReadOnlySpan<RefStep> element)
    {
        foreach (ChartLayoutDecision decision in Layout.Trace)
        {
            if (decision.Kind == kind && decision.Element.AsSpan().SequenceEqual(element))
            {
                return decision;
            }
        }

        return null;
    }

    /// <summary>Gets the ref of an element of the chart.</summary>
    internal ElementRef At(params ReadOnlySpan<RefStep> steps)
    {
        ElementRef at = Ref;
        foreach (RefStep step in steps)
        {
            at = at.Append(step);
        }

        return at;
    }

    internal ElementRef At(AxisRole role)
    {
        return At(ToStep(role));
    }

    internal ElementRef AtSeries(int position)
    {
        return At(RefStep.WithIndex(RefStepKind.Series, position));
    }

    internal static RefStep ToStep(AxisRole role)
    {
        return RefStep.WithKey(RefStepKind.Axis, ChartRefFormatter.NameOf(role));
    }

    /// <summary>Gets the colors that are behind areas of the chart, texts left out; an area beside the slide has none.</summary>
    internal IReadOnlyList<IReadOnlyList<ColorF>> GetBackgrounds(IReadOnlyList<ChartBox> areas)
    {
        return measurement.SampleBackgrounds(Lint.Slide, Frame, areas, Lint.CancellationToken);
    }

    /// <summary>Gets the scorer of other chart types with the fonts of the measurement.</summary>
    internal ChartReadabilityScorer CreateScorer()
    {
        return measurement.CreateScorer(Frame.Presentation);
    }

    /// <summary>Lays out the chart as it would be with other input.</summary>
    internal ChartFrameLayout Try(ChartRenderInput input)
    {
        return measurement.Try(Frame, Run, input, Lint.CancellationToken);
    }

    /// <summary>Gets how large a point of the chart is on the slide; a group can scale its charts.</summary>
    internal double GetScale()
    {
        return measurement.GetBounds(Frame, Lint.CancellationToken) is { } bounds && Layout.ChartArea.Height.ToPoints() is > 0 and var height ? bounds.Height / height : 1;
    }

    /// <summary>Gets the type with horizontal bars of the same grouping, or <see langword="null"/> when the chart has no columns.</summary>
    internal ChartType? GetBarType()
    {
        string name = Chart.Type.ToString();
        string bars = name.Contains("Column", StringComparison.Ordinal)
            ? name.Replace("Column", "Bar", StringComparison.Ordinal)
            : name.Contains("Horizontal", StringComparison.Ordinal) ? name
            : name.Replace("Cylinder", "HorizontalCylinder", StringComparison.Ordinal).Replace("Cone", "HorizontalCone", StringComparison.Ordinal).Replace("Pyramid", "HorizontalPyramid", StringComparison.Ordinal);
        return bars != name && Enum.TryParse(bars, out ChartType type) ? type : null;
    }

    /// <summary>Gets the operation that turns columns into bars when each category then has room for a line of its label.</summary>
    internal SetChartTypeOperation? TurnIntoBars(int categories, double labelSize)
    {
        const double LineHeight = 1.25;
        return GetBarType() is { } type && categories * labelSize * LineHeight <= Layout.PlotAreaInner.Height.ToPoints()
            ? new SetChartTypeOperation { Target = Ref.ToString(), Type = JsonNamingPolicy.CamelCase.ConvertName(type.ToString()) }
            : null;
    }

    /// <summary>Gets the operation that makes the text of an element 2 points smaller, or <see langword="null"/> when it is as small as it may be.</summary>
    internal static SetChartTextOperation? Shrink(ElementRef target, double size)
    {
        return size > SmallestSize ? new SetChartTextOperation { Target = target.ToString(), FontSize = Math.Max(SmallestSize, size - 2) } : null;
    }

    internal static JsonElement Json(string text)
    {
        return JsonElement.Parse(text);
    }

    /// <summary>Reports a finding with the decision of the layout that led to it.</summary>
    internal void Report(ElementRef target, string detail, IReadOnlyList<LintValue> values, ChartLayoutDecision? decision, params ReadOnlySpan<DeckOperation?> operations)
    {
        if (decision is null)
        {
            Report(target, detail, values, operations);
            return;
        }

        string kind = JsonNamingPolicy.CamelCase.ConvertName(decision.Kind.ToString());
        Report(target, detail + " Decision {decision}: {because}", [.. values, new LintValue("decision", kind), new LintValue("because", decision.Reason)], operations);
    }

    internal void Report(ElementRef target, string detail, IReadOnlyList<LintValue> values, params ReadOnlySpan<DeckOperation?> operations)
    {
        var suggested = new List<DeckOperation>();
        foreach (DeckOperation? operation in operations)
        {
            if (operation is not null)
            {
                suggested.Add(operation);
            }
        }

        if (_asked is not null)
        {
            _fixes ??= [.. suggested];
            return;
        }

        Lint.Report(target, detail, values, suggested);
    }
}

/// <summary>A rule about the drawing of a chart: it runs for every chart of a slide that is drawn or could be.</summary>
internal abstract class ChartLayoutRule(string id, ILayoutMeasurement measurement, params LintThreshold[] thresholds) : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(id, LintRuleTarget.Slide, thresholds, requiresLayout: true);

    public void Check(LintContext context)
    {
        // Another service than that of this package has no charts, and the slide is then drawn with the fonts that the presentation was loaded with.
        using LayoutMeasurement? own = measurement is LayoutMeasurement ? null : new LayoutMeasurement();
        LayoutMeasurement layouts = measurement as LayoutMeasurement ?? own!;
        foreach (ChartFrame frame in ContentRules.Shapes(context.Slide).OfType<ChartFrame>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (frame.Chart.IsReadable)
            {
                Check(new ChartLintContext(context, frame, ElementRef.Of(frame.Chart), layouts.LayOut(frame, context.CancellationToken), layouts));
            }
        }
    }

    protected static double Round(double value, int digits = 1)
    {
        return Math.Round(value, digits, MidpointRounding.ToEven);
    }

    /// <summary>Checks one chart.</summary>
    internal abstract void Check(ChartLintContext chart);
}

/// <summary>The rules that this folder has (spec 17 section 12.4).</summary>
internal static class ChartLayoutRules
{
    internal static ILintRule[] Create(ILayoutMeasurement measurement)
    {
        return
        [
            new DataLabelOverlapRule(measurement),
            new SkippedCategoryLabelsRule(measurement),
            new TurnedCategoryLabelsRule(measurement),
            new LegendTruncatedRule(measurement),
            new SeriesColorDistinctnessRule(measurement),
            new SmallChartTextRule(measurement),
            new ChartTextContrastRule(measurement),
            new ChartNonTextContrastRule(measurement),
            new SmallPlotAreaRule(measurement),
            new ClippedValuesRule(measurement),
            new LogarithmicValuesRule(measurement),
            new ChartElementNotDrawnRule(measurement),
            new ChartReadabilityRule(measurement),
        ];
    }
}
