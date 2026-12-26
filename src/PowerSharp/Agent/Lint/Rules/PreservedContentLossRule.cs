// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL2102: the deck keeps content of its file that PowerSharp does not model, and a target of <see cref="LintOptions.TargetFormats"/> outside the PPTX family drops it (spec 21 section
/// 12.4, FR-PPTX-303). It has one finding for each target with the counts by kind.
/// </summary>
internal sealed class PreservedContentLossRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2102", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        DocumentFormat[] targets = [.. (context.Options.TargetFormats ?? []).Where(static format => format != DocumentFormat.Unknown && !PptxVariants.IsPptxFamily(format)).Distinct()];
        if (targets.Length == 0 || context.Presentation.PreservedContent is not { IsEmpty: false } content)
        {
            return;
        }

        List<string> kinds = [.. content.Items
            .GroupBy(static item => item.Kind)
            .OrderBy(static group => group.Key)
            .Select(static group => FormattableString.Invariant($"{group.Count()} {JsonNamingPolicy.CamelCase.ConvertName(group.Key.ToString())}"))];
        if (content.Parts.Count > 0)
        {
            kinds.Add(FormattableString.Invariant($"{content.Parts.Count} part"));
        }

        foreach (DocumentFormat target in targets)
        {
            context.Report(
                ElementRef.Deck,
                "A save as {format} drops {items} items: {kinds}.",
                [
                    new LintValue("format", JsonNamingPolicy.CamelCase.ConvertName(target.ToString())), new LintValue("items", content.Items.Count + content.Parts.Count),
                    new LintValue("kinds", string.Join(", ", kinds)),
                ]);
        }
    }
}
