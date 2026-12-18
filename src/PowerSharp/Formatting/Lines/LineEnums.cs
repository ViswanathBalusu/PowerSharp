// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Formatting;

// The closed enumerations of the line model (spec 10 section 3.3, FR-FMT-090, FR-FMT-096). The members are in the order of the
// schema tables of SR-FMT-050 and SR-FMT-054. The mapping to and from schema tokens belongs to the line reader and writer
// (T10.02.03, T10.02.04); a token that is not in the schema never becomes a member.

/// <summary>How the ends of a line are capped (<c>a:ln@cap</c>, <c>ST_LineCap</c>, FR-FMT-090).</summary>
public enum LineCap
{
    /// <summary>A round cap, token <c>rnd</c>.</summary>
    Round,

    /// <summary>A square cap that extends half the line width past the end point, token <c>sq</c>.</summary>
    Square,

    /// <summary>A flat cap that stops at the end point, token <c>flat</c>.</summary>
    Flat,
}

/// <summary>How a line is built from parallel bands (<c>a:ln@cmpd</c>, <c>ST_CompoundLine</c>, FR-FMT-090).</summary>
public enum CompoundLine
{
    /// <summary>One band, token <c>sng</c>.</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the schema value 'sng' as CompoundLine.Single of spec 10 section 3.3.")]
    Single,

    /// <summary>Two bands of equal width, token <c>dbl</c>.</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the schema value 'dbl' as CompoundLine.Double of spec 10 section 3.3.")]
    Double,

    /// <summary>A thick band and a thin band, token <c>thickThin</c>.</summary>
    ThickThin,

    /// <summary>A thin band and a thick band, token <c>thinThick</c>.</summary>
    ThinThick,

    /// <summary>Three bands, a thick one between two thin ones, token <c>tri</c>.</summary>
    Triple,
}

/// <summary>Where the pen sits relative to the outline of a shape (<c>a:ln@algn</c>, <c>ST_PenAlignment</c>, FR-FMT-090).</summary>
public enum PenAlignment
{
    /// <summary>The line is centered on the outline, token <c>ctr</c>.</summary>
    Center,

    /// <summary>The line is drawn inside the outline of a closed path, token <c>in</c>.</summary>
    Inset,
}

/// <summary>The decoration at an end of a line (<c>a:headEnd@type</c> and <c>a:tailEnd@type</c>, <c>ST_LineEndType</c>, FR-FMT-096).</summary>
public enum LineEndType
{
    /// <summary>No decoration, token <c>none</c>.</summary>
    None,

    /// <summary>An open triangle, token <c>triangle</c>.</summary>
    Triangle,

    /// <summary>A stealth arrowhead, token <c>stealth</c>.</summary>
    Stealth,

    /// <summary>A diamond, token <c>diamond</c>.</summary>
    Diamond,

    /// <summary>An oval, token <c>oval</c>.</summary>
    Oval,

    /// <summary>An open arrow, token <c>arrow</c>.</summary>
    Arrow,
}

/// <summary>The width or the length of a line end decoration (<c>ST_LineEndWidth</c> and <c>ST_LineEndLength</c>, FR-FMT-096).</summary>
public enum LineEndSize
{
    /// <summary>Small, token <c>sm</c>.</summary>
    Small,

    /// <summary>Medium, token <c>med</c>.</summary>
    Medium,

    /// <summary>Large, token <c>lg</c>.</summary>
    Large,
}
