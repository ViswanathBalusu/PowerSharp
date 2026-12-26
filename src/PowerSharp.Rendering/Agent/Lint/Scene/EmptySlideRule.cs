// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL2402: a visible slide that shows nothing but its background and what its layout and master draw (spec 24 section 12.3).</summary>
internal sealed class EmptySlideRule(ILayoutMeasurement measurement) : SceneRule("PSL2402", measurement)
{
    protected override void Check(LintContext context, SceneLintContext scenes)
    {
        Slide slide = context.Slide;
        if (slide.Hidden)
        {
            return;
        }

        var reference = ElementRef.Of(slide);
        string prefix = reference.ToString() + "/";
        if (scenes.GetDrawn(slide, context.CancellationToken).Any(drawn => drawn.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return;
        }

        int shapes = slide.Shapes.Descendants().Count();
        context.Report(reference, shapes == 0 ? null : "None of its {shapes} shapes is drawn, such as empty placeholders and hidden shapes.", [new LintValue("shapes", shapes)]);
    }
}
