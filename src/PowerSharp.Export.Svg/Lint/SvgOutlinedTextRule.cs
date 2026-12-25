// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;

namespace PowerSharp.Export.Svg.Lint;

/// <summary>PSL2902: text that a browser would not show as the layout has it, so that its glyphs become outlines (spec 29 section 12.3, FR-SVG-069).</summary>
internal sealed class SvgOutlinedTextRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2902", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (SvgTrial.OptionsOf(context).Text == SvgTextMode.Outlines || !SvgTrial.IsWanted(context))
        {
            return;
        }

        SvgWriteLog log = SvgTrial.Write(context);
        if (log.OutlinedRuns > 0)
        {
            context.Report(
                ElementRef.Of(context.Slide),
                "{runs} runs become outlines; their languages: {languages}.",
                [new LintValue("runs", log.OutlinedRuns), new LintValue("languages", log.Languages.Count == 0 ? "not known" : string.Join(", ", log.Languages))]);
        }
    }
}
