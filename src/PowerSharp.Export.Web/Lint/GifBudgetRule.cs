// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Lint;

/// <summary>PSL3005: a GIF file that would have more frames or bytes than viewers and mail programs take well (spec 30 section 12.4, FR-WEB-347).</summary>
internal sealed class GifBudgetRule : ILintRule
{
    // What a pixel takes after the compression, roughly: in the first frame of a slide, and in the later ones, which have only what changed.
    private const double FirstFrameBytesPerPixel = 0.3;
    private const double LaterFrameBytesPerPixel = 0.05;
    private const double Megabyte = 1024 * 1024;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3005",
        LintRuleTarget.Deck,
        [new("maxMegabytes", 25, 1, 2048, "The greatest estimated size that is not reported, in megabytes."), new("maxFrames", 3000, 1, 1_000_000, "The greatest number of frames that is not reported.")]);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        GifExportOptions options = settings.Options as GifExportOptions ?? new GifExportOptions();
        FrameGenerationOptions frames = GifFramePlanner.ToFrameOptions(options);
        ElementRef[] exported = [.. settings.ExportedSlides(context.Presentation).Select(static slide => ElementRef.Of(slide))];
        if (exported.Length == 0)
        {
            return;
        }

        int slides = exported.Length;
        long count = 0;
        foreach (SlideAnimationPlayer player in FrameGenerator.CreatePlayers(context.Presentation, frames with { Pages = ExportPageSelection.FromRefs(exported), IncludeHiddenSlides = true }))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            using (player)
            {
                count += 1 + (long)Math.Ceiling(player.Settled * frames.FramesPerSecond / 1000);
            }
        }

        PixelSize size = GifFramePlanner.GetFrameSize(context.Presentation, options);
        double megabytes = (double)size.Width * size.Height * ((slides * FirstFrameBytesPerPixel) + ((count - slides) * LaterFrameBytesPerPixel)) / Megabyte;
        if (count > context.GetThreshold("maxFrames") || megabytes > context.GetThreshold("maxMegabytes"))
        {
            context.Report(
                ElementRef.Deck,
                "The file would have about {frames} frames and {megabytes} MB.",
                [new LintValue("frames", count), new LintValue("megabytes", Math.Round(megabytes, 1))]);
        }
    }
}
