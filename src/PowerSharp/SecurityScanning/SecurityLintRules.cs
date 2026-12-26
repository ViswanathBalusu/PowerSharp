// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Package;

namespace PowerSharp.SecurityScanning;

/// <summary>
/// The lint rules of the security scan (FR-ENH-202, FR-ENH-912): PSL4030 to PSL4034. Each rule runs the one check that finds its code and suggests <c>sanitizeDocument</c>
/// with the category of the finding. The messages name places, schemes, hosts and file types, never source code or payloads.
/// </summary>
internal static class SecurityLintRules
{
    /// <summary>Gets the rules in the order of their codes.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new Rule("PSL4030", SecurityCheck.Macros),
        new Rule("PSL4031", SecurityCheck.EmbeddedObjects),
        new Rule("PSL4032", SecurityCheck.ExternalLinks),
        new Rule("PSL4033", SecurityCheck.Hyperlinks),
        new Rule("PSL4034", SecurityCheck.Hyperlinks),
    ]);

    private sealed class Rule(string code, SecurityCheck check) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(code, LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            SecurityScanReport report = context.Presentation.ScanSecurity(new ScanOptions { Checks = [check] }, context.CancellationToken);
            foreach (SecurityFinding finding in report.Findings)
            {
                if (finding.RuleId != Descriptor.Id)
                {
                    continue;
                }

                // The text of the finding is a value, so that braces in a name of the file are no placeholders.
                string what = finding.Message[Descriptor.Info.MessageTemplate.Length..].Trim();
                LintValue[] values = [.. finding.Values, new LintValue("finding", what)];
                IReadOnlyList<DeckOperation>? fix = finding.SanitizeCategory is { } category
                    ? [new SanitizeDocumentOperation { Categories = [SanitizeDocumentOperations.NameOf(category)] }]
                    : null;
                context.Report(finding.Refs.Count > 0 ? finding.Refs[0] : ElementRef.Deck, "{finding}", values, fix);
            }
        }
    }
}
