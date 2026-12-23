// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Supplies the fields of a <see cref="Views.DeckView"/> that need layout: text overflow and fitted size, the bounds of chart elements and the
/// positions of SmartArt nodes (spec 38 section 5.1, FR-AIX-213). <c>PowerSharp.Rendering</c> implements it; the core package has no layout
/// engine.
/// </summary>
public interface ILayoutProvider
{
    /// <summary>Measures a shape of a slide.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>The measurement, or <see langword="null"/> when the shape is not drawn on a slide.</returns>
    ElementMeasurement? Measure(Shape shape, CancellationToken cancellationToken);

    /// <summary>Measures the parts of a shape: table cells, chart elements and SmartArt nodes.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>The measured parts, from back to front; empty for a shape without parts.</returns>
    IReadOnlyList<ElementMeasurement> MeasureParts(Shape shape, CancellationToken cancellationToken);
}
