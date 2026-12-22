// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>The order in which the parts of a diagram of PowerPoint 2003 come (<c>ST_TLDiagramBuildType</c>, FR-ANI-124).</summary>
public enum LegacyDiagramBuildKind
{
    /// <summary>As one object (<c>whole</c>).</summary>
    Whole,

    /// <summary>Depth first, node by node (<c>depthByNode</c>).</summary>
    DepthByNode,

    /// <summary>Depth first, branch by branch (<c>depthByBranch</c>).</summary>
    DepthByBranch,

    /// <summary>Breadth first, node by node (<c>breadthByNode</c>).</summary>
    BreadthByNode,

    /// <summary>Breadth first, level by level (<c>breadthByLvl</c>).</summary>
    BreadthByLevel,

    /// <summary>Clockwise (<c>cw</c>).</summary>
    Clockwise,

    /// <summary>Clockwise from the outside to the inside (<c>cwIn</c>).</summary>
    ClockwiseIn,

    /// <summary>Clockwise from the inside to the outside (<c>cwOut</c>).</summary>
    ClockwiseOut,

    /// <summary>Counterclockwise (<c>ccw</c>).</summary>
    CounterClockwise,

    /// <summary>Counterclockwise from the outside to the inside (<c>ccwIn</c>).</summary>
    CounterClockwiseIn,

    /// <summary>Counterclockwise from the inside to the outside (<c>ccwOut</c>).</summary>
    CounterClockwiseOut,

    /// <summary>Ring by ring from the outside to the inside (<c>inByRing</c>).</summary>
    InByRing,

    /// <summary>Ring by ring from the inside to the outside (<c>outByRing</c>).</summary>
    OutByRing,

    /// <summary>From the bottom to the top (<c>up</c>).</summary>
    Up,

    /// <summary>From the top to the bottom (<c>down</c>).</summary>
    Down,

    /// <summary>All parts at once (<c>allAtOnce</c>).</summary>
    AllAtOnce,

    /// <summary>The effects have been changed one by one (<c>cust</c>).</summary>
    Custom,
}

/// <summary>How a diagram of PowerPoint 2003 is built (<c>p:bldDgm</c>, FR-ANI-124).</summary>
public sealed class LegacyDiagramBuild : BuildEntry
{
    private LegacyDiagramBuildKind? _build;

    /// <summary>Initializes an entry that is not part of a timing yet.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The number of the group of effects.</param>
    public LegacyDiagramBuild(uint shapeId, uint groupId = 0)
        : base(shapeId, groupId)
    {
    }

    /// <summary>Gets or sets the order (<c>bld</c>); <see langword="null"/> means not declared, which is <see cref="LegacyDiagramBuildKind.Whole"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enumeration.</exception>
    public LegacyDiagramBuildKind? Build
    {
        get => _build;
        set
        {
            if (value is { } kind)
            {
                ModelProperty.ThrowIfUndefined(kind, nameof(value));
            }

            ModelProperty.Set(this, ref _build, value);
        }
    }
}
