// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using DiagnosticDescriptors = PowerSharp.Rendering.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Reports what the scaling of the axes of one chart left out or ignored.</summary>
internal static class AxisDiagnostics
{
    /// <summary>Reports PS1702 for values that logarithmic axes do not show, and PS1704 for fixed bounds that were ignored.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="location">The location of the chart.</param>
    /// <param name="chartKey">A text that names the chart, so that each chart reports for itself.</param>
    /// <param name="axes">The scaled axes.</param>
    internal static void Report(DiagnosticsReporter reporter, DiagnosticLocation? location, string chartKey, AxisSet axes)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(chartKey);
        ArgumentNullException.ThrowIfNull(axes);
        int dropped = 0;
        foreach (ResolvedAxis? axis in new[] { axes.PrimaryCategory, axes.PrimaryValue, axes.SecondaryCategory, axes.SecondaryValue })
        {
            if (axis is null)
            {
                continue;
            }

            dropped += axis.DroppedValues;
            if (axis.HasInconsistentBounds)
            {
                string role = axis.Role.ToString();
                reporter.Report(
                    DiagnosticDescriptors.InvalidLayoutInputWasNormalized,
                    location,
                    [new KeyValuePair<string, string>("reason", string.Concat("the fixed bounds of the ", role, " axis do not enclose a range and were treated as automatic"))],
                    deduplicationKey: string.Concat(chartKey, "|", role));
            }
        }

        if (dropped > 0)
        {
            reporter.Report(
                DiagnosticDescriptors.NonPositiveValuesOnLogarithmicAxis,
                location,
                [new KeyValuePair<string, string>("count", MessageText.Invariant(dropped))],
                deduplicationKey: chartKey);
        }
    }
}
