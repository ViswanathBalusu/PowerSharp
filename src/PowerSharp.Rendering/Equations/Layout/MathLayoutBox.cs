// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>A child box placed inside another box.</summary>
/// <param name="X">The distance of the left edge of the child from the left edge of the parent, in points.</param>
/// <param name="Y">The distance of the baseline of the child below the baseline of the parent, in points (negative above it).</param>
/// <param name="Box">The child box.</param>
internal readonly record struct MathPositionedBox(float X, float Y, MathLayoutBox Box);

/// <summary>What a box draws itself, below its children (chapter 19 section 7.2, FR-MTH-210).</summary>
/// <param name="Format">The formatting that the content declares, or <see langword="null"/> for that of the text around the equation (RR-MTH-003, RR-MTH-004).</param>
internal abstract record MathBoxContent(RunProperties? Format);

/// <summary>Glyphs, placed from the origin of the box.</summary>
/// <param name="Text">The text that <see cref="MathPlacedGlyph.Cluster"/> indexes.</param>
/// <param name="Glyphs">The glyphs in drawing order.</param>
/// <param name="Format">The formatting.</param>
internal sealed record MathGlyphContent(string Text, IReadOnlyList<MathPlacedGlyph> Glyphs, RunProperties? Format) : MathBoxContent(Format);

/// <summary>A rule: a filled rectangle that is the box itself (RR-MTH-002).</summary>
/// <param name="Format">The formatting.</param>
internal sealed record MathRuleContent(RunProperties? Format) : MathBoxContent(Format);

/// <summary>A synthesized shape: a filled path in points from the origin of the box (RR-MTH-009).</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Format">The formatting.</param>
internal sealed record MathShapeContent(MathShape Shape, RunProperties? Format) : MathBoxContent(Format);

/// <summary>
/// The result of laying out a part of an equation (FR-MTH-182; chapter 19 §3): a box with a width, an ascent above and a descent below
/// its baseline, an italic correction, what it draws, and the child boxes placed in it.
/// </summary>
/// <remarks>
/// All lengths are in points. A box is immutable: its children are copied when it is created. The origin of a box is the left end of
/// its baseline; the vertical axis points down, so a child with a negative <see cref="MathPositionedBox.Y"/> sits above the baseline.
/// </remarks>
internal sealed class MathLayoutBox
{
    private static readonly MathPositionedBox[] s_noChildren = [];

    private readonly MathPositionedBox[] _children;

    /// <summary>Initializes a box.</summary>
    /// <param name="width">The advance width, 0 or more.</param>
    /// <param name="ascent">The extent above the baseline (negative when the content lies below it).</param>
    /// <param name="descent">The extent below the baseline (negative when the content lies above it).</param>
    /// <param name="italicCorrection">The italic correction: how far the ink of the last glyph overhangs the advance, 0 when there is none.</param>
    /// <param name="children">The positioned child boxes, in drawing order; <see langword="null"/> for none.</param>
    /// <param name="content">What the box draws itself; <see langword="null"/> for nothing.</param>
    /// <exception cref="ArgumentOutOfRangeException">A measure is not finite, or <paramref name="width"/> is negative.</exception>
    /// <exception cref="ArgumentException">A child has no box.</exception>
    public MathLayoutBox(float width, float ascent, float descent, float italicCorrection = 0, IReadOnlyList<MathPositionedBox>? children = null, MathBoxContent? content = null)
    {
        Content = content;
        Width = RequireFinite(width, nameof(width));
        if (width < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width of a box is not negative.");
        }

        Ascent = RequireFinite(ascent, nameof(ascent));
        Descent = RequireFinite(descent, nameof(descent));
        ItalicCorrection = RequireFinite(italicCorrection, nameof(italicCorrection));

        if (children is null || children.Count == 0)
        {
            _children = s_noChildren;
            return;
        }

        var copy = new MathPositionedBox[children.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            MathPositionedBox child = children[i];
            if (child.Box is null)
            {
                throw new ArgumentException("A positioned child has no box.", nameof(children));
            }

            _ = RequireFinite(child.X, nameof(children));
            _ = RequireFinite(child.Y, nameof(children));
            copy[i] = child;
        }

        _children = copy;
    }

    /// <summary>Gets the box of no size and no content.</summary>
    public static MathLayoutBox Empty { get; } = new(0, 0, 0);

    /// <summary>Gets the advance width in points.</summary>
    public float Width { get; }

    /// <summary>Gets the extent above the baseline in points.</summary>
    public float Ascent { get; }

    /// <summary>Gets the extent below the baseline in points.</summary>
    public float Descent { get; }

    /// <summary>Gets the italic correction in points: how far the ink of the last glyph overhangs the advance.</summary>
    public float ItalicCorrection { get; }

    /// <summary>Gets what the box draws itself, or <see langword="null"/>.</summary>
    public MathBoxContent? Content { get; }

    /// <summary>Gets the width with the overhang of the last glyph, which is the room the box takes as an argument of a structure.</summary>
    public float FullWidth => Math.Max(0, Width + ItalicCorrection);

    /// <summary>Gets the height of the box: <see cref="Ascent"/> plus <see cref="Descent"/>.</summary>
    public float Height => Ascent + Descent;

    /// <summary>Gets the positioned child boxes in drawing order.</summary>
    public IReadOnlyList<MathPositionedBox> Children => _children;

    /// <summary>Creates a rule.</summary>
    /// <param name="width">The width.</param>
    /// <param name="thickness">The thickness.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>A box whose baseline is the bottom edge of the rule.</returns>
    public static MathLayoutBox Rule(float width, float thickness, RunProperties? format)
    {
        return new MathLayoutBox(width, thickness, 0, content: new MathRuleContent(format));
    }

    /// <summary>Creates a box that draws a synthesized shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="format">The formatting.</param>
    /// <returns>The box, with the metrics of the shape.</returns>
    public static MathLayoutBox OfShape(MathShape shape, RunProperties? format)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return new MathLayoutBox(shape.Width, shape.Ascent, shape.Descent, content: new MathShapeContent(shape, format));
    }

    /// <summary>Creates the same box with other metrics.</summary>
    /// <param name="width">The width.</param>
    /// <param name="ascent">The ascent.</param>
    /// <param name="descent">The descent.</param>
    /// <returns>The box.</returns>
    public MathLayoutBox WithMetrics(float width, float ascent, float descent)
    {
        return new MathLayoutBox(width, ascent, descent, 0, _children, Content);
    }

    private static float RequireFinite(float value, string name)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "A measure of a box is finite.");
        }

        return value;
    }
}
