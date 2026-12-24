// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Agents;

/// <summary>Which findings are asked for (FR-AGT-170).</summary>
public sealed record LintQuery
{
    /// <summary>The most findings of one part of the list.</summary>
    public const int MaxLimit = 200;

    /// <summary>Gets the slide that the findings are about, or <see langword="null"/> for the whole deck.</summary>
    public ElementRef? Slide { get; init; }

    /// <summary>Gets the severity of the findings, or <see langword="null"/> for all of them.</summary>
    public DiagnosticSeverity? Severity { get; init; }

    /// <summary>Gets how many findings are left out from the start of the list.</summary>
    public int Offset { get; init; }

    /// <summary>Gets the most findings, from 1 to <see cref="MaxLimit"/>.</summary>
    public int Limit { get; init; } = 50;
}

/// <summary>A finding, and what its rule is about.</summary>
/// <param name="Finding">The finding. Its message can quote the deck; its suggested operations are made for <see cref="LintPage.DeckVersion"/>.</param>
/// <param name="Title">The text of the rule, in which nothing comes from the deck.</param>
public sealed record LintItem(LintFinding Finding, string Title);

/// <summary>A part of the findings of a deck: the most severe first, and slide by slide.</summary>
/// <param name="DeckVersion">The version of the deck that was checked.</param>
/// <param name="Total">How many findings have the severity that was asked for.</param>
/// <param name="Counts">How many there are of each severity, on the slide or in the deck that was asked for.</param>
/// <param name="IsIncomplete">Whether the check was given up because it took too much.</param>
/// <param name="Findings">The findings of this part.</param>
public sealed record LintPage(long DeckVersion, int Total, LintCounts Counts, bool IsIncomplete, IReadOnlyList<LintItem> Findings);
