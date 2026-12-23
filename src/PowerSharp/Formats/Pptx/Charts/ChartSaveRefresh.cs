// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Writes stale caches from the cells before a save writes the charts (FR-CHM-342). Only workbooks that are open are looked at.</summary>
internal static class ChartSaveRefresh
{
    /// <summary>Refreshes the stale caches, or reports them when the options say to write them as they are.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="scope">The save.</param>
    public static void Apply(Presentation presentation, SaveOptions options, OperationScope scope)
    {
        foreach (ChartData data in presentation.StaleChartData.ToArray())
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (!data.HasStaleCaches || data.ChartOrNull is null || data.Presentation != presentation)
            {
                continue;
            }

            if (options.Charts.RefreshStaleCaches)
            {
                data.RefreshForSave();
                continue;
            }

            // Once for each chart.
            string part = data.PartName ?? "/ppt/charts/chart.xml";
            ChartDiagnostics.Report(scope.Diagnostics, DiagnosticDescriptors.StaleCacheOnSave, part, "/c:chartSpace/c:chart", part + "|" + data.GetHashCode().ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
