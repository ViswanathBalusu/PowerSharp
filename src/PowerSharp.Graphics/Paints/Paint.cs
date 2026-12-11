// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Paints;

/// <summary>
/// What a fill or stroke of the display list is painted with (spec 03 section 4.3, FR-DLS-030): one of the eight sealed
/// kinds <see cref="SolidPaint"/>, <see cref="LinearGradientPaint"/>, <see cref="RadialGradientPaint"/>,
/// <see cref="SweepGradientPaint"/>, <see cref="RectGradientPaint"/>, <see cref="ShapeGradientPaint"/>, <see cref="PatternPaint"/> and <see cref="ImagePaint"/>.
/// </summary>
/// <remarks>
/// <para>
/// A paint is immutable and compares by value: two paints are equal when they have the same kind and equal fields, and equal
/// paints have equal hash codes. Gradient stops are normalized when they are created (<see cref="GradientStops"/>), so
/// paints built from equivalent stop lists are equal. Because paints are immutable, one instance can be shared by any number of
/// display lists and read from any number of threads.
/// </para>
/// <para>
/// Constructors validate their arguments: numbers must be finite and the enumerations must hold defined values. A paint
/// transform may be singular; the display-list builder drops a command that would use it and reports <c>PS0304</c>
/// (FR-DLS-037). Resource IDs are positions in the resource tables of a display list; a paint checks only that they are
/// not negative, because the tables are not known when a paint is created.
/// </para>
/// <para>
/// The hierarchy is closed: the constructor is not accessible outside this assembly. Positions are in the paint space of
/// the command that uses the paint (spec 03 section 3); the paint transform maps from paint space to the space of the command.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class Paint : IEquatable<Paint>
{
    private protected Paint()
    {
    }

    /// <summary>Gets the kind of the paint, which identifies its sealed class.</summary>
    public abstract PaintKind Kind { get; }

    /// <summary>Tells whether another paint is of the same kind and has equal fields.</summary>
    /// <param name="other">The paint to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="other"/> is not <see langword="null"/> and equal to this paint.</returns>
    public abstract bool Equals(Paint? other);

    /// <summary>Tells whether an object is a paint that is equal to this paint.</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="obj"/> is a <see cref="Paint"/> and <see cref="Equals(Paint?)"/> holds.</returns>
    public sealed override bool Equals(object? obj)
    {
        return obj is Paint other && Equals(other);
    }

    /// <summary>Gets a hash code that is the same for equal paints.</summary>
    /// <returns>The hash code of the kind and the fields.</returns>
    public abstract override int GetHashCode();

    /// <summary>Formats the paint with the invariant culture, for debugging.</summary>
    /// <returns>The kind and the fields, for example <c>SolidPaint (1, 0.5, 0, 1)</c>.</returns>
    public abstract override string ToString();
}
