// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

/// <summary>What a group itself had that its shapes cannot hold, and that ungrouping therefore dropped (spec 09 FR-SHP-204).</summary>
/// <remarks>What a <c>p:grpSp</c> has that its children cannot keep, for example the properties of <c>p:grpSpPr</c> (ECMA-376 Part 1, PresentationML).</remarks>
[Flags]
public enum UngroupDrops
{
    /// <summary>Nothing was dropped.</summary>
    None = 0,

    /// <summary>The effects of the group, such as a shadow around the whole group.</summary>
    Effects = 1,

    /// <summary>The 3D scene of the group.</summary>
    Scene3D = 2,

    /// <summary>The click or hover hyperlink of the group.</summary>
    Hyperlinks = 4,

    /// <summary>The animations that targeted the group.</summary>
    Animations = 8,
}

/// <summary>The result of <see cref="ShapeTree.Ungroup"/>: the shapes that were in the group, from the backmost to the frontmost, and what was dropped with the group.</summary>
/// <remarks>The outcome of replacing a <c>p:grpSp</c> by its children, whose <c>a:xfrm</c> moves into the coordinates of the parent (ECMA-376 Part 1).</remarks>
public sealed class UngroupResult : IReadOnlyList<Shape>
{
    private readonly Shape[] _shapes;

    internal UngroupResult(Shape[] shapes, UngroupDrops dropped)
    {
        _shapes = shapes;
        Dropped = dropped;
    }

    /// <summary>Gets what the group had that was dropped.</summary>
    public UngroupDrops Dropped { get; }

    /// <summary>Gets the number of shapes that were in the group.</summary>
    public int Count => _shapes.Length;

    /// <summary>Gets a shape that was in the group.</summary>
    /// <param name="index">The position, counted from the backmost shape.</param>
    /// <returns>The shape.</returns>
    public Shape this[int index] => _shapes[index];

    /// <inheritdoc/>
    public IEnumerator<Shape> GetEnumerator()
    {
        return ((IEnumerable<Shape>)_shapes).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return _shapes.GetEnumerator();
    }
}
