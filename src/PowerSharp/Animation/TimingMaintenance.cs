// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>Keeps the timing of a page in step with its shapes (spec 20 section 4.13).</summary>
internal static partial class TimingMaintenance
{
    /// <summary>Reports effects that went with what they animated (PS2019).</summary>
    /// <param name="node">The shape or the page that they were on.</param>
    /// <param name="count">Their number.</param>
    public static void ReportRemoved(ModelNode node, int count)
    {
        if (count > 0)
        {
            node.Presentation?.EditDiagnostics?.Report(
                DiagnosticDescriptors.AnimationEffectsRemoved,
                arguments: [new KeyValuePair<string, string>("count", MessageText.Invariant(count))],
                elementRef: HyperlinkQuery.FormatRef(node));
        }
    }
}
