// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.Pictures;

namespace PowerSharp.AgentInterface.Lint.Style;

/// <summary>PSL1008: a picture fill or background that is only linked, so there is nothing to draw. The library follows no link.</summary>
internal sealed class UnresolvedLinkedImageRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1008", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, Formatting.PictureFill fill, PictureFrame? frame) in PictureUses.OfSlide(context.Slide))
        {
            if (frame is null && fill.Blip.Link is not null && fill.Blip.Image is null)
            {
                context.Report(target);
            }
        }
    }
}
