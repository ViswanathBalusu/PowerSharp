// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>
/// An element of a shape tree that is not recognized (spec 09 section 3.3, FR-SHP-007). It keeps its z position among
/// the other shapes and is written back verbatim from <see cref="Element"/>; it supports no locks.
/// </summary>
/// <remarks>A child of <c>p:spTree</c> that the model does not read (ECMA-376 Part 1, PresentationML); it is kept and written back.</remarks>
public sealed class UnknownShape : Shape
{
    private PreservedPayload _element;

    /// <summary>Initializes a detached shape that keeps <paramref name="element"/>.</summary>
    /// <param name="element">The element as read, with the namespace declarations it needs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    internal UnknownShape(PreservedPayload element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _element = element;
    }

    /// <summary>Gets <see cref="ShapeKind.UnknownShape"/>.</summary>
    public override ShapeKind Kind => ShapeKind.UnknownShape;

    /// <summary>Gets the unrecognized element exactly as read (FR-SHP-007).</summary>
    public PreservedPayload Element => _element;

    /// <summary>Replaces the element by the one with the ID that the shape got as a clone or on another page (T09.08.06, T09.08.08).</summary>
    /// <param name="element">The element.</param>
    internal void ReplaceElement(PreservedPayload element)
    {
        ModelProperty.Set(this, ref _element, element);
    }
}
