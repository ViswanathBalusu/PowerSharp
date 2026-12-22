// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>How a chart or a SmartArt diagram is built (<c>p:bldGraphic</c>).</summary>
public enum GraphicBuildMode
{
    /// <summary>As one object (<c>p:bldAsOne</c>).</summary>
    AsOne,

    /// <summary>Part by part (<c>p:bldSub</c>), as <see cref="GraphicBuild.Chart"/> or <see cref="GraphicBuild.Diagram"/> tells.</summary>
    Sub,
}

/// <summary>The order in which the parts of a chart come (<c>a:bldChart@bld</c>).</summary>
public enum ChartBuildKind
{
    /// <summary>All at once.</summary>
    AllAtOnce,

    /// <summary>One series after another.</summary>
    Series,

    /// <summary>One category after another.</summary>
    Category,

    /// <summary>Point by point in each series.</summary>
    SeriesElement,

    /// <summary>Point by point in each category.</summary>
    CategoryElement,
}

/// <summary>The order in which the nodes of a SmartArt diagram come (<c>a:bldDgm@bld</c>).</summary>
public enum DiagramBuildKind
{
    /// <summary>All at once.</summary>
    AllAtOnce,

    /// <summary>One by one.</summary>
    One,

    /// <summary>One by one, branch by branch.</summary>
    LevelOne,

    /// <summary>One level after another.</summary>
    LevelAtOnce,
}

/// <summary>How a chart is built part by part (<c>a:bldChart</c>, FR-ANI-122).</summary>
public sealed record ChartBuildProperties
{
    /// <summary>Initializes the properties.</summary>
    /// <param name="build">The order, or <see langword="null"/> when it is not declared, which is <see cref="ChartBuildKind.AllAtOnce"/>.</param>
    /// <param name="animateBackground">Whether the grid and the legend are animated, or <see langword="null"/> when it is not declared, which is <see langword="true"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="build"/> is not a member of the enumeration.</exception>
    public ChartBuildProperties(ChartBuildKind? build = null, bool? animateBackground = null)
    {
        if (build is { } kind)
        {
            ModelProperty.ThrowIfUndefined(kind, nameof(build));
        }

        Build = build;
        AnimateBackground = animateBackground;
    }

    /// <summary>Gets the order, or <see langword="null"/> when it is not declared.</summary>
    public ChartBuildKind? Build { get; }

    /// <summary>Gets a value indicating whether the grid and the legend are animated, or <see langword="null"/> when it is not declared.</summary>
    public bool? AnimateBackground { get; }
}

/// <summary>How a SmartArt diagram is built part by part (<c>a:bldDgm</c>, FR-ANI-122).</summary>
public sealed record DiagramBuildProperties
{
    /// <summary>Initializes the properties.</summary>
    /// <param name="build">The order, or <see langword="null"/> when it is not declared, which is <see cref="DiagramBuildKind.AllAtOnce"/>.</param>
    /// <param name="reverse">Whether the last node comes first, or <see langword="null"/> when it is not declared, which is <see langword="false"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="build"/> is not a member of the enumeration.</exception>
    public DiagramBuildProperties(DiagramBuildKind? build = null, bool? reverse = null)
    {
        if (build is { } kind)
        {
            ModelProperty.ThrowIfUndefined(kind, nameof(build));
        }

        Build = build;
        Reverse = reverse;
    }

    /// <summary>Gets the order, or <see langword="null"/> when it is not declared.</summary>
    public DiagramBuildKind? Build { get; }

    /// <summary>Gets a value indicating whether the last node comes first, or <see langword="null"/> when it is not declared.</summary>
    public bool? Reverse { get; }
}

/// <summary>How a chart or a SmartArt diagram is built (<c>p:bldGraphic</c>, FR-ANI-122).</summary>
public sealed class GraphicBuild : BuildEntry
{
    // Null is p:bldAsOne; otherwise the properties of the chart or of the diagram.
    private object? _parts;

    /// <summary>Initializes an entry that is not part of a timing yet and builds the object as one.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The number of the group of effects.</param>
    public GraphicBuild(uint shapeId, uint groupId = 0)
        : base(shapeId, groupId)
    {
    }

    /// <summary>Gets how the object is built. Set <see cref="Chart"/> or <see cref="Diagram"/> to build it part by part, and call <see cref="SetAsOne"/> to build it as one.</summary>
    public GraphicBuildMode Mode => _parts is null ? GraphicBuildMode.AsOne : GraphicBuildMode.Sub;

    /// <summary>Gets or sets how a chart is built part by part. Setting it replaces <see cref="Diagram"/>; <see langword="null"/> builds a chart as one.</summary>
    public ChartBuildProperties? Chart
    {
        get => _parts as ChartBuildProperties;
        set => SetParts(value, _parts is ChartBuildProperties);
    }

    /// <summary>Gets or sets how a SmartArt diagram is built part by part. Setting it replaces <see cref="Chart"/>; <see langword="null"/> builds a diagram as one.</summary>
    public DiagramBuildProperties? Diagram
    {
        get => _parts as DiagramBuildProperties;
        set => SetParts(value, _parts is DiagramBuildProperties);
    }

    /// <summary>Gets the properties of the parts, of either kind.</summary>
    internal object? Parts => _parts;

    /// <summary>Builds the object as one.</summary>
    public void SetAsOne()
    {
        ModelProperty.Set(this, ref _parts, null);
    }

    private void SetParts(object? value, bool hasSameKind)
    {
        if (value is not null || hasSameKind)
        {
            ModelProperty.Set(this, ref _parts, value);
        }
    }
}
