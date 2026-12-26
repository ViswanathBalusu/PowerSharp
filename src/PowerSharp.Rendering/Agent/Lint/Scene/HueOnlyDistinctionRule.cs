// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL2405: two shapes that touch, or nearly do, whose opaque solid fills have different hues and the same gray, so that they look alike on a print without colors and to people who do not see
/// the hues (spec 24 section 12.3, WCAG 1.4.1). Grays have no hue.
/// </summary>
internal sealed class HueOnlyDistinctionRule(ILayoutMeasurement measurement) : SceneRule(
    "PSL2405",
    measurement,
    new LintThreshold(GrayDifference, 3, 0, 100, "The difference of the grays, in percent of that of black and white, below which two fills look alike."),
    new LintThreshold(HueDifference, 30, 0, 180, "The difference of the hues, in degrees, above which two fills are different colors."),
    new LintThreshold(Gap, 10, 0, 1000, "How far apart, in points, two shapes may be that count as adjacent."))
{
    private const string GrayDifference = "maxGrayDifferencePercent";
    private const string HueDifference = "minHueDifference";
    private const string Gap = "maxGap";

    // The difference of the largest and the smallest channel below which a color looks gray.
    private const float LeastChroma = 0.1f;
    private const int MaxShapes = 2000;

    protected override void Check(LintContext context, SceneLintContext scenes)
    {
        List<Colored> shapes = GetColored(context, scenes.GetSlide(context.Slide, context.CancellationToken));
        double maxGray = context.GetThreshold(GrayDifference) / 100;
        double minHue = context.GetThreshold(HueDifference);
        double gap = context.GetThreshold(Gap);
        for (int upper = 1; upper < shapes.Count; upper++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            Colored shape = shapes[upper];
            for (int lower = 0; lower < upper; lower++)
            {
                Colored other = shapes[lower];
                double gray = Math.Abs(shape.Gray - other.Gray);
                double hue = Math.Abs(shape.Hue - other.Hue);
                hue = Math.Min(hue, 360 - hue);
                if (!(gray < maxGray && hue > minHue) || !IsNear(shape.Metrics.GeometryBounds, other.Metrics.GeometryBounds, gap))
                {
                    continue;
                }

                context.Report(
                    shape.Metrics.Ref,
                    "Its fill and that of {other} differ by {hue} degrees of hue and only {gray} percent of gray.",
                    [new LintValue("other", other.Metrics.Ref.ToString()), new LintValue("hue", Math.Round(hue)), new LintValue("gray", Math.Round(gray * 100, 1))]);
                break;
            }
        }
    }

    private static List<Colored> GetColored(LintContext context, SceneLintSlide scene)
    {
        var colored = new List<Colored>();
        EffectiveTheme? theme = null;
        foreach (SceneShape shape in ShapesOf(context, scene))
        {
            if (colored.Count == MaxShapes || shape.Shape is not AutoShape || shape.Metrics.GeometryBounds is not { Width: > 0, Height: > 0 } || shape.Shape.GetEffectiveFormat().Fill.Value is not SolidFill fill)
            {
                continue;
            }

            ColorF color = (theme ??= context.Slide.GetEffectiveTheme()).Resolve(fill.Color);
            float chroma = Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B));
            if (color.A >= 1 && chroma >= LeastChroma)
            {
                HslConversion.RgbToHsl(color.R, color.G, color.B, out double hue, out _, out _);
                colored.Add(new Colored(shape.Metrics, hue, (0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B)));
            }
        }

        return colored;
    }

    private static bool IsNear(RectangleF a, RectangleF b, double gap)
    {
        return Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right) <= gap && Math.Max(a.Top, b.Top) - Math.Min(a.Bottom, b.Bottom) <= gap;
    }

    private readonly record struct Colored(ElementMetrics Metrics, double Hue, double Gray);
}
