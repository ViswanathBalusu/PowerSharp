// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The <c>normalizeRuns</c> operation (spec 11 sections 4.12 and 12.3).</summary>
public sealed record NormalizeRunsOperation() : DeckOperation("normalizeRuns")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>
    /// Gets the names of run properties that do not count when runs are compared, such as <c>language</c>; by default the proofing and smart-tag
    /// marks <c>dirty</c>, <c>spellingError</c>, <c>smartTagClean</c> and <c>smartTagId</c>.
    /// </summary>
    public IReadOnlyList<string>? Ignore { get; init; }

    /// <summary>Gets a value indicating whether runs that look the same join although their declared values differ.</summary>
    public bool MergeEquivalentEffective { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class NormalizeRunsOperations
{
    public static void Validate(NormalizeRunsOperation operation, ValidationContext context)
    {
        TextFormatChecks.Names(context, operation.Ignore, Ignorable(), "/ignore");
        if (TextScopes.Validate(context, operation.Target, operation.Targets, Options(), operation.OverrideLocks) is { } scope)
        {
            TextScopes.CheckLocks(context, scope.Select(static entry => entry.Body).Distinct(), operation.OverrideLocks);
        }
    }

    public static void Apply(NormalizeRunsOperation operation, ApplyContext context)
    {
        RunNormalizationOptions options = operation.Ignore is null
            ? new RunNormalizationOptions { MergeEquivalentEffective = operation.MergeEquivalentEffective }
            : new RunNormalizationOptions
            {
                IgnoredProperties = [.. operation.Ignore.Select(static name => char.ToUpperInvariant(name[0]) + name[1..])],
                MergeEquivalentEffective = operation.MergeEquivalentEffective,
            };
        foreach (IGrouping<TextBody, TextScopeParagraph> body in TextScopes.Resolve(context, operation.Target, operation.Targets, Options()).GroupBy(static entry => entry.Body))
        {
            RunNormalizationResult result = RunNormalizer.Normalize(body.Select(static entry => entry.Paragraph), options);
            if (result.Merged + result.Removed > 0)
            {
                context.ReportChanged(TextTargets.RefOf(body.Key));
            }
        }
    }

    // The notes of the slides belong to the text of the deck; layouts and masters are left to a ref of their own.
    private static TextSearchOptions Options()
    {
        return new TextSearchOptions { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes };
    }

    private static IEnumerable<string> Ignorable()
    {
        return ["dirty", "spellingError", "smartTagClean", "smartTagId", "language", "alternateLanguage", "noProof", "bookmark", "kerningMinSize"];
    }
}
