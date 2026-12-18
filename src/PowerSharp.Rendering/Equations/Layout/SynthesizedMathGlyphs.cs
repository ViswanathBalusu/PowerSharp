// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>
/// The stretchy characters of the degraded math layout drawn as filled paths (chapter 19 section 6.7, FR-MTH-181, RR-MTH-009; T19.12.03):
/// parentheses as tapered arcs, brackets, floors, ceilings and bars as rectangles, braces as cubic curves, angle brackets as chevrons,
/// radical signs as a tick and two diagonals joined to the overbar, and arrows as a shaft with triangular heads. The layout uses them
/// when the math font has no glyph variants or assembly for the target size (section 6.6.6, step 4).
/// </summary>
/// <remarks>
/// <para>
/// The shapes follow the proportions of the TeX math fonts. Their widths in em are 0.28 for a bar, 0.5 for a double bar, a brace and a
/// vertical arrow, 0.3 for a bracket, floor and ceiling, 0.35 for a parenthesis and an angle bracket, and 0.833 for a radical sign; a
/// horizontal shape is as wide as the size it is stretched to. The stroke is 1.5 θ thick (θ is the rule thickness) and at most 0.1 em.
/// Vertical shapes are centered on the math axis; a radical sign is placed by its own ascent and descent
/// (<see cref="SynthesizeRadical"/>). Arrows are as long as the size asked for; a shape is never shorter than 0.6 em.
/// </para>
/// <para>
/// The paths are in points, with the origin at the left end of the baseline and the y axis pointing down. They are filled with the
/// non-zero rule: a shape with more than one contour (arrows, the double bar) has contours of one direction. Over and under
/// shapes (braces, brackets and parentheses, U+23B4, U+23B5, U+23DC to U+23DF) sit on the baseline with the ink above it for the
/// over shapes and below it for the under shapes; arrows are centered on the math axis. The output depends only on the arguments.
/// </para>
/// </remarks>
internal static class SynthesizedMathGlyphs
{
    /// <summary>The shortest length of a synthesized shape in em: 0.6.</summary>
    public const float MinimumLengthEm = 0.6f;

    /// <summary>The greatest stroke thickness in em: 0.1.</summary>
    public const float MaximumStrokeEm = 0.1f;

    // The cubic Bézier constant of a quarter circle, 4 / 3 × (sqrt(2) - 1).
    private const float QuarterCircle = 0.5522848f;

    // The ink of the shapes that rotate (braces, brackets and parentheses) lies between these fractions of their width.
    private const float InkStart = 0.2f;
    private const float InkEnd = 0.8f;

    private enum ShapeKind
    {
        Bar,
        DoubleBar,
        Bracket,
        Floor,
        Ceiling,
        Parenthesis,
        Brace,
        Angle,
        Radical,
        Arrow,
        DoubleArrow,
    }

    /// <summary>Tells whether a character can be synthesized.</summary>
    /// <param name="codePoint">The character.</param>
    /// <returns><see langword="true"/> for the delimiters, bars, radical signs, arrows and horizontal braces, brackets and parentheses listed on <see cref="TryGetDirection"/>.</returns>
    public static bool CanSynthesize(int codePoint)
    {
        return TryGetShape(codePoint, out _);
    }

    /// <summary>Gets the direction in which a character stretches.</summary>
    /// <param name="codePoint">
    /// The character. Vertical: U+0028, U+0029, U+005B, U+005D, U+007B, U+007D, U+007C, U+2223, U+2016, U+2225, U+2308 to U+230B, U+27E8,
    /// U+27E9, U+2329, U+232A, the radical signs U+221A to U+221C and the arrows U+2191, U+2193, U+2195, U+21D1, U+21D3 and U+21D5.
    /// Horizontal: U+2190, U+2192, U+2194, U+21D0, U+21D2, U+21D4, U+27F5 to U+27FA, U+23B4, U+23B5 and U+23DC to U+23DF.
    /// </param>
    /// <param name="direction">The direction.</param>
    /// <returns><see langword="true"/> when the character can be synthesized.</returns>
    public static bool TryGetDirection(int codePoint, out MathStretchDirection direction)
    {
        if (TryGetShape(codePoint, out Shape shape))
        {
            direction = shape.Direction;
            return true;
        }

        direction = MathStretchDirection.Vertical;
        return false;
    }

    /// <summary>Synthesizes a stretchy character.</summary>
    /// <param name="codePoint">The character; see <see cref="TryGetDirection"/>.</param>
    /// <param name="size">The height (vertical characters) or the width (horizontal characters) to stretch to, in points; a size below 0.6 em reads as 0.6 em.</param>
    /// <param name="fontSize">The font size in points, above 0.</param>
    /// <param name="ruleThickness">The rule thickness θ in points, which sets the stroke.</param>
    /// <param name="axisHeight">The height of the math axis above the baseline in points, on which vertical shapes and arrows are centered.</param>
    /// <returns>The shape; <see langword="null"/> when the character cannot be synthesized.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A measure is not finite, <paramref name="size"/> or <paramref name="ruleThickness"/> is negative, or <paramref name="fontSize"/> is not above 0.</exception>
    public static MathShape? Synthesize(int codePoint, float size, float fontSize, float ruleThickness, float axisHeight)
    {
        RequireFinite(size, nameof(size), allowNegative: false);
        RequireFinite(fontSize, nameof(fontSize), allowNegative: false);
        RequireFinite(ruleThickness, nameof(ruleThickness), allowNegative: false);
        RequireFinite(axisHeight, nameof(axisHeight), allowNegative: true);
        if (fontSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be above 0.");
        }

        if (!TryGetShape(codePoint, out Shape shape))
        {
            return null;
        }

        float em = fontSize;
        float stroke = Math.Max(Math.Min(1.5f * ruleThickness, MaximumStrokeEm * em), 0.02f * em);
        float length = Math.Max(size, MinimumLengthEm * em);
        float thin = Math.Max(ruleThickness, 0.02f * em);

        return shape.Direction == MathStretchDirection.Vertical
            ? CreateVertical(shape, length, em, stroke, thin, axisHeight)
            : CreateHorizontal(shape, length, em, stroke, axisHeight);
    }

    /// <summary>Synthesizes a radical sign for a radicand.</summary>
    /// <param name="ascent">The distance from the baseline to the top of the sign, which is the top edge of the overbar, in points.</param>
    /// <param name="descent">The distance from the baseline to the bottom of the sign in points; the sign is at least 0.6 em high, and its bottom moves down when the two do not reach that.</param>
    /// <param name="fontSize">The font size in points, above 0.</param>
    /// <param name="ruleThickness">The rule thickness θ in points, which is the thickness of the overbar (<c>RadicalRuleThickness</c>) and of the thin strokes of the sign.</param>
    /// <returns>
    /// The shape: a tick, a thick diagonal down to the foot and a thin diagonal up to the overbar, whose first part, <paramref name="ruleThickness"/>
    /// thick, ends at the right edge of the shape, where the layout continues the bar.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">A measure is not finite, <paramref name="ruleThickness"/> is negative, or <paramref name="fontSize"/> is not above 0.</exception>
    public static MathShape SynthesizeRadical(float ascent, float descent, float fontSize, float ruleThickness)
    {
        RequireFinite(ascent, nameof(ascent), allowNegative: true);
        RequireFinite(descent, nameof(descent), allowNegative: true);
        RequireFinite(fontSize, nameof(fontSize), allowNegative: false);
        RequireFinite(ruleThickness, nameof(ruleThickness), allowNegative: false);
        if (fontSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be above 0.");
        }

        float height = Math.Max(ascent + descent, MinimumLengthEm * fontSize);
        float bottom = ascent - height;
        return BuildRadical(height, bottom, fontSize, Math.Max(ruleThickness, 0.02f * fontSize));
    }

    private static MathShape CreateVertical(Shape shape, float height, float em, float stroke, float thin, float axisHeight)
    {
        float width = shape.WidthEm * em;
        float bottom = axisHeight - (height / 2);
        if (shape.Kind == ShapeKind.Radical)
        {
            return BuildRadical(height, bottom, em, thin);
        }

        if (shape.Kind is ShapeKind.Arrow or ShapeKind.DoubleArrow)
        {
            var arrow = new ShapeWriter(1, 0, 0, 1, width / 2, bottom);
            BuildArrow(arrow, height, em, stroke, shape.Kind == ShapeKind.DoubleArrow, shape.HeadAtStart, shape.HeadAtEnd);
            return new MathShape(arrow.ToPath(), width, bottom + height, -bottom);
        }

        ShapeWriter writer = shape.Mirrored ? new ShapeWriter(-1, 0, 0, 1, width, bottom) : new ShapeWriter(1, 0, 0, 1, 0, bottom);
        switch (shape.Kind)
        {
            case ShapeKind.Bar:
                BuildBar(writer, width, height, stroke);
                break;
            case ShapeKind.DoubleBar:
                BuildDoubleBar(writer, width, height, stroke, 0.22f * em);
                break;
            case ShapeKind.Bracket:
                BuildBracket(writer, width, height, stroke, serifAtTop: true, serifAtBottom: true);
                break;
            case ShapeKind.Floor:
                BuildBracket(writer, width, height, stroke, serifAtTop: false, serifAtBottom: true);
                break;
            case ShapeKind.Ceiling:
                BuildBracket(writer, width, height, stroke, serifAtTop: true, serifAtBottom: false);
                break;
            case ShapeKind.Parenthesis:
                BuildParenthesis(writer, width, height, stroke);
                break;
            case ShapeKind.Brace:
                BuildBrace(writer, width, height, stroke, em);
                break;
            default:
                BuildAngle(writer, width, height, stroke);
                break;
        }

        return new MathShape(writer.ToPath(), width, bottom + height, -bottom);
    }

    private static MathShape CreateHorizontal(Shape shape, float length, float em, float stroke, float axisHeight)
    {
        if (shape.Kind is ShapeKind.Arrow or ShapeKind.DoubleArrow)
        {
            float halfHead = HeadHalfWidth(em, shape.Kind == ShapeKind.DoubleArrow);
            var arrow = new ShapeWriter(0, 1, 1, 0, 0, axisHeight);
            BuildArrow(arrow, length, em, stroke, shape.Kind == ShapeKind.DoubleArrow, shape.HeadAtStart, shape.HeadAtEnd);
            return new MathShape(arrow.ToPath(), length, axisHeight + halfHead, halfHead - axisHeight);
        }

        // The group characters are the vertical delimiters turned a quarter turn: the over shapes clockwise, the under shapes counter-clockwise.
        float width = shape.WidthEm * em;
        float depth = (InkEnd - InkStart) * width;
        bool isOver = shape.Mirrored;
        ShapeWriter writer = isOver
            ? new ShapeWriter(0, 1, -1, 0, 0, InkEnd * width)
            : new ShapeWriter(0, -1, 1, 0, length, -InkEnd * width);
        switch (shape.Kind)
        {
            case ShapeKind.Brace:
                BuildBrace(writer, width, length, stroke, em);
                break;
            case ShapeKind.Parenthesis:
                BuildParenthesis(writer, width, length, stroke);
                break;
            default:
                BuildBracket(writer, width, length, stroke, serifAtTop: true, serifAtBottom: true);
                break;
        }

        return new MathShape(writer.ToPath(), length, isOver ? depth : 0, isOver ? 0 : depth);
    }

    // A bar: one rectangle, centered across the width.
    private static void BuildBar(ShapeWriter writer, float width, float height, float stroke)
    {
        float left = (width - stroke) / 2;
        AddRectangle(writer, left, 0, left + stroke, height);
    }

    private static void BuildDoubleBar(ShapeWriter writer, float width, float height, float stroke, float pitch)
    {
        float centerLeft = (width - pitch) / 2;
        float centerRight = (width + pitch) / 2;
        AddRectangle(writer, centerLeft - (stroke / 2), 0, centerLeft + (stroke / 2), height);
        AddRectangle(writer, centerRight - (stroke / 2), 0, centerRight + (stroke / 2), height);
    }

    // The left bracket, floor or ceiling: a stem on the left of the ink with serifs to the right.
    private static void BuildBracket(ShapeWriter writer, float width, float height, float stroke, bool serifAtTop, bool serifAtBottom)
    {
        float left = InkStart * width;
        float right = InkEnd * width;
        float inner = left + stroke;
        if (serifAtTop && serifAtBottom)
        {
            writer.MoveTo(right, height);
            writer.LineTo(left, height);
            writer.LineTo(left, 0);
            writer.LineTo(right, 0);
            writer.LineTo(right, stroke);
            writer.LineTo(inner, stroke);
            writer.LineTo(inner, height - stroke);
            writer.LineTo(right, height - stroke);
        }
        else if (serifAtBottom)
        {
            writer.MoveTo(left, height);
            writer.LineTo(left, 0);
            writer.LineTo(right, 0);
            writer.LineTo(right, stroke);
            writer.LineTo(inner, stroke);
            writer.LineTo(inner, height);
        }
        else
        {
            writer.MoveTo(right, height);
            writer.LineTo(left, height);
            writer.LineTo(left, 0);
            writer.LineTo(inner, 0);
            writer.LineTo(inner, height - stroke);
            writer.LineTo(right, height - stroke);
        }

        writer.Close();
    }

    // The left parenthesis: a crescent between two parabolic arcs with the same end points, which taper to points at the ends.
    private static void BuildParenthesis(ShapeWriter writer, float width, float height, float stroke)
    {
        float tip = InkEnd * width;
        float outerBulge = (InkEnd - InkStart) * width;
        float innerBulge = Math.Max(outerBulge - stroke, 0);
        float outerControl = 4f / 3f * outerBulge;
        float innerControl = 4f / 3f * innerBulge;
        float upper = 2f * height / 3f;
        float lower = height / 3f;
        writer.MoveTo(tip, height);
        writer.CubicTo(tip - outerControl, upper, tip - outerControl, lower, tip, 0);
        writer.CubicTo(tip - innerControl, lower, tip - innerControl, upper, tip, height);
        writer.Close();
    }

    // The left brace: hooks to the right at both ends, a stem, and a point to the left in the middle; the two sides of the stroke are
    // the curve shifted by half the stroke each way and meet at the three points.
    private static void BuildBrace(ShapeWriter writer, float width, float height, float stroke, float em)
    {
        float left = InkStart * width;
        float stem = width / 2;
        float right = InkEnd * width;
        float half = stroke / 2;
        float middle = height / 2;
        float radius = Math.Min(0.125f * em, height / 4);

        var top = new Vector2(right, height);
        var bottom = new Vector2(right, 0);
        var tip = new Vector2(left, middle);

        // The outer side (left of the stem), from the top hook to the bottom hook.
        var topOuter = new Vector2(stem - half, height - radius);
        var upperOuter = new Vector2(stem - half, middle + radius);
        var lowerOuter = new Vector2(stem - half, middle - radius);
        var bottomOuter = new Vector2(stem - half, radius);

        // The inner side (right of the stem).
        var topInner = new Vector2(stem + half, height - radius);
        var upperInner = new Vector2(stem + half, middle + radius);
        var lowerInner = new Vector2(stem + half, middle - radius);
        var bottomInner = new Vector2(stem + half, radius);

        writer.MoveTo(top);
        AddHorizontalToVertical(writer, top, topOuter);
        writer.LineTo(upperOuter);
        AddVerticalToHorizontal(writer, upperOuter, tip);
        AddHorizontalToVertical(writer, tip, lowerOuter);
        writer.LineTo(bottomOuter);
        AddVerticalToHorizontal(writer, bottomOuter, bottom);

        // Back up the inner side: each curve is the reverse of the curve between the same points, listed from the stem.
        AddVerticalToHorizontalReversed(writer, bottomInner, bottom);
        writer.LineTo(lowerInner);
        AddHorizontalToVerticalReversed(writer, tip, lowerInner);
        AddVerticalToHorizontalReversed(writer, upperInner, tip);
        writer.LineTo(topInner);
        AddHorizontalToVerticalReversed(writer, top, topInner);
        writer.Close();
    }

    // The left angle bracket: a chevron whose two arms are a stroke wide, measured horizontally.
    private static void BuildAngle(ShapeWriter writer, float width, float height, float stroke)
    {
        float arm = 1.2f * stroke;
        float left = InkStart * width;
        float right = (InkEnd * width) - arm;
        float middle = height / 2;
        writer.MoveTo(right, height);
        writer.LineTo(left, middle);
        writer.LineTo(right, 0);
        writer.LineTo(right + arm, 0);
        writer.LineTo(left + arm, middle);
        writer.LineTo(right + arm, height);
        writer.Close();
    }

    // An arrow along the v axis from 0 to the length, centered on u = 0: triangular heads and one shaft (two for a double arrow).
    private static void BuildArrow(ShapeWriter writer, float length, float em, float stroke, bool isDouble, bool headAtStart, bool headAtEnd)
    {
        float head = 0.3f * em;
        float halfHead = HeadHalfWidth(em, isDouble);
        float shaftStart = headAtStart ? 0.8f * head : 0;
        float shaftEnd = headAtEnd ? length - (0.8f * head) : length;

        if (isDouble)
        {
            float halfGap = 0.4f * stroke;
            AddRectangle(writer, shaftStart, halfGap, shaftEnd, halfGap + stroke, swap: true);
            AddRectangle(writer, shaftStart, -halfGap - stroke, shaftEnd, -halfGap, swap: true);
        }
        else
        {
            AddRectangle(writer, shaftStart, -stroke / 2, shaftEnd, stroke / 2, swap: true);
        }

        if (headAtStart)
        {
            writer.MoveToUv(0, 0);
            writer.LineToUv(head, -halfHead);
            writer.LineToUv(head, halfHead);
            writer.Close();
        }

        if (headAtEnd)
        {
            writer.MoveToUv(length - head, -halfHead);
            writer.LineToUv(length, 0);
            writer.LineToUv(length - head, halfHead);
            writer.Close();
        }
    }

    private static float HeadHalfWidth(float em, bool isDouble)
    {
        return (isDouble ? 0.18f : 0.15f) * em;
    }

    // The radical sign in the frame of its own: u runs from the left edge, v from the bottom of the sign.
    private static MathShape BuildRadical(float height, float bottom, float em, float thin)
    {
        float width = 0.833f * em;
        var writer = new ShapeWriter(1, 0, 0, 1, 0, bottom);

        float tickHeight = Math.Min(0.4f * height, 0.4f * em);
        float tickRise = 0.08f * em;
        float thick = 2.5f * thin;
        float footLeft = 0.38f * width;

        // The tick, the thick stroke down to the foot, and the foot.
        var tickStart = new Vector2(0, tickHeight);
        var tickPeak = new Vector2(0.12f * width, tickHeight + tickRise);
        var footStart = new Vector2(footLeft, 0);
        var footEnd = new Vector2(footLeft + thick, 0);

        // The right edge of the thick stroke runs parallel to its left edge, from a point a thin stroke below the tick peak to the foot.
        float belowPeak = tickPeak.Y - thin;
        float edgeAtBelowPeak = footLeft + (belowPeak * (tickPeak.X - footLeft) / tickPeak.Y);
        var strokeTop = new Vector2(edgeAtBelowPeak + thick, belowPeak);

        // The thin stroke up to the overbar: its right edge ends one thin stroke below the top at the right edge of the shape; the bar
        // starts there and its top edge is the top of the sign.
        var barBelow = new Vector2(width, height - thin);
        var barTop = new Vector2(width, height);
        var barStart = new Vector2(width - (2 * thin), height);
        Vector2 junction = strokeTop + (0.9f * (footEnd - strokeTop));

        writer.MoveTo(tickStart);
        writer.LineTo(tickPeak);
        writer.LineTo(footStart);
        writer.LineTo(footEnd);
        writer.LineTo(barBelow);
        writer.LineTo(barTop);
        writer.LineTo(barStart);
        writer.LineTo(junction);
        writer.LineTo(strokeTop);
        writer.Close();
        return new MathShape(writer.ToPath(), width, bottom + height, -bottom);
    }

    private static void AddRectangle(ShapeWriter writer, float left, float bottom, float right, float top, bool swap = false)
    {
        if (swap)
        {
            writer.MoveToUv(left, bottom);
            writer.LineToUv(right, bottom);
            writer.LineToUv(right, top);
            writer.LineToUv(left, top);
        }
        else
        {
            writer.MoveTo(left, bottom);
            writer.LineTo(right, bottom);
            writer.LineTo(right, top);
            writer.LineTo(left, top);
        }

        writer.Close();
    }

    // A curve that leaves its start horizontally and arrives vertically.
    private static void AddHorizontalToVertical(ShapeWriter writer, Vector2 from, Vector2 to)
    {
        writer.CubicTo(from.X + (QuarterCircle * (to.X - from.X)), from.Y, to.X, to.Y + (QuarterCircle * (from.Y - to.Y)), to.X, to.Y);
    }

    // A curve that leaves its start vertically and arrives horizontally.
    private static void AddVerticalToHorizontal(ShapeWriter writer, Vector2 from, Vector2 to)
    {
        writer.CubicTo(from.X, from.Y + (QuarterCircle * (to.Y - from.Y)), to.X + (QuarterCircle * (from.X - to.X)), to.Y, to.X, to.Y);
    }

    // The curve of AddHorizontalToVertical(from, to), drawn backwards from the point that it arrives at.
    private static void AddHorizontalToVerticalReversed(ShapeWriter writer, Vector2 from, Vector2 to)
    {
        writer.CubicTo(to.X, to.Y + (QuarterCircle * (from.Y - to.Y)), from.X + (QuarterCircle * (to.X - from.X)), from.Y, from.X, from.Y);
    }

    // The curve of AddVerticalToHorizontal(from, to), drawn backwards from the point that it arrives at.
    private static void AddVerticalToHorizontalReversed(ShapeWriter writer, Vector2 from, Vector2 to)
    {
        writer.CubicTo(to.X + (QuarterCircle * (from.X - to.X)), to.Y, from.X, from.Y + (QuarterCircle * (to.Y - from.Y)), from.X, from.Y);
    }

    private static bool TryGetShape(int codePoint, out Shape shape)
    {
        MathStretchDirection v = MathStretchDirection.Vertical;
        MathStretchDirection h = MathStretchDirection.Horizontal;
        switch (codePoint)
        {
            case 0x007C or 0x2223:
                shape = new Shape(ShapeKind.Bar, v, 0.28f, false, false, false);
                return true;
            case 0x2016 or 0x2225:
                shape = new Shape(ShapeKind.DoubleBar, v, 0.5f, false, false, false);
                return true;
            case 0x005B:
                shape = new Shape(ShapeKind.Bracket, v, 0.3f, false, false, false);
                return true;
            case 0x005D:
                shape = new Shape(ShapeKind.Bracket, v, 0.3f, true, false, false);
                return true;
            case 0x2308:
                shape = new Shape(ShapeKind.Ceiling, v, 0.3f, false, false, false);
                return true;
            case 0x2309:
                shape = new Shape(ShapeKind.Ceiling, v, 0.3f, true, false, false);
                return true;
            case 0x230A:
                shape = new Shape(ShapeKind.Floor, v, 0.3f, false, false, false);
                return true;
            case 0x230B:
                shape = new Shape(ShapeKind.Floor, v, 0.3f, true, false, false);
                return true;
            case 0x0028:
                shape = new Shape(ShapeKind.Parenthesis, v, 0.35f, false, false, false);
                return true;
            case 0x0029:
                shape = new Shape(ShapeKind.Parenthesis, v, 0.35f, true, false, false);
                return true;
            case 0x007B:
                shape = new Shape(ShapeKind.Brace, v, 0.5f, false, false, false);
                return true;
            case 0x007D:
                shape = new Shape(ShapeKind.Brace, v, 0.5f, true, false, false);
                return true;
            case 0x27E8 or 0x2329:
                shape = new Shape(ShapeKind.Angle, v, 0.35f, false, false, false);
                return true;
            case 0x27E9 or 0x232A:
                shape = new Shape(ShapeKind.Angle, v, 0.35f, true, false, false);
                return true;
            case 0x221A or 0x221B or 0x221C:
                shape = new Shape(ShapeKind.Radical, v, 0.833f, false, false, false);
                return true;
            case 0x2191:
                shape = new Shape(ShapeKind.Arrow, v, 0.5f, false, false, true);
                return true;
            case 0x2193:
                shape = new Shape(ShapeKind.Arrow, v, 0.5f, false, true, false);
                return true;
            case 0x2195:
                shape = new Shape(ShapeKind.Arrow, v, 0.5f, false, true, true);
                return true;
            case 0x21D1:
                shape = new Shape(ShapeKind.DoubleArrow, v, 0.5f, false, false, true);
                return true;
            case 0x21D3:
                shape = new Shape(ShapeKind.DoubleArrow, v, 0.5f, false, true, false);
                return true;
            case 0x21D5:
                shape = new Shape(ShapeKind.DoubleArrow, v, 0.5f, false, true, true);
                return true;
            case 0x2190 or 0x27F5:
                shape = new Shape(ShapeKind.Arrow, h, 0, false, true, false);
                return true;
            case 0x2192 or 0x27F6:
                shape = new Shape(ShapeKind.Arrow, h, 0, false, false, true);
                return true;
            case 0x2194 or 0x27F7:
                shape = new Shape(ShapeKind.Arrow, h, 0, false, true, true);
                return true;
            case 0x21D0 or 0x27F8:
                shape = new Shape(ShapeKind.DoubleArrow, h, 0, false, true, false);
                return true;
            case 0x21D2 or 0x27F9:
                shape = new Shape(ShapeKind.DoubleArrow, h, 0, false, false, true);
                return true;
            case 0x21D4 or 0x27FA:
                shape = new Shape(ShapeKind.DoubleArrow, h, 0, false, true, true);
                return true;
            case 0x23DE:
                shape = new Shape(ShapeKind.Brace, h, 0.5f, true, false, false);
                return true;
            case 0x23DF:
                shape = new Shape(ShapeKind.Brace, h, 0.5f, false, false, false);
                return true;
            case 0x23DC:
                shape = new Shape(ShapeKind.Parenthesis, h, 0.35f, true, false, false);
                return true;
            case 0x23DD:
                shape = new Shape(ShapeKind.Parenthesis, h, 0.35f, false, false, false);
                return true;
            case 0x23B4:
                shape = new Shape(ShapeKind.Bracket, h, 0.3f, true, false, false);
                return true;
            case 0x23B5:
                shape = new Shape(ShapeKind.Bracket, h, 0.3f, false, false, false);
                return true;
            default:
                shape = default;
                return false;
        }
    }

    private static void RequireFinite(float value, string name, bool allowNegative)
    {
        if (!float.IsFinite(value) || (!allowNegative && value < 0))
        {
            throw new ArgumentOutOfRangeException(name, value, allowNegative ? "The value must be finite." : "The value must be finite and not negative.");
        }
    }

    // For a vertical shape, Mirrored is the right-hand form; for a horizontal group character it marks the over shapes.
    private readonly record struct Shape(ShapeKind Kind, MathStretchDirection Direction, float WidthEm, bool Mirrored, bool HeadAtStart, bool HeadAtEnd);

    /// <summary>
    /// Writes the contours of a shape in a frame of its own (u across, v along) and maps them into the space of the path: x = a u + b v + ox
    /// and y = c u + d v + oy with y up, then turns y over, because paths have y down.
    /// </summary>
    private sealed class ShapeWriter
    {
        private readonly PathBuilder _builder = new();
        private readonly float _a;
        private readonly float _b;
        private readonly float _c;
        private readonly float _d;
        private readonly float _ox;
        private readonly float _oy;

        public ShapeWriter(float a, float b, float c, float d, float ox, float oy)
        {
            _a = a;
            _b = b;
            _c = c;
            _d = d;
            _ox = ox;
            _oy = oy;
        }

        public void MoveTo(float u, float v)
        {
            _builder.MoveTo(Map(u, v));
        }

        public void MoveTo(Vector2 point)
        {
            _builder.MoveTo(Map(point.X, point.Y));
        }

        public void LineTo(float u, float v)
        {
            _builder.LineTo(Map(u, v));
        }

        public void LineTo(Vector2 point)
        {
            _builder.LineTo(Map(point.X, point.Y));
        }

        public void CubicTo(float u1, float v1, float u2, float v2, float u, float v)
        {
            _builder.CubicTo(Map(u1, v1), Map(u2, v2), Map(u, v));
        }

        // The arrows are written along v with the across position first in the frame, so their (v, u) pairs take their own entry points.
        public void MoveToUv(float along, float across)
        {
            _builder.MoveTo(Map(across, along));
        }

        public void LineToUv(float along, float across)
        {
            _builder.LineTo(Map(across, along));
        }

        public void Close()
        {
            _builder.Close();
        }

        public GraphicsPath ToPath()
        {
            return _builder.ToPath();
        }

        private Vector2 Map(float u, float v)
        {
            float x = (_a * u) + (_b * v) + _ox;
            float up = (_c * u) + (_d * v) + _oy;
            return new Vector2(Clean(x), Clean(0f - up));
        }

        private static float Clean(float value)
        {
            return value == 0 ? 0f : value;
        }
    }
}
