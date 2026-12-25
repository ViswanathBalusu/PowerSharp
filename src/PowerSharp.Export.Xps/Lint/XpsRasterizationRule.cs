// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps.Lint;

/// <summary>
/// PSL2801: what becomes an image because XPS has no form for it (spec 28 section 12.3, FR-XPS-112). The rule writes the slide to nowhere with small images, so it counts what the exporter counts.
/// </summary>
internal sealed class XpsRasterizationRule : ILintRule
{
    // With this resolution a pixel is a square point.
    private const float PointsPerInch = 72f;

    public LintRuleDescriptor Descriptor { get; } = new("PSL2801", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        if (settings.SkipsTrials || !settings.Exports(context.Slide))
        {
            return;
        }

        XpsExportOptions options = settings.Options as XpsExportOptions ?? new XpsExportOptions();
        var slide = ElementRef.Of(context.Slide);
        using var file = new MemoryStream();
        XpsExportResult result = context.Presentation.SaveAsXps(
            file,
            options with
            {
                Pages = ExportPageSelection.FromRefs([slide]) with { IncludeHidden = true },
                Layout = SlidePageLayout.Default,
                Images = options.Images with { RasterIslandDpi = PointsPerInch },
                Thumbnail = null,
                Runtime = new ExportRuntimeOptions { Limits = options.Runtime.Limits },
            },
            context.CancellationToken);
        if (result.Statistics.RasterIslands == 0)
        {
            return;
        }

        SlideSize size = context.Presentation.SlideSize;
        double share = result.Statistics.RasterIslandPixels / (size.Width.ToPoints() * size.Height.ToPoints());
        context.Report(
            slide,
            "{images} parts, {percent} percent of the slide, become images.",
            [new LintValue("images", result.Statistics.RasterIslands), new LintValue("percent", Math.Clamp(Math.Round(share * 100), 1, 100))]);
    }
}
