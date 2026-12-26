// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL2104: a save as Strict drops content that only Transitional can hold (spec 21 section 12.4, FR-PPTX-303). A save is Strict without being asked when the source is, so the rule looks at
/// such decks only, and only when a target is of the PPTX family. It takes what would be dropped from a save that keeps nothing.
/// </summary>
internal sealed class StrictCompatibilityRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2104", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        if (presentation.SourceConformance != OoxmlConformance.Strict || context.Options.TargetFormats?.Any(PptxVariants.IsPptxFamily) == false)
        {
            return;
        }

        IReadOnlyList<(string PartName, string Construct)> lost = PptxPresentationSaver.FindStrictContent(
            presentation, new SaveOptions { Limits = context.Options.Limits, TimeProvider = context.Options.TimeProvider }, context.CancellationToken);
        if (lost.Count > 0)
        {
            string[] constructs = [.. lost.Select(static item => item.Construct).Distinct(StringComparer.Ordinal)];
            DocumentFormat format = presentation.SourceFormat ?? DocumentFormat.Pptx;
            context.Report(
                ElementRef.Deck,
                "It would drop {items} items: {constructs}. Save with the request {saveRequest}.",
                [
                    new LintValue("items", lost.Count), new LintValue("constructs", PackageRules.List(constructs)),
                    new LintValue("saveRequest", new PptxSaveRequest { Format = format, Conformance = OoxmlConformance.Transitional }.ToJson()),
                ]);
        }
    }
}
