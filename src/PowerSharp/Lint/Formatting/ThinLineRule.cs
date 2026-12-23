// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1004: a line so thin that it all but vanishes. A width of zero asks for a hairline and is left alone.</summary>
internal sealed class ThinLineRule : ILintRule
{
    private const string Minimum = "minWidth";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1004",
        LintRuleTarget.Slide,
        [new LintThreshold(Minimum, 0.25, 0, 10, "The smallest line width, in points, that is not reported.")]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold(Minimum);
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            EffectiveLine line = shape.GetEffectiveFormat().Line;
            double width = line.Width.Value.Emu / (double)Length.EmuPerPoint;
            if (!line.IsVisible || width <= 0 || width >= minimum)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                "The line is {width} points wide.",
                [new LintValue("width", System.Math.Round(width, 3))],
                [new SetLineOperation { Targets = [reference.ToString()], Line = new LineSpecJson(JsonElement.Parse("{\"width\":\"0.75pt\"}")) }]);
        }
    }
}
