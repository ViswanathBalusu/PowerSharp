// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Lint.Export;

// PSL2709: audio and video, of which a page format shows the poster frame.
internal sealed class MediaNotExportedRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2709", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        MediaFrame[] media = [.. ExportLintSettings.Of(context).ExportedSlides(context.Presentation).SelectMany(static slide => slide.Shapes.Descendants().OfType<MediaFrame>())];
        if (media.Length > 0)
        {
            context.Report(
                ElementRef.Deck,
                "The slides have {videos} videos and {sounds} sounds.",
                [new LintValue("videos", media.Count(static frame => frame.MediaKind == MediaKind.Video)), new LintValue("sounds", media.Count(static frame => frame.MediaKind == MediaKind.Audio))]);
        }
    }
}
