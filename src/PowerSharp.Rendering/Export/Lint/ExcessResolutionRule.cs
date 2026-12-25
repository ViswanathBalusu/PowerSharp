// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL2705: a picture with more pixels than the file keeps, with what making it smaller saves (spec 27 section 12.5, FR-PDF-488).</summary>
internal sealed class ExcessResolutionRule : ILintRule
{
    // Exporters leave a picture that is only a little finer as it is.
    private const double Tolerance = 1.1;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL2705", LintRuleTarget.Slide, [new("sufficientResolution", 300, 36, 2400, "The pixels per inch that the exported file keeps.")]);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        double enough = settings.SufficientResolution ?? context.GetThreshold("sufficientResolution");
        if (enough <= 0 || !settings.Exports(context.Slide))
        {
            return;
        }

        foreach ((ElementRef target, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame is null
                || EffectiveResolution.Of(frame).Ppi is not { } ppi
                || !(double.IsFinite(ppi) && ppi > enough * Tolerance)
                || frame.Image is not { } reference
                || context.Presentation.Images.FindForUse(reference) is not { } image)
            {
                continue;
            }

            // The size of a compressed picture goes about with the number of its pixels.
            double kept = enough / ppi;
            context.Report(
                target,
                "The picture has {ppi} pixels per inch and the file keeps {sufficientResolution}, which saves about {kilobytes} KB.",
                [
                    new LintValue("ppi", Math.Round(ppi)),
                    new LintValue("sufficientResolution", Math.Round(enough)),
                    new LintValue("kilobytes", Math.Round(image.ByteLength * (1 - (kept * kept)) / 1024)),
                ]);
        }
    }
}
