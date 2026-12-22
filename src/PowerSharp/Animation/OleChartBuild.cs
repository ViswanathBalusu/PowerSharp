// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>The order in which the parts of an old (OLE) chart come (<c>p:bldOleChart@bld</c>).</summary>
public enum OleChartBuildKind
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

/// <summary>How an old (OLE) chart is built (<c>p:bldOleChart</c>, FR-ANI-123).</summary>
public sealed class OleChartBuild : BuildEntry
{
    private OleChartBuildKind? _build;
    private bool? _animateBackground;

    /// <summary>Initializes an entry that is not part of a timing yet.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The number of the group of effects.</param>
    public OleChartBuild(uint shapeId, uint groupId = 0)
        : base(shapeId, groupId)
    {
    }

    /// <summary>Gets or sets the order (<c>bld</c>); <see langword="null"/> means not declared, which is <see cref="OleChartBuildKind.AllAtOnce"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enumeration.</exception>
    public OleChartBuildKind? Build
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

    /// <summary>Gets or sets a value indicating whether the grid and the legend are animated (<c>animBg</c>); <see langword="null"/> means not declared, which is <see langword="true"/>.</summary>
    public bool? AnimateBackground
    {
        get => _animateBackground;
        set => ModelProperty.Set(this, ref _animateBackground, value);
    }
}
