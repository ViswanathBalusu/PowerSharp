// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The built-in line defaults of FR-FMT-098, the last level of the effective formatting chain (spec 10 sections 6.1 and 6.2), and
/// the visibility rule of FR-FMT-099. They are defined here and nowhere else.
/// </summary>
/// <remarks>
/// <para>
/// A line sub-property takes the first value declared at the shape, the placeholder, the style reference and the theme; the values
/// below apply only when no level declares one. The built-in line has no fill, so a line is drawn only when some level declares a
/// fill other than <see cref="Fill.None"/>. A line whose width is absent at every level uses <see cref="Width"/> (SR-FMT-112); the
/// value is the one proposed by open question 1 of spec 10, to be confirmed by measuring PowerPoint output.
/// </para>
/// </remarks>
public static class LineDefaults
{
    /// <summary>The default line width, 9,525 EMU (0.75 point), used when <c>w</c> is absent at every level (FR-FMT-098, SR-FMT-112).</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly Length Width = new(9_525);

    /// <summary>The default cap of the line ends, <see cref="LineCap.Flat"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly LineCap Cap = LineCap.Flat;

    /// <summary>The default compound type, <see cref="CompoundLine.Single"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly CompoundLine Compound = CompoundLine.Single;

    /// <summary>The default pen alignment, <see cref="PenAlignment.Center"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly PenAlignment Alignment = PenAlignment.Center;

    /// <summary>The default decoration at both ends of a line, <see cref="LineEndType.None"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly LineEndType EndType = LineEndType.None;

    /// <summary>The default width of a line end decoration, <see cref="LineEndSize.Medium"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly LineEndSize EndWidth = LineEndSize.Medium;

    /// <summary>The default length of a line end decoration, <see cref="LineEndSize.Medium"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly LineEndSize EndLength = LineEndSize.Medium;

    /// <summary>The miter limit of a miter join that declares none, a ratio of 8 (800,000 units, FR-FMT-095).</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static readonly Ratio MiterLimit = new(800_000);

    /// <summary>Gets the default dash, the solid preset.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static LineDash Dash => LineDash.Solid;

    /// <summary>Gets the default join, <see cref="LineJoin.Round"/>.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static LineJoin Join => LineJoin.Round;

    /// <summary>Gets the default decoration of the head and the tail: no decoration, with medium width and medium length.</summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static LineEnd End { get; } = new(EndType, EndWidth, EndLength);

    /// <summary>
    /// Gets a line that declares every default of FR-FMT-098: width 9,525 EMU, flat caps, a single compound line, a centered pen, no
    /// fill, a solid dash, a round join and no line ends.
    /// </summary>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static LineProperties Properties { get; } = new(
        Width,
        Cap,
        Compound,
        Alignment,
        Formatting.Fill.None,
        LineDash.Solid,
        LineJoin.Round,
        End,
        End);

    /// <summary>
    /// Fills in the members that a line does not declare with the built-in defaults, so that every member of the result is declared
    /// (the last step of the resolution of spec 10 section 6.2). A declared member, including a declared <see cref="Fill.None"/>,
    /// is kept. A miter join that declares no limit is kept as it is; use <see cref="ResolveMiterLimit(MiterJoin)"/>. The sketched style has no built-in default
    /// (FR-FMT-098 lists none): a line that declares none keeps <see langword="null"/>, which is no sketch.
    /// </summary>
    /// <param name="line">The line after the declarations of all levels are applied, or <see langword="null"/> when no level declares a line.</param>
    /// <returns>A line with no <see langword="null"/> member, except <see cref="LineProperties.Sketch"/> when the line declares none.</returns>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static LineProperties Resolve(LineProperties? line)
    {
        if (line is null)
        {
            return Properties;
        }

        return new LineProperties(
            line.Width ?? Width,
            line.Cap ?? Cap,
            line.Compound ?? Compound,
            line.Alignment ?? Alignment,
            line.Fill ?? Formatting.Fill.None,
            line.Dash ?? LineDash.Solid,
            line.Join ?? LineJoin.Round,
            line.Head ?? End,
            line.Tail ?? End,
            line.Sketch);
    }

    /// <summary>Gets the miter limit of a miter join: the declared limit, or <see cref="MiterLimit"/> when it declares none (FR-FMT-095).</summary>
    /// <param name="join">The miter join.</param>
    /// <returns>The limit as a ratio.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="join"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static Ratio ResolveMiterLimit(MiterJoin join)
    {
        System.ArgumentNullException.ThrowIfNull(join);
        return join.Limit ?? MiterLimit;
    }

    /// <summary>
    /// Tells whether a line with a resolved fill is drawn (FR-FMT-099): only when the fill is not no-fill. A fill that is
    /// <see langword="null"/>, that is declared at no level, is the built-in no fill and is not drawn.
    /// </summary>
    /// <param name="resolvedFill">The fill after the declarations of all levels are applied, or <see langword="null"/> when none is declared.</param>
    /// <returns><see langword="true"/> for a solid, gradient or pattern fill; <see langword="false"/> for <see langword="null"/> and for no fill.</returns>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static bool IsVisible(Fill? resolvedFill)
    {
        return resolvedFill is not null and not NoFill;
    }

    /// <summary>
    /// Tells whether a line is drawn (FR-FMT-099). The line must be the resolved line: a <see langword="null"/> line, or a line that
    /// declares no fill, is not drawn because the built-in default has no fill.
    /// </summary>
    /// <param name="resolvedLine">The line after the declarations of all levels are applied, or <see langword="null"/> when none is declared.</param>
    /// <returns><see langword="true"/> when the line has a solid, gradient or pattern fill.</returns>
    /// <remarks>Part of the mapping of <c>a:ln</c> (ECMA-376 Part 1).</remarks>
    public static bool IsVisible(LineProperties? resolvedLine)
    {
        return IsVisible(resolvedLine?.Fill);
    }
}
