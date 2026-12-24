// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL3502: a picture with a resolution far above what its size on the slide needs (spec 35 FR-NFR-301, T35.18.02). PSL1403 judges the bytes of an image; this
/// rule judges its pixels, which cost memory and time when the slide is drawn, however small the file is. Only the header of the image is read.
/// </summary>
internal sealed class OversizedPictureRule : ILintRule
{
    // What the suggested fix leaves, as the preset of compressImages for high-definition screens.
    private const int TargetPpi = 330;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3502",
        LintRuleTarget.Slide,
        [
            new LintThreshold("maxDpi", 660, 36, 100_000, "The highest effective resolution that is not reported, in pixels per inch."),
            new LintThreshold("minMegapixels", 4, 0, 1e6, "The number of pixels, in millions, up to which no picture is reported."),
        ]);

    public void Check(LintContext context)
    {
        double maximum = context.GetThreshold("maxDpi");
        double pixels = context.GetThreshold("minMegapixels") * 1_000_000;
        foreach ((ElementRef reference, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (frame?.Image is not { IsDefault: false } shown
                || context.Presentation.ImagesOrNull?.FindForUse(shown) is not { } image
                || !((double)image.Info.PixelWidth * image.Info.PixelHeight > pixels)
                || EffectiveResolution.Of(frame).Ppi is not { } dpi
                || !(dpi > maximum))
            {
                continue;
            }

            context.Report(
                reference,
                "It has {dpi} pixels per inch at its size on the slide and {megapixels} million pixels.",
                new List<LintValue> { new("dpi", Math.Round(dpi)), new("megapixels", Math.Round((double)image.Info.PixelWidth * image.Info.PixelHeight / 1_000_000, 1)) },
                [new CompressImagesOperation { Scope = [reference.ToString()], TargetPpi = PictureUses.Ppi(TargetPpi) }]);
        }
    }
}
