// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering;

/// <summary>
/// The layout provider of <see cref="AgentInterface.Views.DescribeOptions.Layout"/> (spec 38 FR-AIX-213), on the layout measurement service
/// that the lint rules use.
/// </summary>
/// <param name="measurement">The service; the caller disposes of it.</param>
/// <example><code>using var measurement = new LayoutMeasurement();
/// DeckView view = presentation.Describe(new DescribeOptions(DetailLevel.Layout) { Layout = new RenderingLayoutProvider(measurement) });</code></example>
public sealed class RenderingLayoutProvider(LayoutMeasurement measurement) : ILayoutProvider
{
    private readonly LayoutMeasurement _measurement = measurement ?? throw new ArgumentNullException(nameof(measurement));

    /// <inheritdoc/>
    public ElementMeasurement? Measure(Shape shape, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return SlideOf(shape, cancellationToken) is { } slide && ElementRef.TryOf(shape, out ElementRef? reference)
            && slide.TryFind(reference, out ElementMeasurement? found) ? found : null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementMeasurement> MeasureParts(Shape shape, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is GroupShape || SlideOf(shape, cancellationToken) is not { } slide || !ElementRef.TryOf(shape, out ElementRef? reference))
        {
            return [];
        }

        string prefix = reference.ToString() + "/";
        return [.. slide.Elements.Where(element => element.Ref.ToString().StartsWith(prefix, StringComparison.Ordinal))];
    }

    /// <inheritdoc/>
    public DeckViewObject? DescribeChart(ChartFrame frame, DetailLevel detail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return ElementRef.TryOf(frame.Chart, out _) ? View.ChartLayoutViewProvider.Describe(frame, _measurement.LayOut(frame, cancellationToken), detail) : null;
    }

    /// <inheritdoc/>
    public SmartArtLayoutResult? LayoutSmartArt(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(request);
        return new SmartArtLayoutService().Layout(frame, request, cancellationToken);
    }

    private SlideMeasurement? SlideOf(Shape shape, CancellationToken cancellationToken)
    {
        return shape.FindAncestor<Slide>() is { } slide ? _measurement.MeasureSlide(slide, cancellationToken) : null;
    }
}
