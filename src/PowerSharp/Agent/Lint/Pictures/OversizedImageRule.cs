// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;

namespace PowerSharp.AgentInterface.Lint.Pictures;

/// <summary>PSL1403: an image with far more pixels or bytes than its pictures need (spec 14 section 12.4).</summary>
internal sealed class OversizedImageRule : ILintRule
{
    private const double Mebibyte = 1024 * 1024;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1403",
        LintRuleTarget.Slide,
        [
            new("targetPpi", 220, 36, 1200, "The resolution that pictures are meant for, in pixels per inch."),
            new("ppiFactor", 2, 1, 100, "How far above the target the effective resolution may be."),
            new("minBytes", Mebibyte, 0, 1e12, "The size above which too high a resolution counts."),
            new("maxBytes", 10 * Mebibyte, 0, 1e12, "The size above which any image counts."),
        ]);

    public void Check(LintContext context)
    {
        double target = context.GetThreshold("targetPpi");
        foreach ((ElementRef reference, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame?.Image is not { } shown || context.Presentation.Images.FindForUse(shown) is not { } image)
            {
                continue;
            }

            double? ppi = EffectiveResolution.Of(frame).Ppi;
            bool tooSharp = ppi > target * context.GetThreshold("ppiFactor") && image.ByteLength > context.GetThreshold("minBytes");
            if (!tooSharp && !(image.ByteLength > context.GetThreshold("maxBytes")))
            {
                continue;
            }

            var values = new List<LintValue> { new("bytes", image.ByteLength) };
            if (ppi is { } measured)
            {
                values.Add(new LintValue("ppi", System.Math.Round(measured)));
            }

            var compress = new CompressImagesOperation { Scope = [reference.ToString()], TargetPpi = PictureUses.Ppi((int)target) };
            context.Report(reference, ppi is null ? "The image has {bytes} bytes." : "The image has {bytes} bytes and {ppi} pixels per inch.", values, [compress]);
        }
    }
}
