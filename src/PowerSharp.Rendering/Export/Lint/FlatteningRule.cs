// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Graphics;

namespace PowerSharp.Rendering.Lint;

/// <summary>PSL2702: the transparent parts of a slide, which a PDF/A-1 file has as opaque images (spec 27 section 12.5, FR-PDF-102).</summary>
internal sealed class FlatteningRule(ILayoutMeasurement measurement) : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2702", LintRuleTarget.Slide, requiresLayout: true);

    public void Check(LintContext context)
    {
        if (!ExportLintSettings.Of(context).Exports(context.Slide))
        {
            return;
        }

        // Another service than ours measures without a drawing.
        LayoutMeasurement? temporary = measurement is LayoutMeasurement ? null : new LayoutMeasurement(null, FontResolutionRules.GetFonts(context, measurement));
        try
        {
            DisplayList page = (temporary ?? (LayoutMeasurement)measurement).GetDisplayList(context.Slide, context.CancellationToken);
            (int count, double share) = new TransparencyScan(page, context.Presentation).Measure(context.CancellationToken);
            if (count > 0)
            {
                context.Report(
                    ElementRef.Of(context.Slide),
                    "{regions} transparent regions, {percent} percent of the slide, become images.",
                    [new LintValue("regions", count), new LintValue("percent", Math.Max(1, Math.Round(share * 100)))]);
            }
        }
        finally
        {
            temporary?.Dispose();
        }
    }
}
