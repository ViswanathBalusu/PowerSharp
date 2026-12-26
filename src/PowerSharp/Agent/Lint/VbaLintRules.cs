// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations.Vba;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The lint rules on macros, PSL3301 to PSL3305 (spec 33 section 12.3, FR-VBA-204). They read the source and run nothing. What they find is a heuristic, not a verdict. A damaged project has no
/// finding here; the load reports it.
/// </summary>
internal static class VbaLintRules
{
    /// <summary>Gets the rules in the order of their codes.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new ProjectRule("PSL3301", CheckAutoRun),
        new ProjectRule("PSL3302", CheckCapabilities),
        new ProjectRule("PSL3303", CheckSignature),
        new LinkRule(),
        new TargetRule(),
    ]);

    private static void CheckAutoRun(LintContext context, VbaProject project)
    {
        string[] names = [.. MacroEnumerator.Enumerate(project).Where(static macro => macro.IsAutoRun).Select(static macro => macro.ModuleName + "." + macro.Name)];
        if (names.Length > 0)
        {
            context.Report(
                ElementRef.Deck,
                "{count} procedures: {names}.",
                [new LintValue("count", names.Length), new LintValue("names", PackageRules.List(names))],
                [new RemoveVbaProjectOperation()]);
        }
    }

    private static void CheckCapabilities(LintContext context, VbaProject project)
    {
        IReadOnlyList<MacroFinding> findings = MacroRiskReport.Analyze(project, cancellationToken: context.CancellationToken).Findings;
        if (!findings.Any(static finding => finding.Category == MacroCategory.AutoExec))
        {
            return;
        }

        string[] places =
        [
            .. findings
                .Where(finding => finding.Category != MacroCategory.AutoExec && finding.Severity >= context.Options.Vba.MinCapabilitySeverity)
                .Select(static finding => string.Create(CultureInfo.InvariantCulture, $"{finding.RuleId} at {finding.ModuleName}:{finding.Line}")),
        ];
        if (places.Length > 0)
        {
            context.Report(ElementRef.Deck, "{count} findings: {places}.", [new LintValue("count", places.Length), new LintValue("places", PackageRules.List(places))]);
        }
    }

    private static void CheckSignature(LintContext context, VbaProject project)
    {
        if (project.Signatures.Count == 0 && MacroEnumerator.Enumerate(project) is { Count: > 0 } macros)
        {
            context.Report(ElementRef.Deck, "{count} macros.", [new LintValue("count", macros.Count)]);
        }
    }

    private static void Look(LintContext context, Action<VbaProject?> check)
    {
        try
        {
            _ = VbaProjectAside.Read(
                context.Presentation,
                project =>
                {
                    check(project);
                    return true;
                },
                context.CancellationToken);
        }
        catch (CorruptDocumentException)
        {
            // PSL2103 and the load report tell of it.
        }
    }

    private sealed class ProjectRule(string code, Action<LintContext, VbaProject> check) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new(code, LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            if (PackageViewContributor.HasVbaProject(context.Presentation))
            {
                Look(context, project =>
                {
                    if (project is not null)
                    {
                        check(context, project);
                    }
                });
            }
        }
    }

    private sealed class LinkRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3304", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            Look(context, project =>
            {
                foreach (HyperlinkUse use in MacroHyperlinkResolver.FindUnresolved(context.Presentation, project))
                {
                    ElementRef target = ElementRef.TryOf(use.Container, out ElementRef? reference) ? reference : ElementRef.Deck;
                    context.Report(target, "The macro is {macro}.", [new LintValue("macro", use.Value.MacroName ?? string.Empty)]);
                }
            });
        }
    }

    private sealed class TargetRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3305", LintRuleTarget.Deck);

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
                if (target is DocumentFormat.Pptx or DocumentFormat.Ppsx or DocumentFormat.Potx or DocumentFormat.Odp or DocumentFormat.Otp or DocumentFormat.Fodp)
                {
                    context.Report(ElementRef.Deck, "The format is {format}.", [new LintValue("format", target.ToString())]);
                }
            }
        }
    }
}
