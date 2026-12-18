// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// One path of custom geometry (<c>a:path</c>, ECMA-376 Part 1 section 20.1.9.15): an optional coordinate space, how it is
/// painted and its commands (spec 09 section 3.5, SR-SHP-058).
/// </summary>
/// <remarks>
/// A path whose <see cref="Width"/> and <see cref="Height"/> are above zero has its own coordinate space that is scaled to the
/// shape; with 0 its coordinates are in the units of the shape (EMU). The commands are kept as given; <see cref="CustomGeometry.Validate"/>
/// checks them. Equality compares every member, and the commands in order. The value is immutable and safe to share.
/// </remarks>
public sealed record GeometryPath
{
    private ReadOnlyCollection<PathCommand> _commands;

    /// <summary>Initializes a path.</summary>
    /// <param name="width">The width of the coordinate space (<c>w</c>), or 0 for shape coordinates.</param>
    /// <param name="height">The height of the coordinate space (<c>h</c>), or 0 for shape coordinates.</param>
    /// <param name="fill">How the path is filled (<c>fill</c>).</param>
    /// <param name="stroke">Whether the path is stroked (<c>stroke</c>).</param>
    /// <param name="extrusionOk">Whether the path may be extruded (<c>extrusionOk</c>).</param>
    /// <param name="commands">The commands, in order; copied.</param>
    /// <exception cref="ArgumentNullException"><paramref name="commands"/> is <see langword="null"/>.</exception>
    public GeometryPath(long width, long height, PathFillMode fill, bool stroke, bool extrusionOk, IReadOnlyList<PathCommand> commands)
    {
        _commands = GeometryLists.Copy(commands, nameof(commands));
        Width = width;
        Height = height;
        Fill = fill;
        Stroke = stroke;
        ExtrusionOk = extrusionOk;
    }

    /// <summary>Gets the width of the coordinate space (<c>w</c>, <c>ST_PositiveCoordinate</c>), or 0 for shape coordinates.</summary>
    public long Width { get; init; }

    /// <summary>Gets the height of the coordinate space (<c>h</c>, <c>ST_PositiveCoordinate</c>), or 0 for shape coordinates.</summary>
    public long Height { get; init; }

    /// <summary>Gets how the path is filled (<c>fill</c>).</summary>
    public PathFillMode Fill { get; init; }

    /// <summary>Gets a value indicating whether the path is stroked (<c>stroke</c>).</summary>
    public bool Stroke { get; init; }

    /// <summary>Gets a value indicating whether the path may be extruded (<c>extrusionOk</c>).</summary>
    public bool ExtrusionOk { get; init; }

    /// <summary>Gets the commands, in order.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public IReadOnlyList<PathCommand> Commands
    {
        get => _commands;
        init => _commands = GeometryLists.Copy(value, nameof(value));
    }

    /// <summary>Tells whether another path has the same members and equal commands in the same order.</summary>
    /// <param name="other">The other path.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(GeometryPath? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (Width == other.Width
                    && Height == other.Height
                    && Fill == other.Fill
                    && Stroke == other.Stroke
                    && ExtrusionOk == other.ExtrusionOk
                    && GeometryLists.SequenceEqual(_commands, other._commands)));
    }

    /// <summary>Gets a hash code of the members and the commands.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Width);
        hash.Add(Height);
        hash.Add(Fill);
        hash.Add(Stroke);
        hash.Add(ExtrusionOk);
        GeometryLists.AddTo(ref hash, _commands);
        return hash.ToHashCode();
    }
}
