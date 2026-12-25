// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL3823: text with less contrast against what is behind it than WCAG 2.2 AA asks for (spec 38 section 7, WCAG 1.4.3).</summary>
internal sealed class ContrastRule(ILayoutMeasurement measurement) : LayoutRule(
    "PSL3823",
    measurement,
    new LintThreshold(Normal, MinRatio, 1, 21, "The contrast ratio that text needs."),
    new LintThreshold(Large, MinLargeRatio, 1, 21, "The contrast ratio that large text needs: 18 points, or 14 points and bold."))
{
    internal const double MinRatio = 4.5;
    internal const double MinLargeRatio = 3;
    private const string Normal = "minRatio";
    private const string Large = "minLargeRatio";

    protected override void Check(LintContext context, SlideMeasurement slide)
    {
        double normal = context.GetThreshold(Normal);
        double large = context.GetThreshold(Large);
        Dictionary<ElementRef, Shape>? shapes = null;
        EffectiveTheme? theme = null;
        HashSet<ElementRef> charts = ChartsOf(context);
        double Required(TextRunMeasurement run)
        {
            return ContrastFixSuggester.Required(run, normal, large);
        }

        foreach (ElementMeasurement element in slide.Elements)
        {
            // The text of charts is checked by PSL1707 (spec 17 section 12.4).
            if (element.Text is not { } text || charts.Contains(element.Ref))
            {
                continue;
            }

            TextRunMeasurement[] failing = [.. text.Runs.Where(run => ContrastFixSuggester.Ratio(run) < Required(run))];
            if (failing.Length == 0)
            {
                continue;
            }

            shapes ??= ShapesOf(context);
            theme ??= context.Slide.GetEffectiveTheme();
            TextRunMeasurement worst = failing.MinBy(run => ContrastFixSuggester.Ratio(run))!;
            context.Report(
                element.Ref,
                "The contrast is {ratio}:1, and {required}:1 is needed.",
                [new LintValue("ratio", System.Math.Round(ContrastFixSuggester.Ratio(worst), 2, System.MidpointRounding.ToZero)), new LintValue("required", Required(worst))],
                ContrastFixSuggester.Suggest(shapes.GetValueOrDefault(element.Ref), text.Runs, failing, Required, theme));
        }
    }
}
