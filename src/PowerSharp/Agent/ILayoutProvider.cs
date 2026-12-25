// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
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

    /// <summary>Describes a chart as it is drawn: the member <c>layout</c> of the field <c>chart</c> (spec 17 section 12.1).</summary>
    /// <param name="frame">The frame of the chart.</param>
    /// <param name="detail">The detail level, which decides what the description has.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    /// <returns>The description, or <see langword="null"/> when the provider does not lay out charts; the view then says <c>layoutAvailable: false</c>.</returns>
    Views.DeckViewObject? DescribeChart(ChartFrame frame, Views.DetailLevel detail, CancellationToken cancellationToken)
    {
        return null;
    }

    /// <summary>Lays out a diagram, for example for the trace of its layout (spec 18 section 6.16).</summary>
    /// <param name="frame">The frame of the diagram.</param>
    /// <param name="request">What to make.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    /// <returns>The layout, or <see langword="null"/> when the provider does not lay out diagrams.</returns>
    PowerSharp.SmartArt.SmartArtLayoutResult? LayoutSmartArt(PowerSharp.SmartArt.SmartArtFrame frame, PowerSharp.SmartArt.SmartArtLayoutRequest request, CancellationToken cancellationToken)
    {
        return null;
    }
}
