// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Writer;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The lint rules PSL2201 to PSL2203, which say what a deck loses in the formats of PowerPoint 97 to 2003 among <see cref="LintOptions.TargetFormats"/> (spec 22 section 12.3,
/// FR-PPT-504). They take it from <see cref="PptConversionPlanner"/>, so a finding is what a save without layout services would report. The plan is made once in a run.
/// </summary>
internal static class PptTargetLintRules
{
    private const string LevelFeature = "text.level";
    private const string MediaFeature = "media";
    private const string MinSeverity = "minSeverity";
    private const string MinParagraphs = "minParagraphs";

    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new Rule(
            "PSL2201",
            [new LintThreshold(MinSeverity, (double)LossSeverity.Major, (double)LossSeverity.Info, (double)LossSeverity.DataLoss, "The lowest severity of a loss that is reported: 0 info, 1 minor, 2 major, 3 data loss.")],
            Losses),
        new Rule("PSL2202", [new LintThreshold(MinParagraphs, 1, 1, 1_000_000, "How many paragraphs of a shape have to be deeper than level 5.")], DeepLevels),
        new Rule("PSL2203", [], Media),
    ]);

    private static void Losses(LintContext context, IReadOnlyList<ConversionLoss> losses)
    {
        double least = context.GetThreshold(MinSeverity);
        foreach (ConversionLoss loss in losses)
        {
            if ((double)loss.Severity >= least)
            {
                context.Report(
                    loss.Target ?? ElementRef.Deck,
                    "The feature {feature} is {action} ({code}, {lossSeverity}, {occurrences} times).",
                    [
                        new LintValue("feature", loss.Feature), new LintValue("action", loss.Action), new LintValue("code", loss.Code),
                        new LintValue("lossSeverity", JsonNamingPolicy.CamelCase.ConvertName(loss.Severity.ToString())), new LintValue("occurrences", loss.Occurrences),
                    ]);
            }
        }
    }

    private static void DeepLevels(LintContext context, IReadOnlyList<ConversionLoss> losses)
    {
        double least = context.GetThreshold(MinParagraphs);
        foreach (ConversionLoss loss in losses)
        {
            if (loss.Feature == LevelFeature && loss.Occurrences >= least)
            {
                context.Report(loss.Target ?? ElementRef.Deck, "{paragraphs} paragraphs are {action}.", [new LintValue("paragraphs", loss.Occurrences), new LintValue("action", loss.Action)]);
            }
        }
    }

    private static void Media(LintContext context, IReadOnlyList<ConversionLoss> losses)
    {
        foreach (ConversionLoss loss in losses)
        {
            if (loss.Feature == MediaFeature)
            {
                context.Report(loss.Target ?? ElementRef.Deck, "The media is {action}.", [new LintValue("action", loss.Action)]);
            }
        }
    }

    private sealed class Rule(string code, LintThreshold[] thresholds, Action<LintContext, IReadOnlyList<ConversionLoss>> check) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(code, LintRuleTarget.Deck, thresholds);

        public void Check(LintContext context)
        {
            // The three formats have the same records, so one plan stands for all of them.
            DocumentFormat? format = context.Options.TargetFormats?.FirstOrDefault(static format => format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot);
            if (format is DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot)
            {
                check(context, context.GetShared("ppt.losses", () => Plan(context, format.Value)));
            }
        }

        private static List<ConversionLoss> Plan(LintContext context, DocumentFormat format)
        {
            var options = new SaveOptions { Limits = context.Options.Limits, TimeProvider = context.Options.TimeProvider };
            var seen = new HashSet<(string Code, string Feature, ElementRef? Target)>();
            PptConversionPlan plan = PptConversionPlanner.Default.Plan(context.Presentation, options.Ppt, format, options, null, context.CancellationToken);
            return [.. plan.ElementLosses.Where(loss => seen.Add((loss.Code, loss.Feature, loss.Target)))];
        }
    }
}
