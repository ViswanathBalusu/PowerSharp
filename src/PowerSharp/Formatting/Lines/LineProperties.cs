// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The declared properties of a line (<c>a:ln</c>, FR-FMT-090): width, cap, compound type, pen alignment, fill, join, head end
/// and tail end, and the sketched style. Every member is a declared value: <see langword="null"/> means that the line declares nothing and the value is
/// inherited from the style, the placeholder or the theme (IR-FMT-002); the built-in defaults of FR-FMT-098 apply only when no
/// level declares a value.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable and has value equality, so one instance can be shared by shapes, table cell borders, text outlines
/// and chart elements (IR-FMT-001). Use a <see langword="with"/> expression, <see cref="With"/> or <see cref="Solid"/> to derive
/// a changed copy; assigning <see langword="null"/> in a <see langword="with"/> expression removes a declared member.
/// </para>
/// <para>
/// Two checks hold for every instance, however it is made. The width is within 0 to 20,116,800 EMU (FR-FMT-091,
/// <c>ST_LineWidth</c>; <see cref="MinWidth"/> and <see cref="MaxWidth"/>), and the fill is no fill, a solid fill, a gradient
/// fill or a pattern fill (FR-FMT-092, invariant 1 of spec 10 section 3.4): a picture fill or a group fill is rejected.
/// </para>
/// <para>
/// The sketched style (<see cref="Sketch"/>, FR-FMT-097) is kept in the line like the other members; the file mapping of <c>ask:lineSketchStyleProps</c> is in spec 10 SR-FMT-055.
/// </para>
/// </remarks>
public sealed record LineProperties
{
    /// <summary>The smallest declarable line width, 0 EMU: a hairline of one device pixel when drawn (FR-FMT-100).</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly Length MinWidth = Length.Zero;

    /// <summary>The largest declarable line width, 20,116,800 EMU (1,584 points, <c>ST_LineWidth</c>, FR-FMT-091).</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly Length MaxWidth = new(20_116_800);

    private readonly Length? _width;
    private readonly LineCap? _cap;
    private readonly CompoundLine? _compound;
    private readonly PenAlignment? _alignment;
    private readonly Fill? _fill;

    /// <summary>Initializes a line from its declared members; every member is optional and <see langword="null"/> declares nothing.</summary>
    /// <param name="width">The line width (<c>w</c>), from 0 to 20,116,800 EMU.</param>
    /// <param name="cap">The cap of the line ends (<c>cap</c>).</param>
    /// <param name="compound">The compound type (<c>cmpd</c>).</param>
    /// <param name="alignment">The pen alignment (<c>algn</c>).</param>
    /// <param name="fill">The line fill: no fill, a solid fill, a gradient fill or a pattern fill.</param>
    /// <param name="dash">The dash: a preset (<c>a:prstDash</c>) or a custom dash (<c>a:custDash</c>).</param>
    /// <param name="join">The join: round, bevel or miter.</param>
    /// <param name="head">The decoration at the start of the line (<c>a:headEnd</c>).</param>
    /// <param name="tail">The decoration at the end of the line (<c>a:tailEnd</c>).</param>
    /// <param name="sketch">The sketched style (<c>ask:lineSketchStyleProps</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is outside 0 to 20,116,800 EMU, or an enumeration value is not a defined member.</exception>
    /// <exception cref="ArgumentException"><paramref name="fill"/> is a picture fill or a group fill.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineProperties(
        Length? width = null,
        LineCap? cap = null,
        CompoundLine? compound = null,
        PenAlignment? alignment = null,
        Fill? fill = null,
        LineDash? dash = null,
        LineJoin? join = null,
        LineEnd? head = null,
        LineEnd? tail = null,
        LineSketch? sketch = null)
    {
        ValidateWidth(width, nameof(width));
        LineValidation.RequireDefined(cap, nameof(cap));
        LineValidation.RequireDefined(compound, nameof(compound));
        LineValidation.RequireDefined(alignment, nameof(alignment));
        ValidateFill(fill, nameof(fill));
        _width = width;
        _cap = cap;
        _compound = compound;
        _alignment = alignment;
        _fill = fill;
        Dash = dash;
        Join = join;
        Head = head;
        Tail = tail;
        Sketch = sketch;
    }

    /// <summary>Gets the declared width (<c>w</c>), or <see langword="null"/> when not declared. Zero is a hairline.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is below 0 or above 20,116,800 EMU.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public Length? Width
    {
        get => _width;
        init
        {
            ValidateWidth(value, nameof(value));
            _width = value;
        }
    }

    /// <summary>Gets the declared cap of the line ends (<c>cap</c>), or <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineCap? Cap
    {
        get => _cap;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _cap = value;
        }
    }

    /// <summary>Gets the declared compound type (<c>cmpd</c>), or <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public CompoundLine? Compound
    {
        get => _compound;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _compound = value;
        }
    }

    /// <summary>Gets the declared pen alignment (<c>algn</c>), or <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public PenAlignment? Alignment
    {
        get => _alignment;
        init
        {
            LineValidation.RequireDefined(value, nameof(value));
            _alignment = value;
        }
    }

    /// <summary>
    /// Gets the declared line fill: <see cref="NoFill"/>, <see cref="SolidFill"/>, <see cref="GradientFill"/> or
    /// <see cref="PatternFill"/>, or <see langword="null"/> when not declared. <see cref="Fill.None"/> is a declared <c>a:noFill</c>
    /// and is distinct from <see langword="null"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The value assigned in an object initializer or <see langword="with"/> expression is a picture fill or a group fill.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public Fill? Fill
    {
        get => _fill;
        init
        {
            ValidateFill(value, nameof(value));
            _fill = value;
        }
    }

    /// <summary>Gets the declared dash (<c>a:prstDash</c> or <c>a:custDash</c>), or <see langword="null"/> when not declared, which resolves to solid (FR-FMT-098).</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineDash? Dash { get; init; }

    /// <summary>Gets the declared join (<c>a:round</c>, <c>a:bevel</c> or <c>a:miter</c>), or <see langword="null"/> when not declared.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineJoin? Join { get; init; }

    /// <summary>Gets the declared decoration at the start of the line (<c>a:headEnd</c>), or <see langword="null"/> when not declared.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineEnd? Head { get; init; }

    /// <summary>Gets the declared decoration at the end of the line (<c>a:tailEnd</c>), or <see langword="null"/> when not declared.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineEnd? Tail { get; init; }

    /// <summary>
    /// Gets the declared sketched style (<c>ask:lineSketchStyleProps</c>, [MS-ODRAWXML]), or <see langword="null"/> when not declared, which resolves to no sketch (FR-FMT-097).
    /// A sketch of type <see cref="LineSketchType.None"/> is a declared sketch that has no effect.
    /// </summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineSketch? Sketch { get; init; }

    /// <summary>Creates a line with a solid fill and a width, declaring nothing else.</summary>
    /// <param name="color">The declared color with its ordered transforms.</param>
    /// <param name="width">The line width, from 0 to 20,116,800 EMU.</param>
    /// <returns>A line of <paramref name="color"/> and <paramref name="width"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is outside 0 to 20,116,800 EMU.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static LineProperties Solid(ColorSpec color, Length width)
    {
        return new LineProperties(width: width, fill: Formatting.Fill.Solid(color));
    }

    /// <summary>
    /// Returns a copy with the members that are not <see langword="null"/> replaced. A <see langword="null"/> argument keeps the
    /// current member; to remove a declared member use a <see langword="with"/> expression.
    /// </summary>
    /// <param name="width">The new width, or <see langword="null"/> to keep the current one.</param>
    /// <param name="color">The color of a new solid fill, or <see langword="null"/> to keep the current fill.</param>
    /// <param name="cap">The new cap, or <see langword="null"/> to keep the current one.</param>
    /// <param name="compound">The new compound type, or <see langword="null"/> to keep the current one.</param>
    /// <param name="alignment">The new pen alignment, or <see langword="null"/> to keep the current one.</param>
    /// <param name="dash">The new dash, or <see langword="null"/> to keep the current one.</param>
    /// <param name="join">The new join, or <see langword="null"/> to keep the current one.</param>
    /// <param name="head">The new head end, or <see langword="null"/> to keep the current one.</param>
    /// <param name="tail">The new tail end, or <see langword="null"/> to keep the current one.</param>
    /// <param name="sketch">The new sketched style, or <see langword="null"/> to keep the current one.</param>
    /// <returns>The changed copy, or this line when nothing is replaced.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is outside 0 to 20,116,800 EMU, or an enumeration value is not a defined member.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public LineProperties With(
        Length? width = null,
        ColorSpec? color = null,
        LineCap? cap = null,
        CompoundLine? compound = null,
        PenAlignment? alignment = null,
        LineDash? dash = null,
        LineJoin? join = null,
        LineEnd? head = null,
        LineEnd? tail = null,
        LineSketch? sketch = null)
    {
        return new LineProperties(
            width ?? _width,
            cap ?? _cap,
            compound ?? _compound,
            alignment ?? _alignment,
            color is null ? _fill : Formatting.Fill.Solid(color),
            dash ?? Dash,
            join ?? Join,
            head ?? Head,
            tail ?? Tail,
            sketch ?? Sketch);
    }

    /// <summary>Deconstructs the line into its members.</summary>
    /// <param name="width">The width.</param>
    /// <param name="cap">The cap.</param>
    /// <param name="compound">The compound type.</param>
    /// <param name="alignment">The pen alignment.</param>
    /// <param name="fill">The fill.</param>
    /// <param name="dash">The dash.</param>
    /// <param name="join">The join.</param>
    /// <param name="head">The head end.</param>
    /// <param name="tail">The tail end.</param>
    /// <param name="sketch">The sketched style.</param>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(
        out Length? width,
        out LineCap? cap,
        out CompoundLine? compound,
        out PenAlignment? alignment,
        out Fill? fill,
        out LineDash? dash,
        out LineJoin? join,
        out LineEnd? head,
        out LineEnd? tail,
        out LineSketch? sketch)
    {
        width = _width;
        cap = _cap;
        compound = _compound;
        alignment = _alignment;
        fill = _fill;
        dash = Dash;
        join = Join;
        head = Head;
        tail = Tail;
        sketch = Sketch;
    }

    private static void ValidateWidth(Length? width, string paramName)
    {
        if (width is { } value && (value < MinWidth || value > MaxWidth))
        {
            throw new ArgumentOutOfRangeException(paramName, value.Emu, "A line width is from 0 to 20,116,800 EMU (ST_LineWidth).");
        }
    }

    private static void ValidateFill(Fill? fill, string paramName)
    {
        if (fill is PictureFill or GroupFill)
        {
            throw new ArgumentException("A line fill is no fill, a solid fill, a gradient fill or a pattern fill; a picture fill or a group fill is not allowed.", paramName);
        }
    }
}
