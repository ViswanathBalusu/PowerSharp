// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>The edge or center line that <see cref="ShapeTree.Align"/> brings the shapes to (FR-SHP-230).</summary>
/// <remarks>The edge or center of the frame of <c>a:xfrm</c> (ECMA-376 Part 1, section 20.1.7.6) that alignment sets.</remarks>
public enum ShapeAlignment
{
    /// <summary>The left edges.</summary>
    Left,

    /// <summary>The horizontal centers.</summary>
    Center,

    /// <summary>The right edges.</summary>
    Right,

    /// <summary>The top edges.</summary>
    Top,

    /// <summary>The vertical centers.</summary>
    Middle,

    /// <summary>The bottom edges.</summary>
    Bottom,
}

/// <summary>The axis along which <see cref="ShapeTree.Distribute"/> spaces the shapes (FR-SHP-233).</summary>
/// <remarks>The axis of the offsets of <c>a:xfrm</c> (ECMA-376 Part 1, section 20.1.7.6) that distribution rewrites.</remarks>
public enum DistributeDirection
{
    /// <summary>From left to right.</summary>
    Horizontal,

    /// <summary>From top to bottom.</summary>
    Vertical,
}

/// <summary>What shapes are aligned or distributed against (FR-SHP-231).</summary>
/// <remarks>What the offsets of <c>a:xfrm</c> (ECMA-376 Part 1, section 20.1.7.6) are aligned to; the choice is not stored.</remarks>
public enum AlignReference
{
    /// <summary>The union of the bounds of the shapes that are arranged.</summary>
    Selection,

    /// <summary>The page: the slide rectangle, or the notes size on notes and handout pages.</summary>
    Slide,

    /// <summary>One of the shapes, <see cref="AlignOptions.KeyShape"/>, which stays where it is. Only alignment has it.</summary>
    KeyShape,
}

/// <summary>Options of <see cref="ShapeTree.Align"/>.</summary>
/// <remarks>Alignment rewrites the offsets of <c>a:xfrm</c> (ECMA-376 Part 1, section 20.1.7.6); the options themselves are not stored.</remarks>
public sealed record AlignOptions
{
    /// <summary>Gets what the shapes are aligned against; the union of their bounds by default.</summary>
    public AlignReference RelativeTo { get; init; }

    /// <summary>Gets the shape that stays for <see cref="AlignReference.KeyShape"/>; it must be one of the arranged shapes. It is not used with the other references.</summary>
    public Shape? KeyShape { get; init; }

    /// <summary>Gets what is measured; <see cref="BoundsKind.RotatedFrame"/> when <see langword="null"/> (FR-SHP-232).</summary>
    public BoundsKind? Bounds { get; init; }
}

/// <summary>Options of <see cref="ShapeTree.Distribute"/>.</summary>
/// <remarks>Distribution rewrites the offsets of <c>a:xfrm</c> (ECMA-376 Part 1, section 20.1.7.6); the options themselves are not stored.</remarks>
public sealed record DistributeOptions
{
    /// <summary>Gets what the shapes are distributed against: <see cref="AlignReference.Selection"/> (the default) or <see cref="AlignReference.Slide"/>.</summary>
    public AlignReference RelativeTo { get; init; }

    /// <summary>Gets what is measured; <see cref="BoundsKind.RotatedFrame"/> when <see langword="null"/> (FR-SHP-232).</summary>
    public BoundsKind? Bounds { get; init; }

    /// <summary>
    /// Gets the gap between consecutive shapes, or <see langword="null"/> for equal gaps (FR-SHP-235). With the selection the first shape stays; with the slide
    /// the shapes are centred on it. A negative gap overlaps the shapes.
    /// </summary>
    public Primitives.Length? Spacing { get; init; }
}
