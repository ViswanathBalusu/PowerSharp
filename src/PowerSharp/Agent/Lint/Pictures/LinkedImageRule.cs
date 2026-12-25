// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface.Lint.Pictures;

/// <summary>PSL1402: a picture depends on a linked external image (spec 14 section 12.4); <c>embedLinkedImages</c> ends that.</summary>
internal sealed class LinkedImageRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1402", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((ElementRef target, Formatting.PictureFill fill, _) in PictureUses.OfSlide(context.Slide))
        {
            if (fill.Blip.Link is not null)
            {
                context.Report(target, suggestedOps: [new Operations.Pictures.EmbedLinkedImagesOperation { Scope = [target.ToString()] }]);
            }
        }
    }
}
