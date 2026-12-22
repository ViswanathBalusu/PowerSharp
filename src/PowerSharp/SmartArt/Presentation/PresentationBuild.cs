// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.SmartArt;

/// <summary>What <see cref="PresentationTreeBuilder"/> gives.</summary>
/// <param name="Root">The instance of the root layout node, or <see langword="null"/> when a limit was broken or the model has no document point.</param>
/// <param name="Limit">The limit that stopped the build (PS1808).</param>
/// <param name="StoppedCycles">The number of <c>forEach</c> elements whose reference cycle was stopped (PS1811).</param>
/// <param name="UnreadableConditions">The number of <c>if</c> elements that could not be evaluated and count as false (PS1810).</param>
internal sealed record PresentationBuild(PresentationInstance? Root, DiagramLimit? Limit, int StoppedCycles, int UnreadableConditions)
{
    /// <summary>Gets every instance, a parent before its children and siblings in order; empty without a root.</summary>
    internal IReadOnlyList<PresentationInstance> Instances { get; init; } = [];

    /// <summary>Reports what stopped the build, a cycle in it or a condition that could not be evaluated.</summary>
    internal void Report(DiagnosticsReporter diagnostics, DiagnosticLocation location, string deduplicationKey)
    {
        if (StoppedCycles > 0)
        {
            diagnostics.Report(DiagnosticDescriptors.ForEachRefCycleWasStopped, location, deduplicationKey: deduplicationKey + ":PS1811");
        }

        if (UnreadableConditions > 0)
        {
            diagnostics.Report(DiagnosticDescriptors.UnknownOrUnsupportedDefinitionFeature, location, deduplicationKey: deduplicationKey + ":PS1810");
        }

        if (Limit is { } limit)
        {
            diagnostics.Report(
                DiagnosticDescriptors.SmartArtLimitWasExceeded,
                location,
                [new KeyValuePair<string, string>("limit", limit.Name), new KeyValuePair<string, string>("value", limit.Value.ToString(CultureInfo.InvariantCulture))],
                deduplicationKey + ":PS1808");
        }
    }
}
