// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>The properties of fill, line, effects and 3D that resolve through a chain of their own (spec 10 section 6.1).</summary>
/// <remarks>Maps to the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum ShapeFormatProperty
{
    /// <summary>The fill.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Fill = 0,

    /// <summary>The fill of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineFill = 1,

    /// <summary>The width of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineWidth = 2,

    /// <summary>The cap of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineCap = 3,

    /// <summary>The compound type of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineCompound = 4,

    /// <summary>The alignment of the pen.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineAlignment = 5,

    /// <summary>The dash of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineDash = 6,

    /// <summary>The join of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineJoin = 7,

    /// <summary>The head end of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineHead = 8,

    /// <summary>The tail end of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineTail = 9,

    /// <summary>The sketch style of the line.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    LineSketch = 10,

    /// <summary>The effects.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Effects = 11,

    /// <summary>The 3D scene.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Scene3D = 12,

    /// <summary>The 3D shape.</summary>
    /// <remarks>A value of the DrawingML formatting whose resolved values it gives (<c>p:spPr</c>, <c>p:style</c> and the theme format scheme) (ECMA-376 Part 1).</remarks>
    Shape3D = 13,
}
