// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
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

    // The bytes of an image never change, and decoding takes longer than all other rules together.
    private static readonly ConditionalWeakTable<PresentationImage, StrongBox<bool>> s_known = [];

    public LintRuleDescriptor Descriptor { get; } = new("PSL1406", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, PictureFill fill, _) in PictureUses.OfSlide(context.Slide))
        {
            // Missing data is PSL1401.
            if ((fill.Blip.Image ?? fill.Blip.SvgImage) is not { } reference
                || context.Presentation.Images.FindForUse(reference) is not { ByteLength: > 0 } image)
            {
                continue;
            }

            if (!s_known.TryGetValue(image, out StrongBox<bool>? decodes))
            {
                decodes = s_known.GetOrAdd(image, new StrongBox<bool>(Decodes(image, context)));
            }

            if (!decodes.Value)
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
