// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering.Errors;

/// <summary>Makes the errors of requests for parts of a chart (spec 17 section 12.3, FR-CHR-174).</summary>
internal static class ChartAgentErrors
{
    /// <summary>The part exists but is not drawn.</summary>
    internal const string NotDrawnCode = "PSA1701";

    /// <summary>The chart cannot have the part.</summary>
    internal const string NotApplicableCode = "PSA1702";

    /// <summary>Reports a part that is not drawn.</summary>
    /// <param name="element">The ref that was asked for.</param>
    /// <param name="found">Why it is not drawn.</param>
    /// <param name="expected">The steps of the parts that are drawn.</param>
    internal static ChartElementException NotDrawn(ElementRef element, string found, IReadOnlyList<string> expected)
    {
        return Create(NotDrawnCode, "The chart does not draw this element: " + found + ".", element, found, expected);
    }

    /// <summary>Reports a part that the chart cannot have.</summary>
    /// <param name="element">The ref that was asked for.</param>
    /// <param name="found">The steps after the chart.</param>
    /// <param name="expected">The steps of the parts that are drawn.</param>
    internal static ChartElementException NotApplicable(ElementRef element, string found, IReadOnlyList<string> expected)
    {
        return Create(NotApplicableCode, "This chart has no '" + found + "'. It has: " + string.Join(", ", expected) + ".", element, found, expected);
    }

    private static ChartElementException Create(string code, string message, ElementRef element, string found, IReadOnlyList<string> expected)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new ChartElementException(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), message, element.ToString(), found, expected);
    }
}
