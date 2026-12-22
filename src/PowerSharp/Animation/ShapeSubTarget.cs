// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>The part of a chart that an old (OLE) chart target names (<c>p:oleChartEl@type</c>, FR-ANI-097).</summary>
public enum OleChartElementKind
{
    /// <summary>The grid and the legend.</summary>
    GridLegend,

    /// <summary>A series.</summary>
    Series,

    /// <summary>A category.</summary>
    Category,

    /// <summary>A point in its series.</summary>
    PointInSeries,

    /// <summary>A point in its category.</summary>
    PointInCategory,
}

/// <summary>The part of a SmartArt node that a target names (<c>a:dgm@bldStep</c>, FR-ANI-095).</summary>
public enum DiagramBuildStep
{
    /// <summary>The shape of the node.</summary>
    Shape,

    /// <summary>The background of the diagram.</summary>
    Background,
}

/// <summary>The part of a chart that a target names (<c>a:chart@bldStep</c>, FR-ANI-094).</summary>
public enum ChartBuildStep
{
    /// <summary>A category.</summary>
    Category,

    /// <summary>A point in its category.</summary>
    PointInCategory,

    /// <summary>A series.</summary>
    Series,

    /// <summary>A point in its series.</summary>
    PointInSeries,

    /// <summary>All points.</summary>
    AllPoints,

    /// <summary>The grid and the legend.</summary>
    GridLegend,
}

/// <summary>A part of the shape of a <see cref="ShapeTarget"/> (FR-ANI-091).</summary>
[ModelHierarchy]
public abstract record ShapeSubTarget
{
    private protected ShapeSubTarget()
    {
    }
}

/// <summary>The background of the shape, without its text (<c>p:bg</c>).</summary>
public sealed record BackgroundSubTarget : ShapeSubTarget;

/// <summary>A shape inside the shape, by its ID (<c>p:subSp</c>).</summary>
/// <param name="SubShapeId">The ID of the inner shape.</param>
public sealed record SubShapeSubTarget(uint SubShapeId) : ShapeSubTarget;

/// <summary>A part of an old (OLE) chart (<c>p:oleChartEl</c>).</summary>
public sealed record OleChartSubTarget : ShapeSubTarget
{
    /// <summary>Initializes the target.</summary>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="level">The level, or <see langword="null"/> when it is not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of the enumeration.</exception>
    public OleChartSubTarget(OleChartElementKind kind, uint? level = null)
    {
        ModelProperty.ThrowIfUndefined(kind, nameof(kind));
        Kind = kind;
        Level = level;
    }

    /// <summary>Gets the kind of the part.</summary>
    public OleChartElementKind Kind { get; }

    /// <summary>Gets the level, or <see langword="null"/> when it is not declared.</summary>
    public uint? Level { get; }
}

/// <summary>A range of paragraphs of the text of the shape (<c>p:txEl/p:pRg</c>, FR-ANI-093).</summary>
public sealed record ParagraphRangeSubTarget : ShapeSubTarget
{
    /// <summary>Initializes the target.</summary>
    /// <param name="start">The index of the first paragraph, from 0.</param>
    /// <param name="end">The index of the last paragraph, which belongs to the range.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="end"/> is less than <paramref name="start"/>.</exception>
    public ParagraphRangeSubTarget(uint start, uint end)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        Start = start;
        End = end;
    }

    /// <summary>Gets the index of the first paragraph, from 0.</summary>
    public uint Start { get; }

    /// <summary>Gets the index of the last paragraph, which belongs to the range.</summary>
    public uint End { get; }
}

/// <summary>A range of characters of the text of the shape (<c>p:txEl/p:charRg</c>, FR-ANI-093).</summary>
public sealed record CharacterRangeSubTarget : ShapeSubTarget
{
    /// <summary>Initializes the target.</summary>
    /// <param name="start">The index of the first character, from 0.</param>
    /// <param name="end">The index of the last character, which belongs to the range.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="end"/> is less than <paramref name="start"/>.</exception>
    public CharacterRangeSubTarget(uint start, uint end)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        Start = start;
        End = end;
    }

    /// <summary>Gets the index of the first character, from 0.</summary>
    public uint Start { get; }

    /// <summary>Gets the index of the last character, which belongs to the range.</summary>
    public uint End { get; }
}

/// <summary>A node of the SmartArt diagram of the shape (<c>p:graphicEl/a:dgm</c>, FR-ANI-095).</summary>
public sealed record DiagramElementSubTarget : ShapeSubTarget
{
    /// <summary>Initializes the target.</summary>
    /// <param name="modelId">The ID of the point in the data model of the diagram.</param>
    /// <param name="step">The part of the node, or <see langword="null"/> when it is not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not a member of the enumeration.</exception>
    public DiagramElementSubTarget(Guid modelId, DiagramBuildStep? step = null)
    {
        if (step is { } value)
        {
            ModelProperty.ThrowIfUndefined(value, nameof(step));
        }

        ModelId = modelId;
        Step = step;
    }

    /// <summary>Gets the ID of the point in the data model of the diagram.</summary>
    public Guid ModelId { get; }

    /// <summary>Gets the part of the node, or <see langword="null"/> when it is not declared.</summary>
    public DiagramBuildStep? Step { get; }
}

/// <summary>A part of the chart of the shape (<c>p:graphicEl/a:chart</c>, FR-ANI-094).</summary>
public sealed record ChartElementSubTarget : ShapeSubTarget
{
    /// <summary>Initializes the target.</summary>
    /// <param name="seriesIndex">The index of the series, from 0, or <see langword="null"/> when it does not apply.</param>
    /// <param name="categoryIndex">The index of the category, from 0, or <see langword="null"/> when it does not apply.</param>
    /// <param name="step">The kind of the part, or <see langword="null"/> when it is not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative, or <paramref name="step"/> is not a member of the enumeration.</exception>
    public ChartElementSubTarget(int? seriesIndex, int? categoryIndex, ChartBuildStep? step = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seriesIndex ?? 0, nameof(seriesIndex));
        ArgumentOutOfRangeException.ThrowIfNegative(categoryIndex ?? 0, nameof(categoryIndex));
        if (step is { } value)
        {
            ModelProperty.ThrowIfUndefined(value, nameof(step));
        }

        SeriesIndex = seriesIndex;
        CategoryIndex = categoryIndex;
        Step = step;
    }

    /// <summary>Gets the index of the series, or <see langword="null"/> when it does not apply.</summary>
    public int? SeriesIndex { get; }

    /// <summary>Gets the index of the category, or <see langword="null"/> when it does not apply.</summary>
    public int? CategoryIndex { get; }

    /// <summary>Gets the kind of the part, or <see langword="null"/> when it is not declared.</summary>
    public ChartBuildStep? Step { get; }
}
