// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formatting;

/// <summary>
/// A gradient fill (<c>a:gradFill</c>, FR-FMT-020): the stops in document order, the shading, the tile rectangle, the tile flip
/// and the rotate-with-shape flag. Every member is kept as declared: a <see langword="null"/> <see cref="Shading"/> resolves
/// to linear shading at 0 degrees unscaled (FR-FMT-027), a <see langword="null"/> <see cref="RotateWithShape"/> resolves to
/// <see langword="true"/> (FR-FMT-025) and a <see langword="null"/> <see cref="TileRect"/> means no tile rectangle.
/// </summary>
/// <remarks>
/// The record is immutable. The stops are copied when the gradient is created, so a later change to the list that was passed
/// in does not change the gradient. Two gradients are equal when their stops are equal in order and their other members are
/// equal. Stop positions are within 0 to 100,000 (invariant 3 of spec 10 section 3.4); a reader clamps declared values before
/// it creates the gradient. A gradient may have no stops or one stop; the normalization of spec 10 section 6.7 happens when
/// the effective value is resolved, not here.
/// </remarks>
public sealed record GradientFill : Fill
{
    private GradientStop[] _stops;
    private ReadOnlyCollection<GradientStop> _stopsView;

    /// <summary>Initializes a gradient fill.</summary>
    /// <param name="stops">The stops in document order; the list is copied.</param>
    /// <param name="shading">The linear or path shading, or <see langword="null"/> when the file declares none.</param>
    /// <param name="tileRect">The tile rectangle (<c>a:tileRect</c>), or <see langword="null"/> when the file declares none.</param>
    /// <param name="flip">How the gradient is mirrored when the tile rectangle does not cover the fill box.</param>
    /// <param name="rotateWithShape">Whether the gradient rotates with the shape, or <see langword="null"/> when the file does not declare it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A stop has no color.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A stop position is below 0 or above 100,000.</exception>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public GradientFill(IReadOnlyList<GradientStop> stops, GradientShading? shading, RelativeRect? tileRect, TileFlip flip, bool? rotateWithShape)
    {
        _stops = CopyStops(stops, nameof(stops));
        _stopsView = new ReadOnlyCollection<GradientStop>(_stops);
        Shading = shading;
        TileRect = tileRect;
        Flip = flip;
        RotateWithShape = rotateWithShape;
    }

    /// <summary>Gets the stops in document order. The list is read-only and never changes.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A stop in the assigned list has no color.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A stop position in the assigned list is below 0 or above 100,000.</exception>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public IReadOnlyList<GradientStop> Stops
    {
        get => _stopsView;
        init
        {
            _stops = CopyStops(value, nameof(value));
            _stopsView = new ReadOnlyCollection<GradientStop>(_stops);
        }
    }

    /// <summary>Gets the shading, or <see langword="null"/> when the file declares none (linear at 0 degrees, unscaled).</summary>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public GradientShading? Shading { get; init; }

    /// <summary>Gets the tile rectangle (<c>a:tileRect</c>), insets of the fill box where negative values are outsets, or <see langword="null"/> when the file declares none.</summary>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public RelativeRect? TileRect { get; init; }

    /// <summary>Gets how the gradient is mirrored when it tiles (<c>flip</c>).</summary>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public TileFlip Flip { get; init; }

    /// <summary>Gets whether the gradient rotates with the shape (<c>rotWithShape</c>), or <see langword="null"/> when the file does not declare it.</summary>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public bool? RotateWithShape { get; init; }

    /// <summary>Deconstructs the fill into its members.</summary>
    /// <param name="stops">The stops.</param>
    /// <param name="shading">The shading.</param>
    /// <param name="tileRect">The tile rectangle.</param>
    /// <param name="flip">The tile flip.</param>
    /// <param name="rotateWithShape">The rotate-with-shape flag.</param>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out IReadOnlyList<GradientStop> stops, out GradientShading? shading, out RelativeRect? tileRect, out TileFlip flip, out bool? rotateWithShape)
    {
        stops = _stopsView;
        shading = Shading;
        tileRect = TileRect;
        flip = Flip;
        rotateWithShape = RotateWithShape;
    }

    /// <summary>Tells whether another gradient has equal stops in the same order and equal members.</summary>
    /// <param name="other">The gradient to compare with.</param>
    /// <returns><see langword="true"/> when the gradients are equal.</returns>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public bool Equals(GradientFill? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (_stops.Length != other._stops.Length
            || !EqualityComparer<GradientShading?>.Default.Equals(Shading, other.Shading)
            || TileRect != other.TileRect
            || Flip != other.Flip
            || RotateWithShape != other.RotateWithShape)
        {
            return false;
        }

        for (int i = 0; i < _stops.Length; i++)
        {
            if (!_stops[i].Equals(other._stops[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(GradientFill)"/> compares. It is not stable between processes.</summary>
    /// <returns>The hash code.</returns>
    /// <remarks>Part of the mapping of <c>a:gradFill</c> (ECMA-376 Part 1).</remarks>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_stops.Length);
        foreach (GradientStop stop in _stops)
        {
            hash.Add(stop);
        }

        hash.Add(Shading);
        hash.Add(TileRect);
        hash.Add(Flip);
        hash.Add(RotateWithShape);
        return hash.ToHashCode();
    }

    private static GradientStop[] CopyStops(IReadOnlyList<GradientStop> stops, string paramName)
    {
        ArgumentNullException.ThrowIfNull(stops, paramName);
        var copy = new GradientStop[stops.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            GradientStop stop = stops[i];
            if (stop.Color is null)
            {
                throw new ArgumentException("A gradient stop needs a color.", paramName);
            }

            if (stop.Position.Units < 0 || stop.Position.Units > Ratio.UnitsPerWhole)
            {
                throw new ArgumentOutOfRangeException(paramName, stop.Position, "A gradient stop position is from 0 to 100,000 units (0 to 100 percent).");
            }

            copy[i] = stop;
        }

        return copy;
    }
}

/// <summary>One stop of a gradient (<c>a:gs</c>, FR-FMT-021): a position along the gradient and a declared color.</summary>
/// <param name="Position">The position, from 0 (<c>pos="0"</c>) to 100,000 (the far end), kept as declared.</param>
/// <param name="Color">The declared color with its ordered transforms.</param>
/// <remarks>Maps to <c>a:gs</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public readonly record struct GradientStop(Ratio Position, ColorSpec Color);
