// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>How far <see cref="ShapeCollection.BringForward(Shape, ZOrderStep)"/> and <see cref="ShapeCollection.SendBackward(Shape, ZOrderStep)"/> move a shape (spec 09 section 6.12, FR-SHP-221, FR-SHP-222).</summary>
/// <remarks>A step in the order of the children of <c>p:spTree</c> or <c>p:grpSp</c>, which is the order of drawing (ECMA-376 Part 1, PresentationML).</remarks>
public enum ZOrderStep
{
    /// <summary>
    /// Past the nearest sibling in the direction of the move whose rotated bounds on the slide overlap those of the shape, so that the shape
    /// changes what it covers; by one position when no sibling in that direction overlaps it.
    /// </summary>
    NextOverlapping = 0,

    /// <summary>By exactly one position, whether the sibling it passes overlaps it or not.</summary>
    OnePosition = 1,
}
