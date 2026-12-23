// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Images;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL1406: an image that the materializer cannot decode (spec 14 section 12.4).</summary>
internal sealed class UndecodableImageRule : ILintRule
{
    private static readonly ImageProcessingService s_images = new();

    public LintRuleDescriptor Descriptor { get; } = new("PSL1406", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        var known = new Dictionary<PresentationImage, bool>();
        foreach ((ElementRef target, PictureFill fill, _) in PictureUses.OfSlide(context.Slide))
        {
            // Missing data is PSL1401.
            if ((fill.Blip.Image ?? fill.Blip.SvgImage) is not { } reference
                || context.Presentation.Images.FindForUse(reference) is not { ByteLength: > 0 } image)
            {
                continue;
            }

            if (!known.TryGetValue(image, out bool decodes))
            {
                decodes = Decodes(image, context);
                known.Add(image, decodes);
            }

            if (!decodes)
            {
                context.Report(target);
            }
        }
    }

    private static bool Decodes(PresentationImage image, LintContext context)
    {
        try
        {
            _ = s_images.ValidateDecodable(image.ReadAllBytes(), context.CancellationToken);
            return true;
        }
        catch (PowerSharpException)
        {
            return false;
        }
    }
}
