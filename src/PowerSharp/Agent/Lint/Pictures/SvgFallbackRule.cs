// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;

namespace PowerSharp.AgentInterface.Lint.Pictures;

/// <summary>PSL1404: an SVG picture whose raster fallback is missing or too small (spec 14 section 12.4).</summary>
internal sealed class SvgFallbackRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1404",
        LintRuleTarget.Slide,
        [new("minFraction", 0.5, 0, 1, "The part of the displayed size at 96 DPI that the fallback needs.")]);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            // The collection is only asked about a picture that names an image: asking creates it.
            if (frame?.Fill.Blip.SvgImage is not { } vector || context.Presentation.Images.FindForUse(vector) is not { } svg || PictureUses.DisplayedPixels(frame) is not { } shown)
            {
                continue;
            }

            PresentationImage? fallback = frame.Image is { } reference ? context.Presentation.Images.FindForUse(reference) : null;
            double fraction = context.GetThreshold("minFraction");
            bool usable = fallback is { Info: { PixelWidth: > 1 or 0, PixelHeight: > 1 or 0 } info }
                && info.PixelWidth >= shown.Width * fraction
                && info.PixelHeight >= shown.Height * fraction;
            if (usable)
            {
                continue;
            }

            // Twice the intrinsic size, more when the picture shows the image larger than that; the operation takes at most 4.
            double intrinsic = SvgImage.FromBytes(svg.ReadAllBytes()).IntrinsicSize is { } size ? size.Width.Emu / 9525.0 : 0;
            double scale = intrinsic > 0 ? Math.Clamp(Math.Ceiling(shown.Width / intrinsic), 2, 4) : 2;
            context.Report(target, suggestedOps: [new RefreshSvgFallbacksOperation { Scope = [target.ToString()], Scale = scale }]);
        }
    }
}
