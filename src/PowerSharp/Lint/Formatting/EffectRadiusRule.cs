// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1006: a blur, glow or soft edge that is large against its shape.</summary>
internal sealed class EffectRadiusRule : ILintRule
{
    private const string Maximum = "maxRadiusPercent";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1006",
        LintRuleTarget.Slide,
        [new LintThreshold(Maximum, 25, 1, 1000, "The largest radius, in percent of the short side of the shape, that is not reported.")]);

    private static double Points(Length? length)
    {
        return (length?.Emu ?? 0) / (double)Length.EmuPerPoint;
    }

    public void Check(LintContext context)
    {
        double maximum = context.GetThreshold(Maximum) / 100;
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            if (shape is Connector || shape.GetEffectiveFormat().Effects.Value is not EffectList list)
            {
                continue;
            }

            Size2D box = shape.GetSlideBounds(BoundsKind.Frame).Size;
            double limit = Math.Min(Points(box.Width), Points(box.Height)) * maximum;
            if (limit <= 0)
            {
                continue;
            }

            var members = new List<string>();
            double largest = 0;
            foreach ((string name, double radius) in new (string, double)[]
            {
                ("blur", Points(list.Blur?.Radius)), ("glow", Points(list.Glow?.Radius)), ("softEdge", Points(list.SoftEdge?.Radius)),
            })
            {
                if (radius > limit)
                {
                    largest = Math.Max(largest, radius);
                    members.Add("\"" + name + "\":{\"radius\":\"" + (Math.Floor(limit * 10) / 10).ToString(CultureInfo.InvariantCulture) + "pt\"}");
                }
            }

            if (members.Count == 0)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                "A radius of {radius} points is more than {limit} points.",
                [new LintValue("radius", Math.Round(largest, 1)), new LintValue("limit", Math.Round(limit, 1))],
                [StyleRules.Effects(reference, "{" + string.Join(',', members) + "}")]);
        }
    }
}
