// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// The name of a filter of an effect behavior (<c>p:animEffect@filter</c>, spec 20 section 6.7, FR-ANI-067, FR-ANI-440): the kind of
/// reveal or transformation that the effect applies, such as <c>wipe</c> in <c>wipe(down)</c>. Names are matched without regard to case.
/// </summary>
public enum FilterKind
{
    /// <summary>No filter: the filter text is empty.</summary>
    None,

    /// <summary>A barn door opens or closes (<c>barn</c>).</summary>
    Barn,

    /// <summary>Blinds open or close (<c>blinds</c>).</summary>
    Blinds,

    /// <summary>A box grows or shrinks (<c>box</c>).</summary>
    Box,

    /// <summary>A checkerboard of squares appears (<c>checkerboard</c>).</summary>
    Checkerboard,

    /// <summary>A circle grows or shrinks (<c>circle</c>).</summary>
    Circle,

    /// <summary>A diamond grows or shrinks (<c>diamond</c>).</summary>
    Diamond,

    /// <summary>The target dissolves in random dots (<c>dissolve</c>).</summary>
    Dissolve,

    /// <summary>The target fades (<c>fade</c>).</summary>
    Fade,

    /// <summary>The target appears by an image mask (<c>image</c>).</summary>
    Image,

    /// <summary>The target pixelates (<c>pixelate</c>).</summary>
    Pixelate,

    /// <summary>A plus sign grows or shrinks (<c>plus</c>).</summary>
    Plus,

    /// <summary>Random bars reveal the target (<c>randombar</c>).</summary>
    RandomBar,

    /// <summary>The target slides in or out (<c>slide</c>).</summary>
    Slide,

    /// <summary>The target stretches in or out (<c>stretch</c>).</summary>
    Stretch,

    /// <summary>Diagonal strips reveal the target (<c>strips</c>).</summary>
    Strips,

    /// <summary>A wedge sweeps open or closed (<c>wedge</c>).</summary>
    Wedge,

    /// <summary>A wheel with spokes sweeps (<c>wheel</c>); the parameter is the number of spokes.</summary>
    Wheel,

    /// <summary>A straight edge wipes across the target (<c>wipe</c>).</summary>
    Wipe,

    /// <summary>A name that the grammar does not define; <see cref="FilterItem.UnknownName"/> keeps it, and the filter is unsupported.</summary>
    Unknown,
}

/// <summary>
/// The parameter of a filter, the word in the parentheses of <c>name(parameter)</c> (spec 20 section 6.7, FR-ANI-067, FR-ANI-440):
/// the direction, orientation or variant of the filter. Words are matched without regard to case. The spoke count of a wheel is a
/// number, not a member of this enumeration; see <see cref="FilterItem.Spokes"/>.
/// </summary>
public enum FilterParameter
{
    /// <summary>The filter works across the target (<c>across</c>).</summary>
    Across,

    /// <summary>The filter works downward (<c>down</c>).</summary>
    Down,

    /// <summary>The filter works diagonally, down and to the left (<c>downLeft</c>).</summary>
    DownLeft,

    /// <summary>The filter works diagonally, down and to the right (<c>downRight</c>).</summary>
    DownRight,

    /// <summary>The filter starts at the bottom edge (<c>fromBottom</c>).</summary>
    FromBottom,

    /// <summary>The filter starts at the left edge (<c>fromLeft</c>).</summary>
    FromLeft,

    /// <summary>The filter starts at the right edge (<c>fromRight</c>).</summary>
    FromRight,

    /// <summary>The filter starts at the top edge (<c>fromTop</c>).</summary>
    FromTop,

    /// <summary>The filter is horizontal (<c>horizontal</c>).</summary>
    Horizontal,

    /// <summary>The filter works inward (<c>in</c>).</summary>
    In,

    /// <summary>The filter works inward, horizontally (<c>inHorizontal</c>).</summary>
    InHorizontal,

    /// <summary>The filter works inward, vertically (<c>inVertical</c>).</summary>
    InVertical,

    /// <summary>The filter works to the left (<c>left</c>).</summary>
    Left,

    /// <summary>The filter works outward (<c>out</c>).</summary>
    Out,

    /// <summary>The filter works outward, horizontally (<c>outHorizontal</c>).</summary>
    OutHorizontal,

    /// <summary>The filter works outward, vertically (<c>outVertical</c>).</summary>
    OutVertical,

    /// <summary>The filter works to the right (<c>right</c>).</summary>
    Right,

    /// <summary>The filter works upward (<c>up</c>).</summary>
    Up,

    /// <summary>The filter works diagonally, up and to the left (<c>upLeft</c>).</summary>
    UpLeft,

    /// <summary>The filter works diagonally, up and to the right (<c>upRight</c>).</summary>
    UpRight,

    /// <summary>The filter is vertical (<c>vertical</c>).</summary>
    Vertical,

    /// <summary>A parameter that the grammar does not define, or a number that is no valid spoke count; <see cref="FilterItem.UnknownParameter"/> keeps it, and the filter is unsupported.</summary>
    Unknown,
}
