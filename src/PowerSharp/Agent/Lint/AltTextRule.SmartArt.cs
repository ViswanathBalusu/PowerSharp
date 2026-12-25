// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Lint.SmartArt;

/// <summary>The fix that PSL3810 suggests for a diagram: the summary of its visible nodes as its alternative text (FR-SMA-272).</summary>
internal static class SmartArtAltText
{
    /// <summary>Reports the finding with the fix; <see langword="false"/> when the diagram shows nothing to summarize.</summary>
    internal static bool Report(LintContext context, SmartArtFrame frame, ElementRef reference, LintValue[] values)
    {
        SmartArtAccessibleSummary summary = frame.Diagram.GetAccessibleSummary();
        if (summary.VisibleNodeCount == 0)
        {
            return false;
        }

        context.Report(
            reference,
            "The {kind} has none. The suggested fix writes the summary of its nodes.",
            values,
            [new SetAltTextOperation { Target = reference.ToString(), AltText = summary.AltTextCandidate }]);
        return true;
    }
}
