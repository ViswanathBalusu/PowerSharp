// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The properties of fill, line, effects and 3D that resolve through a chain of their own (spec 10 section 6.1).</summary>
public enum ShapeFormatProperty
{
    /// <summary>The fill.</summary>
    Fill = 0,

    /// <summary>The fill of the line.</summary>
    LineFill = 1,

    /// <summary>The width of the line.</summary>
    LineWidth = 2,

    /// <summary>The cap of the line.</summary>
    LineCap = 3,

    /// <summary>The compound type of the line.</summary>
    LineCompound = 4,

    /// <summary>The alignment of the pen.</summary>
    LineAlignment = 5,

    /// <summary>The dash of the line.</summary>
    LineDash = 6,

    /// <summary>The join of the line.</summary>
    LineJoin = 7,

    /// <summary>The head end of the line.</summary>
    LineHead = 8,

    /// <summary>The tail end of the line.</summary>
    LineTail = 9,

    /// <summary>The sketch style of the line.</summary>
    LineSketch = 10,

    /// <summary>The effects.</summary>
    Effects = 11,

    /// <summary>The 3D scene.</summary>
    Scene3D = 12,

    /// <summary>The 3D shape.</summary>
    Shape3D = 13,
}