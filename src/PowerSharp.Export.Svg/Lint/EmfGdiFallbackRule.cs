// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Lint;

/// <summary>PSL2903: transparent, blended or gradient content that the GDI records of a metafile have as images (spec 29 section 12.3, FR-SVG-155).</summary>
internal sealed class EmfGdiFallbackRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2903", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        EmfExportOptions options = (ExportLintSettings.Of(context).Options as EmfDeckOptions)?.Emf ?? EmfExportOptions.Default;
        if (options.Mode == EmfMode.EmfPlusOnly || !SvgTrial.IsWanted(context))
        {
            return;
        }

        using var file = new MemoryStream();
        EmfExportResult result = context.Slide.SaveAsEmf(
            file, options with { RasterIslandDpi = SvgTrial.Dpi, Runtime = new ExportRuntimeOptions { Limits = options.Runtime.Limits } }, context.CancellationToken);
        if (result.RasterIslands > 0)
        {
            context.Report(ElementRef.Of(context.Slide), "{images} parts become images.", [new LintValue("images", result.RasterIslands)]);
        }
    }
}
