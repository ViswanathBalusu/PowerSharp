// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>
/// An element of a shape tree that is not recognized (spec 09 section 3.3, FR-SHP-007). It keeps its z position among
/// the other shapes and is written back verbatim from <see cref="Element"/>; it supports no locks.
/// </summary>
public sealed class UnknownShape : Shape
{
    /// <summary>Initializes a detached shape that keeps <paramref name="element"/>.</summary>
    /// <param name="element">The element as read, with the namespace declarations it needs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    internal UnknownShape(PreservedPayload element)
    {
        ArgumentNullException.ThrowIfNull(element);
        Element = element;
    }

    /// <summary>Gets <see cref="ShapeKind.UnknownShape"/>.</summary>
    public override ShapeKind Kind => ShapeKind.UnknownShape;

    /// <summary>Gets the unrecognized element exactly as read (FR-SHP-007).</summary>
    public PreservedPayload Element { get; }
}
