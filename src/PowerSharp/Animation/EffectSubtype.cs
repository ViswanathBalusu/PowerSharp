// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>The names of the options of effects, mostly directions (FR-ANI-172). The same name stands for different numbers in different presets; <see cref="EffectPresets.Resolve"/> gives the number.</summary>
public enum EffectSubtype
{
    /// <summary>No option. Presets that have options take their own default for it.</summary>
    None = 0,

    /// <summary>Across.</summary>
    Across = 1,

    /// <summary>Bottom.</summary>
    Bottom = 2,

    /// <summary>Bottom left.</summary>
    BottomLeft = 3,

    /// <summary>Bottom right.</summary>
    BottomRight = 4,

    /// <summary>Center.</summary>
    Center = 5,

    /// <summary>Object center.</summary>
    ObjectCenter = 6,

    /// <summary>Slide center.</summary>
    SlideCenter = 7,

    /// <summary>Clockwise.</summary>
    Clockwise = 8,

    /// <summary>Counter clockwise.</summary>
    CounterClockwise = 9,

    /// <summary>Gradual change of the color through the hues, clockwise.</summary>
    GradualAndCycleClockwise = 10,

    /// <summary>Gradual change of the color through the hues, counterclockwise.</summary>
    GradualAndCycleCounterClockwise = 11,

    /// <summary>Down.</summary>
    Down = 12,

    /// <summary>Down left.</summary>
    DownLeft = 13,

    /// <summary>Down right.</summary>
    DownRight = 14,

    /// <summary>All caps text.</summary>
    FontAllCaps = 15,

    /// <summary>Bold text.</summary>
    FontBold = 16,

    /// <summary>Italic text.</summary>
    FontItalic = 17,

    /// <summary>Shadow text.</summary>
    FontShadow = 18,

    /// <summary>Strikethrough text.</summary>
    FontStrikethrough = 19,

    /// <summary>Underline text.</summary>
    FontUnderline = 20,

    /// <summary>Gradual change of the value.</summary>
    Gradual = 21,

    /// <summary>Horizontal.</summary>
    Horizontal = 22,

    /// <summary>Horizontal in.</summary>
    HorizontalIn = 23,

    /// <summary>Horizontal out.</summary>
    HorizontalOut = 24,

    /// <summary>In.</summary>
    In = 25,

    /// <summary>In bottom.</summary>
    InBottom = 26,

    /// <summary>In center.</summary>
    InCenter = 27,

    /// <summary>In slightly.</summary>
    InSlightly = 28,

    /// <summary>Instant change of the value.</summary>
    Instant = 29,

    /// <summary>Left.</summary>
    Left = 30,

    /// <summary>A name of the inventory that no preset supports.</summary>
    OrdinalMask = 31,

    /// <summary>Out.</summary>
    Out = 32,

    /// <summary>Out bottom.</summary>
    OutBottom = 33,

    /// <summary>Out center.</summary>
    OutCenter = 34,

    /// <summary>Out slightly.</summary>
    OutSlightly = 35,

    /// <summary>Right.</summary>
    Right = 36,

    /// <summary>Slightly.</summary>
    Slightly = 37,

    /// <summary>Top.</summary>
    Top = 38,

    /// <summary>Top left.</summary>
    TopLeft = 39,

    /// <summary>Top right.</summary>
    TopRight = 40,

    /// <summary>Up.</summary>
    Up = 41,

    /// <summary>Up left.</summary>
    UpLeft = 42,

    /// <summary>Up right.</summary>
    UpRight = 43,

    /// <summary>Vertical.</summary>
    Vertical = 44,

    /// <summary>Vertical in.</summary>
    VerticalIn = 45,

    /// <summary>Vertical out.</summary>
    VerticalOut = 46,

    /// <summary>A wheel with 1 spoke.</summary>
    Wheel1 = 47,

    /// <summary>A wheel with 2 spokes.</summary>
    Wheel2 = 48,

    /// <summary>A wheel with 3 spokes.</summary>
    Wheel3 = 49,

    /// <summary>A wheel with 4 spokes.</summary>
    Wheel4 = 50,

    /// <summary>A wheel with 8 spokes.</summary>
    Wheel8 = 51,
}
