// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Media;

namespace PowerSharp.AgentInterface.Lint.Export;

/// <summary>PSL3003: media that a single page cannot hold, so that it is missing without a network (spec 30 section 12.4, FR-WEB-091).</summary>
internal sealed class OfflineMediaRule : ILintRule
{
    private const double Megabyte = 1024 * 1024;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL3003", LintRuleTarget.Slide, [new("maxEmbeddedMegabytes", 10, 0, 2048, "The greatest size of a media file that a page holds, in megabytes.")]);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        if (settings.HasMediaFiles || !settings.Exports(context.Slide))
        {
            return;
        }

        double most = settings.MaxEmbeddedMediaBytes / Megabyte ?? context.GetThreshold("maxEmbeddedMegabytes");
        foreach (MediaFrame frame in context.Slide.Shapes.Descendants().OfType<MediaFrame>())
        {
            long? length = frame.Source switch
            {
                EmbeddedMedia embedded => embedded.Asset.Length,
                EmbeddedWave wave => wave.Asset.Length,
                _ => null,
            };
            if (frame.Source is LinkedMedia)
            {
                context.Report(ElementRef.Of(frame), "The media file is linked and not in the deck.");
            }
            else if (length is { } bytes && bytes / Megabyte > most)
            {
                context.Report(
                    ElementRef.Of(frame),
                    "The media file has {megabytes} MB, and a page holds up to {maxEmbeddedMegabytes} MB.",
                    [new LintValue("megabytes", Math.Round(bytes / Megabyte, 1)), new LintValue("maxEmbeddedMegabytes", Math.Round(most, 1))]);
            }
        }
    }
}
