// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// Fallback mark positioning (chapter 12 sections 6.10.1, step 6, and 6.10.4; FR-LYT-147): a combining mark that GPOS left unpositioned
/// is placed by its canonical combining class relative to the bounds of its base glyph.
/// </summary>
/// <remarks>
/// <para>
/// A mark is a glyph whose glyph class is mark (<see cref="GlyphInfo.Class"/>: its <c>GDEF</c> class, or for a face without glyph classes
/// a nonspacing or enclosing mark character). Its base is the nearest glyph before it that is neither a mark nor a default-ignorable
/// character. GPOS left it unpositioned when it is not attached (<see cref="GposApplier.IsAttached"/>) and no lookup gave it an offset.
/// Such a mark is placed by the class of its character (chapter 12 section 6.10.4):
/// </para>
/// <list type="bullet">
/// <item><description>Above classes (228 above left, 230 above, 232 above right, 234 double above): centred above the base's ink bounds, its own bottom 0.05 em above their top.</description></item>
/// <item><description>Below classes (220 below, 222 below right, 233 double below, 240 iota subscript): centred below the base's bounds, its top 0.05 em below their bottom.</description></item>
/// <item><description>Attached classes: 214 (attached above) and 216 (attached above right) centred with their bottom on the base's top edge; 200 (attached below left), 202 (attached below) and 218 (below left) centred with their top on the base's bottom edge.</description></item>
/// <item><description>Any other class (0, overlay, the fixed-position classes 10 to 199, left and right): left where it is.</description></item>
/// </list>
/// <para>
/// Marks stack: a mark of a side is placed from the previous mark of the same side of the same base (its ink edge, with the same gap),
/// whether GPOS or this stage placed that one. A mark that GPOS attached to a mark this stage moved moves with it. The positions are the
/// final ones of the item (attachments resolved, mark advances zero), and the ink bounds are those a renderer draws: the glyph bounds at
/// the pen position plus the offset, made relative to the vertical origin in vertical text. A base without ink (a space) has the box
/// from its origin to its advance on the baseline. A mark without ink stays where it is. The stage is linear in the number of glyphs;
/// a mark placed from a base of another cluster makes the boundary between them unsafe to break (<see cref="SafeToBreak"/>).
/// </para>
/// </remarks>
internal static class FallbackMarkPositioning
{
    /// <summary>The gap between a mark and what it stacks on: 0.05 em (chapter 12 section 6.10.4), in twentieths of an em.</summary>
    private const int GapDivisor = 20;

    /// <summary>Where a combining class puts a mark.</summary>
    private enum Side
    {
        /// <summary>Not placed.</summary>
        None,

        /// <summary>Above, with a gap.</summary>
        Above,

        /// <summary>Below, with a gap.</summary>
        Below,

        /// <summary>On the top edge.</summary>
        AttachedAbove,

        /// <summary>On the bottom edge.</summary>
        AttachedBelow,
    }

    /// <summary>Places the marks GPOS left unpositioned.</summary>
    /// <param name="buffer">The buffer after positioning, with the attachments resolved (<see cref="GposApplier.Finish"/>).</param>
    /// <param name="face">The face.</param>
    /// <param name="positioning">The GPOS applier of the item, which tells which glyphs it attached.</param>
    /// <returns>The number of marks placed.</returns>
    public static int Position(ShapingBuffer buffer, FontFace face, GposApplier positioning)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(positioning);
        Span<GlyphInfo> info = buffer.Info;
        Span<GlyphPosition> positions = buffer.Positions;
        if (!HasCandidate(info, positions, positioning))
        {
            return 0;
        }

        int count = info.Length;
        var context = new Context(face, buffer.Coordinates, buffer.IsVertical, PenPositions(positions, buffer.Direction == TextDirection.RightToLeft));
        long gap = ((long)face.UnitsPerEm + (GapDivisor / 2)) / GapDivisor;
        long[] shiftX = new long[count];
        long[] shiftY = new long[count];
        bool[] moved = new bool[count];
        int placed = 0;
        int baseIndex = -1;
        bool haveBase = false;
        Box baseBox = default;
        long aboveTop = 0;
        long belowBottom = 0;
        for (int i = 0; i < count; i++)
        {
            ref readonly GlyphInfo glyph = ref info[i];
            if (glyph.Class != GlyphClass.Mark)
            {
                if ((glyph.Properties & GlyphProperties.DefaultIgnorable) == 0)
                {
                    baseIndex = i;
                    haveBase = false;
                }

                continue;
            }

            // A mark attached to a mark this stage moved follows it.
            int parent = positioning.GetParent(i);
            if (parent >= 0 && parent < count && moved[parent])
            {
                Move(positions, i, shiftX[parent], shiftY[parent]);
                (shiftX[i], shiftY[i], moved[i]) = (shiftX[parent], shiftY[parent], true);
            }

            Side side = SideOf(glyph.CombiningClass);
            if (baseIndex < 0 || side == Side.None || context.InkBox(glyph.GlyphId, i, positions[i], false) is not { } ink)
            {
                continue;
            }

            if (!haveBase)
            {
                baseBox = context.InkBox(info[baseIndex].GlyphId, baseIndex, positions[baseIndex], true)!.Value;
                aboveTop = baseBox.Top;
                belowBottom = baseBox.Bottom;
                haveBase = true;
            }

            bool above = side is Side.Above or Side.AttachedAbove;
            if (IsPositioned(positioning, positions, i))
            {
                // Placed by GPOS: later marks of its side stack on it.
                aboveTop = above ? Math.Max(aboveTop, ink.Top) : aboveTop;
                belowBottom = above ? belowBottom : Math.Min(belowBottom, ink.Bottom);
                continue;
            }

            long edgeGap = side is Side.Above or Side.Below ? gap : 0;
            long dx = ((baseBox.Left + baseBox.Right) / 2) - ((ink.Left + ink.Right) / 2);
            long dy = above ? aboveTop + edgeGap - ink.Bottom : belowBottom - edgeGap - ink.Top;
            Move(positions, i, dx, dy);
            (shiftX[i], shiftY[i], moved[i]) = (dx, dy, true);
            if (above)
            {
                aboveTop = ink.Top + dy;
            }
            else
            {
                belowBottom = ink.Bottom + dy;
            }

            SafeToBreak.Mark(buffer, baseIndex, i + 1, true);
            placed++;
        }

        return placed;
    }

    /// <summary>Gets where a canonical combining class puts a mark (chapter 12 section 6.10.4).</summary>
    private static Side SideOf(byte combiningClass)
    {
        return combiningClass switch
        {
            214 or 216 => Side.AttachedAbove,
            200 or 202 or 218 => Side.AttachedBelow,
            228 or 230 or 232 or 234 => Side.Above,
            220 or 222 or 233 or 240 => Side.Below,
            _ => Side.None,
        };
    }

    private static bool IsPositioned(GposApplier positioning, ReadOnlySpan<GlyphPosition> positions, int index)
    {
        return positioning.IsAttached(index) || positions[index].XOffset != 0 || positions[index].YOffset != 0;
    }

    private static bool HasCandidate(ReadOnlySpan<GlyphInfo> info, ReadOnlySpan<GlyphPosition> positions, GposApplier positioning)
    {
        for (int i = 0; i < info.Length; i++)
        {
            if (info[i].Class == GlyphClass.Mark && SideOf(info[i].CombiningClass) != Side.None && !IsPositioned(positioning, positions, i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the pen position of every glyph in logical order: the glyphs are drawn in visual order, the pen moving by the advances.</summary>
    private static (long[] X, long[] Y) PenPositions(ReadOnlySpan<GlyphPosition> positions, bool reverse)
    {
        int count = positions.Length;
        long[] x = new long[count];
        long[] y = new long[count];
        long penX = 0;
        long penY = 0;
        for (int k = 0; k < count; k++)
        {
            int i = reverse ? count - 1 - k : k;
            x[i] = penX;
            y[i] = penY;
            penX += positions[i].XAdvance;
            penY += positions[i].YAdvance;
        }

        return (x, y);
    }

    private static void Move(Span<GlyphPosition> positions, int index, long dx, long dy)
    {
        GlyphPosition p = positions[index];
        positions[index] = p with { XOffset = Clamp(p.XOffset + dx), YOffset = Clamp(p.YOffset + dy) };
    }

    private static int Clamp(long value)
    {
        return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
    }

    /// <summary>An ink box in the coordinates of the item, font units, y up: <see cref="Top"/> is the highest edge.</summary>
    private readonly record struct Box(long Left, long Bottom, long Right, long Top);

    /// <summary>The pen positions of the item and the metrics of the face.</summary>
    private readonly struct Context(FontFace face, VariationCoordinates coordinates, bool vertical, (long[] X, long[] Y) pens)
    {
        /// <summary>Gets the ink box of a glyph where a renderer draws it.</summary>
        /// <param name="glyphId">The glyph.</param>
        /// <param name="index">Its index in logical order.</param>
        /// <param name="position">Its position.</param>
        /// <param name="emptyAsAdvance"><see langword="true"/> to give a glyph without ink the box from its origin to its advance on the baseline.</param>
        /// <returns>The box, or <see langword="null"/> for a glyph without ink when <paramref name="emptyAsAdvance"/> is <see langword="false"/>.</returns>
        public Box? InkBox(ushort glyphId, int index, GlyphPosition position, bool emptyAsAdvance)
        {
            if (glyphId >= face.GlyphCount)
            {
                return null;
            }

            RectangleF bounds = face.GetGlyphMetrics(glyphId, coordinates).Bounds;
            long originX = 0;
            long originY = 0;
            if (vertical)
            {
                originX = face.GetAdvance(glyphId, false, coordinates) / 2;
                originY = face.GetGlyphMetrics(glyphId, coordinates, vertical: true).OriginY;
            }

            long x = pens.X[index] + position.XOffset - originX;
            long y = pens.Y[index] + position.YOffset - originY;
            if (bounds.Width <= 0 && bounds.Height <= 0)
            {
                return emptyAsAdvance ? new Box(x, y, x + face.GetAdvance(glyphId, false, coordinates), y) : null;
            }

            // Bounds are y up: Top is the lowest edge and Bottom the highest (RectangleF counts y downwards).
            return new Box(
                x + (long)MathF.Floor(bounds.Left),
                y + (long)MathF.Floor(bounds.Top),
                x + (long)MathF.Ceiling(bounds.Right),
                y + (long)MathF.Ceiling(bounds.Bottom));
        }
    }
}
