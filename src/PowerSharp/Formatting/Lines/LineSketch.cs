// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Formatting;

/// <summary>The hand-drawn effect of a sketched line (<c>ask:type</c> of <c>ask:lineSketchStyleProps</c>, [MS-ODRAWXML] 2.38.3.3, FR-FMT-097).</summary>
/// <remarks>Maps to the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
public enum LineSketchType
{
    /// <summary>No sketch effect, element <c>ask:lineSketchNone</c>; the same as a line that declares no sketch.</summary>
    /// <remarks>A value of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    None,

    /// <summary>Each edge of the outline becomes one big gentle curve, element <c>ask:lineSketchCurved</c>.</summary>
    /// <remarks>A value of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    Curved,

    /// <summary>An imperfectly drawn line, element <c>ask:lineSketchFreehand</c>.</summary>
    /// <remarks>A value of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    Freehand,

    /// <summary>An exaggerated oscillation, as if drawn purposely messy, element <c>ask:lineSketchScribble</c>.</summary>
    /// <remarks>A value of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    Scribble,
}

/// <summary>
/// The sketched style of a line (<c>ask:lineSketchStyleProps</c> in <c>a:ln/a:extLst</c>, [MS-ODRAWXML] 2.38.1.1, FR-FMT-097, SR-FMT-055): the sketch effect and the seed of
/// its pseudo-random noise.
/// </summary>
/// <remarks>
/// <para>
/// The seed is kept as declared (attribute <c>sd</c>, <c>ST_LineSketchSeed</c>, an unsigned 32-bit integer): <see langword="null"/> means that the file declares none. Office
/// uses the seed to draw the same path again for the same shape, so two sketches are equal only when their seeds are equal; a sketch of type <see cref="LineSketchType.None"/>
/// draws nothing, whatever its seed.
/// </para>
/// <para>
/// The geometry child of the element (<c>a:prstGeom</c> or <c>a:custGeom</c>) is not a member: it describes the shape that the line belongs to, and the file reader and writer
/// keep it as it was read (SR-FMT-055). The record is immutable; the type must be a defined member of <see cref="LineSketchType"/>.
/// </para>
/// </remarks>
public sealed record LineSketch
{
    private readonly LineSketchType _type;

    /// <summary>Initializes a sketched style.</summary>
    /// <param name="type">The sketch effect.</param>
    /// <param name="seed">The seed of the noise (<c>sd</c>), or <see langword="null"/> when none is declared.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined member of <see cref="LineSketchType"/>.</exception>
    /// <remarks>Part of the mapping of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    public LineSketch(LineSketchType type, uint? seed = null)
    {
        LineValidation.RequireDefined(type, nameof(type));
        _type = type;
        Seed = seed;
    }

    /// <summary>Gets the sketch effect (<c>ask:type</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    public LineSketchType Type
    {
        get => _type;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _type = value;
        }
    }

    /// <summary>Gets the seed of the noise (<c>sd</c>), or <see langword="null"/> when none is declared.</summary>
    /// <remarks>Part of the mapping of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    public uint? Seed { get; init; }

    /// <summary>Deconstructs the sketch into its members.</summary>
    /// <param name="type">The sketch effect.</param>
    /// <param name="seed">The seed.</param>
    /// <remarks>Part of the mapping of the sketched line extension of <c>a:ln</c>, which is no part of ECMA-376.</remarks>
    public void Deconstruct(out LineSketchType type, out uint? seed)
    {
        type = _type;
        seed = Seed;
    }
}
