// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1003: a fill that is all but transparent, on a shape that shows nothing else.</summary>
internal sealed class NearInvisibleFillRule : ILintRule
{
    private const string Minimum = "minAlpha";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1003",
        LintRuleTarget.Slide,
        [new LintThreshold(Minimum, 0.05, 0, 1, "The smallest opacity of a fill that is meant to be seen.")]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold(Minimum);
        EffectiveTheme? theme = null;
        foreach (Shape shape in StyleRules.Formatted(context))
        {
            if (shape is not AutoShape || StyleRules.HasText(shape))
            {
                continue;
            }

            EffectiveShapeFormat format = shape.GetEffectiveFormat();
            if (format.Line.IsVisible || format.Fill.Value is not SolidFill solid)
            {
                continue;
            }

            theme ??= context.Slide.GetEffectiveTheme();
            double alpha = theme.Resolve(solid.Color).A;

            // Fully transparent shapes that are clicked are hot spots.
            if (alpha >= minimum || shape.ClickAction is not null || shape.HoverAction is not null)
            {
                continue;
            }

            var reference = ElementRef.Of(shape);
            context.Report(
                reference,
                "The fill is {percent} percent opaque.",
                [new LintValue("percent", System.Math.Round(alpha * 100, 1))],
                [new SetFillOperation { Targets = [reference.ToString()], Fill = StyleRules.Fill("\"none\"") }]);
        }
    }
}
