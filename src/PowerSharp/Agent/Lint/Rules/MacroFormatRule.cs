// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL2101: the deck has macros and a target format has none, so that a save drops them (spec 21 section 12.4, FR-PPTX-303). The targets are those of
/// <see cref="LintOptions.TargetFormats"/>, or the format of the source when there are none.
/// </summary>
internal sealed class MacroFormatRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2101", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        if (!PackageViewContributor.HasVbaProject(presentation))
        {
            return;
        }

        IReadOnlyList<DocumentFormat> targets = context.Options.TargetFormats ?? (presentation.SourceFormat is { } source ? [source] : []);
        foreach (DocumentFormat target in targets.Distinct())
        {
            if (With(target) is { } better)
            {
                context.Report(
                    ElementRef.Deck,
                    "A save as {format} drops the macros. Save with the request {saveRequest}.",
                    [new LintValue("format", PptxSaveFormats.NameOf(target)!), new LintValue("saveRequest", new PptxSaveRequest { Format = better }.ToJson())]);
            }
        }
    }

    // The format with macros that is otherwise the same.
    private static DocumentFormat? With(DocumentFormat format)
    {
        return format switch
        {
            DocumentFormat.Pptx => DocumentFormat.Pptm,
            DocumentFormat.Ppsx => DocumentFormat.Ppsm,
            DocumentFormat.Potx => DocumentFormat.Potm,
            _ => null,
        };
    }
}
