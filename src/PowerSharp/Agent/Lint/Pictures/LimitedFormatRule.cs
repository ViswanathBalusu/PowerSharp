// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.AgentInterface.Lint.Pictures;

/// <summary>PSL1407: an image in a format that PowerPoint may not display (spec 14 section 12.4).</summary>
internal sealed class LimitedFormatRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1407", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, Formatting.PictureFill fill, _) in PictureUses.OfSlide(context.Slide))
        {
            if (fill.Blip.Image is not { } shown || context.Presentation.Images.FindForUse(shown) is not { } image)
            {
                continue;
            }

            ImageFormat format = image.Format;
            bool convertible = format is ImageFormat.WebP or ImageFormat.Avif or ImageFormat.Heic or ImageFormat.JpegXl;
            if (convertible || format is ImageFormat.JpegXr or ImageFormat.Pict)
            {
                // JPEG XR has no decoder, and PICT is a vector format that is drawn but not converted.
                context.Report(
                    target,
                    "The format is {format}.",
                    [new LintValue("format", format.ToString())],
                    convertible ? [new CompressImagesOperation { Scope = [target.ToString()], TranscodeIncompatible = true }] : null);
            }
        }
    }
}
