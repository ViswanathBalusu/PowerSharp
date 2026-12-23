// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A label of a point as it is drawn.</summary>
/// <param name="Point">The index of the point.</param>
/// <param name="Text">The text.</param>
/// <param name="Style">The formatting of the box.</param>
internal sealed record DataLabelInput(int Point, ChartTextInput Text, ChartElementStyle Style)
{
    /// <summary>Gets the position, or <see langword="null"/> for a kind whose labels have one of their own.</summary>
    internal DataLabelPosition? Position { get; init; }

    /// <summary>Gets a value indicating whether the file has a position that the kind does not know (PS1704).</summary>
    internal bool HasInvalidPosition { get; init; }

    /// <summary>Gets the legend key before the text, or <see langword="null"/>.</summary>
    internal DataLabelKey? Key { get; init; }

    /// <summary>Gets the distance from the automatic place, or <see langword="null"/>.</summary>
    internal ManualLayout? Layout { get; init; }

    /// <summary>Gets the size as shares of the chart, or <see langword="null"/> for that of the text.</summary>
    internal ManualLayout? Size { get; init; }

    /// <summary>Gets the shape of a callout, or <see langword="null"/> for a plain box.</summary>
    internal PresetShape? Callout { get; init; }
}

/// <summary>The labels of a series.</summary>
/// <param name="Labels">The labels in the order of the points.</param>
/// <param name="LeaderLines">The lines to labels that are away from their points, or <see langword="null"/> for none.</param>
/// <param name="ShowsBeyondAxis">Whether points beyond the ends of the axis have labels.</param>
internal sealed record DataLabelSeriesInput(ImmutableArray<DataLabelInput> Labels, ChartElementStyle? LeaderLines, bool ShowsBeyondAxis)
{
    /// <summary>Gets the points that would have a label if they had a value.</summary>
    internal ImmutableArray<int> WithoutValue { get; init; } = [];
}
