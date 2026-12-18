// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Themes;

/// <summary>
/// One of the twelve color slots of a <see cref="ColorScheme"/>: the members of <c>ST_ColorSchemeIndex</c> in schema order
/// (<c>dk1</c>, <c>lt1</c>, <c>dk2</c>, <c>lt2</c>, <c>accent1</c> to <c>accent6</c>, <c>hlink</c>, <c>folHlink</c>), spec 08
/// section 3.3, FR-THM-020. The numeric value of a member is the position of its element in <c>a:clrScheme</c> (0 to 11).
/// </summary>
/// <remarks>
/// A slot is a place that holds a color. It differs from <c>PowerSharp.Primitives.Colors.SchemeColor</c>, the name that a
/// color reference uses (<c>bg1</c>, <c>tx1</c>, ...) and that a color map turns into a slot.
/// </remarks>
public enum ThemeColorSlot
{
    /// <summary>The first dark color, <c>a:dk1</c>; by default the text color.</summary>
    Dark1,

    /// <summary>The first light color, <c>a:lt1</c>; by default the background color.</summary>
    Light1,

    /// <summary>The second dark color, <c>a:dk2</c>.</summary>
    Dark2,

    /// <summary>The second light color, <c>a:lt2</c>.</summary>
    Light2,

    /// <summary>The first accent color, <c>a:accent1</c>.</summary>
    Accent1,

    /// <summary>The second accent color, <c>a:accent2</c>.</summary>
    Accent2,

    /// <summary>The third accent color, <c>a:accent3</c>.</summary>
    Accent3,

    /// <summary>The fourth accent color, <c>a:accent4</c>.</summary>
    Accent4,

    /// <summary>The fifth accent color, <c>a:accent5</c>.</summary>
    Accent5,

    /// <summary>The sixth accent color, <c>a:accent6</c>.</summary>
    Accent6,

    /// <summary>The hyperlink color, <c>a:hlink</c>.</summary>
    Hyperlink,

    /// <summary>The followed hyperlink color, <c>a:folHlink</c>.</summary>
    FollowedHyperlink,
}
