// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Effects;

/// <summary>
/// The anchor of a shadow or reflection on the bounds of the content it is made from, one of nine positions (spec 03 section
/// 4.5, FR-DLS-043); the values correspond to the <c>algn</c> attribute of the OOXML <c>a:outerShdw</c> and <c>a:reflection</c> elements.
/// Scale and skew of the effect are applied about this anchor.
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the binary encoding. <see cref="TopLeft"/> is zero because it is the default of the enumeration.</remarks>
public enum EffectAlignment
{
    /// <summary>The top-left corner of the content bounds.</summary>
    TopLeft = 0,

    /// <summary>The middle of the top edge.</summary>
    Top = 1,

    /// <summary>The top-right corner.</summary>
    TopRight = 2,

    /// <summary>The middle of the left edge.</summary>
    Left = 3,

    /// <summary>The center.</summary>
    Center = 4,

    /// <summary>The middle of the right edge.</summary>
    Right = 5,

    /// <summary>The bottom-left corner.</summary>
    BottomLeft = 6,

    /// <summary>The middle of the bottom edge. The default of the constructors of <see cref="OuterShadowEffect"/> and <see cref="ReflectionEffect"/>, as in DrawingML.</summary>
    Bottom = 7,

    /// <summary>The bottom-right corner.</summary>
    BottomRight = 8,
}
