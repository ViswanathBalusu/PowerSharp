// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Lint.Writing;

// PSL1105: runs that could be one.
internal sealed class FragmentedRunsRule : ILintRule
{
    private const string Runs = "minRuns";

    private static readonly RunPropertiesComparer s_comparer = RunPropertiesComparer.Ignoring(RunNormalizationOptions.Default.IgnoredProperties);

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1105",
        LintRuleTarget.Slide,
        [new LintThreshold(Runs, 4, 2, 1_000, "The number of adjacent runs of equal formatting that is a finding.")]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold(Runs);
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            int longest = 0;
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                int length = 0;
                Run? previous = null;
                foreach (InlineItem item in paragraph.Items)
                {
                    var run = item as Run;
                    length = run is null ? 0 : previous is not null && s_comparer.Equals(previous.Properties, run.Properties) ? length + 1 : 1;
                    previous = run;
                    longest = Math.Max(longest, length);
                }
            }

            if (longest >= minimum)
            {
                var reference = ElementRef.Of(body);
                context.Report(
                    reference,
                    FormattableString.Invariant($"{longest} runs in a row are formatted alike."),
                    suggestedOps: [new NormalizeRunsOperation { Target = reference.ToString() }]);
            }
        }
    }
}

// PSL1107: a file that shrinks its text a lot to make it fit.
internal sealed class ShrunkTextRule : ILintRule
{
    private const string Scale = "minScale";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1107",
        LintRuleTarget.Slide,
        [new LintThreshold(Scale, 70, 1, 100, "The least declared autofit font scale, in percent, that is no finding.")]);

    public void Check(LintContext context)
    {
        double minimum = context.GetThreshold(Scale);
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            if (body.Properties.Autofit is Autofit.Normal { FontScale: { } scale } && scale.Percent < minimum)
            {
                context.Report(ElementRef.Of(body), FormattableString.Invariant($"The text is shrunk to {scale.Percent:0.#} %."));
            }
        }
    }
}
