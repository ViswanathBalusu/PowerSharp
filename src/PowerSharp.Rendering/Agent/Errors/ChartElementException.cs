// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering;

/// <summary>
/// An image was asked for a part of a chart that the chart does not draw (<c>PSA1701</c>) or cannot have (<c>PSA1702</c>). <see cref="Found"/> and <see cref="Expected"/> are the values of an
/// operation error with the same code, so that an agent can correct its request.
/// </summary>
public sealed class ChartElementException : ChartException
{
    internal ChartElementException(DiagnosticCode code, string message, string elementReference, string found, IReadOnlyList<string> expected)
        : base(code, message, elementReference)
    {
        Found = found;
        Expected = expected;
    }

    /// <summary>Gets why the part is not drawn, or for <c>PSA1702</c> the steps of the ref after the chart.</summary>
    public string Found { get; }

    /// <summary>Gets the ref steps after the chart of the parts that it draws, for example <c>axis:category</c>; points are not listed.</summary>
    public IReadOnlyList<string> Expected { get; }
}
