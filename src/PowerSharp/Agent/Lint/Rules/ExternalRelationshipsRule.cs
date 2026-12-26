// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL2105: what the deck refers to outside itself: linked files and web addresses (spec 21 section 12.4, FR-PPTX-303). It has one finding, which counts them and names the first targets, for
/// a deck can have thousands of links; <c>GetExternalResources</c> and the <c>package</c> object of DeckView say where they are.
/// </summary>
internal sealed class ExternalRelationshipsRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL2105", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        ExternalResourceInfo[] external = [.. context.Presentation.GetExternalResources()];
        if (external.Length > 0)
        {
            string[] targets = [.. external.Select(static item => ResourceOperationTargets.Shown(item.Target)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            context.Report(
                ElementRef.Deck,
                "{links} hyperlinks and {files} linked files: {targets}.",
                [
                    new LintValue("links", external.Count(static item => item.IsHyperlink)), new LintValue("files", external.Count(static item => !item.IsHyperlink)),
                    new LintValue("targets", PackageRules.List(targets)),
                ]);
        }
    }
}
