// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The lint rules of the package that a deck was read from, PSL0601 to PSL0603 (spec 06 section 12.3, FR-PKG-502). A deck that was created, or read from another format, has nothing for
/// the first two.
/// </summary>
internal static class PackageRules
{
    /// <summary>How many names a message lists; the count says how many there are.</summary>
    internal const int MaxListed = 10;

    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new OrphanRule(), new PackageRepairRule(), new SignatureRule()]);

    /// <summary>Lists the first names of many.</summary>
    /// <param name="names">The names, which come from the file.</param>
    /// <returns>The text for a <see cref="LintValue"/>, which makes it safe to show.</returns>
    internal static string List(IReadOnlyCollection<string> names)
    {
        string listed = string.Join(", ", names.Take(MaxListed));
        return names.Count > MaxListed ? listed + ", ..." : listed;
    }

    private sealed class OrphanRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0601", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            string[] parts = [.. (context.Presentation.SourcePackage?.Content?.Tracker?.Parts ?? []).Where(static part => !part.IsReachable).Select(static part => part.Name.Value).Order(StringComparer.Ordinal)];
            if (parts.Length > 0)
            {
                context.Report(ElementRef.Deck, "{parts} parts of the file are not used and a save leaves them out: {names}.", [new LintValue("parts", parts.Length), new LintValue("names", List(parts))]);
            }
        }
    }

    private sealed class PackageRepairRule : ILintRule
    {
        private const string Family = "PS06";

        public LintRuleDescriptor Descriptor { get; } = new("PSL0602", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            // The report of a deck that is edited is still that of its load.
            foreach (DiagnosticSummaryEntry entry in context.Presentation.LoadDiagnostics.Entries)
            {
                if (entry.Severity >= DiagnosticSeverity.Warning && entry.Code.Value.StartsWith(Family, StringComparison.Ordinal))
                {
                    context.Report(ElementRef.Deck, "{code} was found {count} times.", [new LintValue("code", entry.Code.Value), new LintValue("count", entry.Count)]);
                }
            }
        }
    }

    private sealed class SignatureRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL0603", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            Presentation presentation = context.Presentation;
            if (presentation.LoadedVersion is not null && !presentation.IsContentAsLoaded && PackageViewContributor.IsSigned(presentation))
            {
                context.Report(ElementRef.Deck);
            }
        }
    }
}
