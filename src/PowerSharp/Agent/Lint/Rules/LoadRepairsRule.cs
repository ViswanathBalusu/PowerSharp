// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL2103: the load repaired the file (spec 21 section 12.4, FR-PPTX-303), with one finding for each repair of <see cref="LoadReport.Repairs"/>. What PSL0601 and PSL0602 say of the package
/// is not said again.
/// </summary>
internal sealed class LoadRepairsRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2103", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        foreach (LoadRepair repair in context.Presentation.LoadReport.Repairs)
        {
            if (repair.Code != DiagnosticDescriptors.UnreachablePartDropped.Code)
            {
                context.Report(
                    ElementRef.Deck,
                    "{code} ({name}) in {part}, {occurrences} times.",
                    [new LintValue("code", repair.Code.Value), new LintValue("name", repair.Name), new LintValue("part", repair.PartName), new LintValue("occurrences", repair.Occurrences)]);
            }
        }
    }
}
