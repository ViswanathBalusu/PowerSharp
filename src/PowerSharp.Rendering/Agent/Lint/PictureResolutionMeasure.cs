// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.Pictures;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL3827: a picture with fewer pixels per inch than a projector or a screen needs, by the measure of spec 14 section 6.1 (FR-IMG-682).</summary>
/// <param name="measurement">The service that tells how large a picture is drawn, or <see langword="null"/> to use the size of its frame.</param>
internal sealed class PictureResolutionMeasure(ILayoutMeasurement? measurement) : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3827",
        LintRuleTarget.Slide,
        [new("minPpi", 150, 36, 1200, "The effective resolution in pixels per inch below which a picture is reported.")]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold("minPpi");
        foreach ((ElementRef target, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame is null
                || DrawnPicture.Measure(context, measurement, target, frame).Ppi is not { } ppi
                || !(ppi > 0 && ppi < minimum)
                || (frame.Image ?? frame.Fill.Blip.SvgImage) is not { } reference
                || context.Presentation.Images.FindForUse(reference) is not { } image)
            {
                continue;
            }

            // The size that the whole image needs for the minimum where the picture shows it now.
            context.Report(
                target,
                "The picture has {ppi} pixels per inch; an image of {width} by {height} pixels gives {minPpi}.",
                [
                    new LintValue("ppi", Math.Round(ppi)),
                    new LintValue("width", (long)Math.Ceiling((image.Info.PixelWidth * minimum / ppi) - 1e-6)),
                    new LintValue("height", (long)Math.Ceiling((image.Info.PixelHeight * minimum / ppi) - 1e-6)),
                ]);
        }
    }
}
