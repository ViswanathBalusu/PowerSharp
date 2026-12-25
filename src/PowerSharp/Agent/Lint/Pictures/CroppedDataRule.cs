// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Lint.Pictures;

/// <summary>PSL1405: a large image of which a picture shows less than half (spec 14 section 12.4).</summary>
internal sealed class CroppedDataRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1405",
        LintRuleTarget.Slide,
        [
            new("visibleFraction", 0.5, 0, 1, "The visible part of the image below which the cut-off data counts."),
            new("minBytes", 1024 * 1024, 0, 1e12, "The size above which the image counts."),
        ]);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, _, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame?.Image is not { } shown
                || frame.Fill.SourceRect is not { } crop
                || context.Presentation.Images.FindForUse(shown) is not { } image
                || image.ByteLength <= context.GetThreshold("minBytes"))
            {
                continue;
            }

            double width = Math.Max(1 - Inset(crop.Left) - Inset(crop.Right), 0);
            double height = Math.Max(1 - Inset(crop.Top) - Inset(crop.Bottom), 0);
            double visible = width * height;
            if (visible >= context.GetThreshold("visibleFraction"))
            {
                continue;
            }

            var delete = new CropImageOperation
            {
                Target = target.ToString(),
                Crop = new CropJson { Left = crop.Left.ToFraction(), Top = crop.Top.ToFraction(), Right = crop.Right.ToFraction(), Bottom = crop.Bottom.ToFraction() },
                DeleteCroppedAreas = true,
            };
            context.Report(target, "{visible} of the image is visible.", [new LintValue("visible", Math.Round(visible, 3))], [delete]);
        }
    }

    // A negative inset adds space around the image and hides nothing.
    private static double Inset(Ratio inset)
    {
        return Math.Max(inset.ToFraction(), 0);
    }
}
