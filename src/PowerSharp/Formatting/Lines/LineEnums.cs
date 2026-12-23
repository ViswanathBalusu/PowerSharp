// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Formatting;

// The closed enumerations of the line model (spec 10 section 3.3, FR-FMT-090, FR-FMT-096). The members are in the order of the
// schema tables of SR-FMT-050 and SR-FMT-054. The mapping to and from schema tokens belongs to the line reader and writer
// (T10.02.03, T10.02.04); a token that is not in the schema never becomes a member.

/// <summary>How the ends of a line are capped (<c>a:ln@cap</c>, <c>ST_LineCap</c>, FR-FMT-090).</summary>
/// <remarks>Maps to ST_LineCap (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum LineCap
{
    /// <summary>A round cap, token <c>rnd</c>.</summary>
    /// <remarks>A value of ST_LineCap (ECMA-376 Part 1).</remarks>
    Round,

    /// <summary>A square cap that extends half the line width past the end point, token <c>sq</c>.</summary>
    /// <remarks>A value of ST_LineCap (ECMA-376 Part 1).</remarks>
    Square,

    /// <summary>A flat cap that stops at the end point, token <c>flat</c>.</summary>
    /// <remarks>A value of ST_LineCap (ECMA-376 Part 1).</remarks>
    Flat,
}

/// <summary>How a line is built from parallel bands (<c>a:ln@cmpd</c>, <c>ST_CompoundLine</c>, FR-FMT-090).</summary>
/// <remarks>Maps to ST_CompoundLine (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum CompoundLine
{
    /// <summary>One band, token <c>sng</c>.</summary>
    /// <remarks>A value of ST_CompoundLine (ECMA-376 Part 1).</remarks>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the schema value 'sng' as CompoundLine.Single of spec 10 section 3.3.")]
    Single,

    /// <summary>Two bands of equal width, token <c>dbl</c>.</summary>
    /// <remarks>A value of ST_CompoundLine (ECMA-376 Part 1).</remarks>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the schema value 'dbl' as CompoundLine.Double of spec 10 section 3.3.")]
    Double,

    /// <summary>A thick band and a thin band, token <c>thickThin</c>.</summary>
    /// <remarks>A value of ST_CompoundLine (ECMA-376 Part 1).</remarks>
    ThickThin,

    /// <summary>A thin band and a thick band, token <c>thinThick</c>.</summary>
    /// <remarks>A value of ST_CompoundLine (ECMA-376 Part 1).</remarks>
    ThinThick,

    /// <summary>Three bands, a thick one between two thin ones, token <c>tri</c>.</summary>
    /// <remarks>A value of ST_CompoundLine (ECMA-376 Part 1).</remarks>
    Triple,
}

/// <summary>Where the pen sits relative to the outline of a shape (<c>a:ln@algn</c>, <c>ST_PenAlignment</c>, FR-FMT-090).</summary>
/// <remarks>Maps to ST_PenAlignment (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum PenAlignment
{
    /// <summary>The line is centered on the outline, token <c>ctr</c>.</summary>
    /// <remarks>A value of ST_PenAlignment (ECMA-376 Part 1).</remarks>
    Center,

    /// <summary>The line is drawn inside the outline of a closed path, token <c>in</c>.</summary>
    /// <remarks>A value of ST_PenAlignment (ECMA-376 Part 1).</remarks>
    Inset,
}

/// <summary>The decoration at an end of a line (<c>a:headEnd@type</c> and <c>a:tailEnd@type</c>, <c>ST_LineEndType</c>, FR-FMT-096).</summary>
/// <remarks>Maps to ST_LineEndType (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum LineEndType
{
    /// <summary>No decoration, token <c>none</c>.</summary>
    /// <remarks>A value of ST_LineEndType (ECMA-376 Part 1).</remarks>
    None,

    /// <summary>An open triangle, token <c>triangle</c>.</summary>
    /// <remarks>A value of ST_LineEndType (ECMA-376 Part 1).</remarks>
    Triangle,

    /// <summary>A stealth arrowhead, token <c>stealth</c>.</summary>
    /// <remarks>A value of ST_LineEndType (ECMA-376 Part 1).</remarks>
    Stealth,

    /// <summary>A diamond, token <c>diamond</c>.</summary>
    /// <remarks>A value of ST_LineEndType (ECMA-376 Part 1).</remarks>
    Diamond,

    /// <summary>An oval, token <c>oval</c>.</summary>
    /// <remarks>A value of ST_LineEndType (ECMA-376 Part 1).</remarks>
    Oval,

    /// <summary>An open arrow, token <c>arrow</c>.</summary>
    /// <remarks>A value of ST_LineEndType (ECMA-376 Part 1).</remarks>
    Arrow,
}

/// <summary>The width or the length of a line end decoration (<c>ST_LineEndWidth</c> and <c>ST_LineEndLength</c>, FR-FMT-096).</summary>
/// <remarks>Maps to ST_LineEndWidth and ST_LineEndLength (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public enum LineEndSize
{
    /// <summary>Small, token <c>sm</c>.</summary>
    /// <remarks>A value of ST_LineEndWidth and ST_LineEndLength (ECMA-376 Part 1).</remarks>
    Small,

    /// <summary>Medium, token <c>med</c>.</summary>
    /// <remarks>A value of ST_LineEndWidth and ST_LineEndLength (ECMA-376 Part 1).</remarks>
    Medium,

    /// <summary>Large, token <c>lg</c>.</summary>
    /// <remarks>A value of ST_LineEndWidth and ST_LineEndLength (ECMA-376 Part 1).</remarks>
    Large,
}
