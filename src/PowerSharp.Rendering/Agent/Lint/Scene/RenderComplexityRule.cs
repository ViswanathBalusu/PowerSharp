// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL2407: a slide that takes long to export to a page, or much of which becomes a picture there (spec 24 section 12.3).</summary>
internal sealed class RenderComplexityRule(ILayoutMeasurement measurement) : SceneRule(
    "PSL2407",
    measurement,
    new LintThreshold(Commands, 50_000, 0, 1e9, "The most drawing commands of a slide that are not reported."),
    new LintThreshold(Islands, 25, 0, 10_000, "The most area, in percent of the slide, of the parts that PDF cannot express, such as soft edges, that is not reported."))
{
    private const string Commands = "maxCommands";
    private const string Islands = "maxPicturePercent";

    protected override void Check(LintContext context, SceneLintContext scenes)
    {
        SceneComplexity complexity = scenes.GetComplexity(context.Slide, context.CancellationToken);
        if (complexity.Commands > context.GetThreshold(Commands))
        {
            context.Report(ElementRef.Of(context.Slide), "It has {commands} drawing commands.", [new LintValue("commands", complexity.Commands)]);
        }

        if (complexity.IslandShare * 100 > context.GetThreshold(Islands))
        {
            context.Report(
                ElementRef.Of(context.Slide),
                "{pictures} parts, {percent} percent of the slide, become pictures in a PDF file.",
                [new LintValue("pictures", complexity.Islands), new LintValue("percent", Math.Round(complexity.IslandShare * 100))]);
        }
    }
}
