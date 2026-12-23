// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL3826: a picture whose image is shown with another aspect ratio than it has, by the measure of spec 14 section 6.1 (FR-IMG-682).</summary>
internal sealed class PictureDistortionMeasure : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3826",
        LintRuleTarget.Slide,
        [new("maxDistortion", 0.02, 0, 10, "The change of the aspect ratio, as a fraction, above which a picture is distorted.")]);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame is null || EffectiveResolution.Of(frame).Distortion is not { } distortion || !(Math.Abs(distortion) > context.GetThreshold("maxDistortion")))
            {
                continue;
            }

            context.Report(
                target,
                "The aspect ratio is off by {percent} percent.",
                [new LintValue("percent", Math.Round(distortion * 100, 1))],
                [new CropImageOperation { Target = target.ToString(), Mode = CropMode.Fill }]);
        }
    }
}
