// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// A slot of the theme color scheme: one member for each <c>ST_SchemeColorVal</c> token (FR-CORE-137) plus
/// <see cref="Unknown"/>. The member order is the order of the tables in <see cref="ColorTokens"/>; map members
/// to and from the exact schema tokens with <see cref="ColorTokens"/>, not with the member names.
/// </summary>
public enum SchemeColor
{
    /// <summary>The first background color, token <c>bg1</c>.</summary>
    Background1,

    /// <summary>The first text color, token <c>tx1</c>.</summary>
    Text1,

    /// <summary>The second background color, token <c>bg2</c>.</summary>
    Background2,

    /// <summary>The second text color, token <c>tx2</c>.</summary>
    Text2,

    /// <summary>The first accent color, token <c>accent1</c>.</summary>
    Accent1,

    /// <summary>The second accent color, token <c>accent2</c>.</summary>
    Accent2,

    /// <summary>The third accent color, token <c>accent3</c>.</summary>
    Accent3,

    /// <summary>The fourth accent color, token <c>accent4</c>.</summary>
    Accent4,

    /// <summary>The fifth accent color, token <c>accent5</c>.</summary>
    Accent5,

    /// <summary>The sixth accent color, token <c>accent6</c>.</summary>
    Accent6,

    /// <summary>The hyperlink color, token <c>hlink</c>.</summary>
    Hyperlink,

    /// <summary>The followed hyperlink color, token <c>folHlink</c>.</summary>
    FollowedHyperlink,

    /// <summary>The color of the style in scope (a style reference color), token <c>phClr</c>.</summary>
    PlaceholderColor,

    /// <summary>The first dark color of the scheme, token <c>dk1</c>.</summary>
    Dark1,

    /// <summary>The first light color of the scheme, token <c>lt1</c>.</summary>
    Light1,

    /// <summary>The second dark color of the scheme, token <c>dk2</c>.</summary>
    Dark2,

    /// <summary>The second light color of the scheme, token <c>lt2</c>.</summary>
    Light2,

    /// <summary>A token that is not an <c>ST_SchemeColorVal</c> value; it has no schema token of its own.</summary>
    Unknown,
}
