// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>The adjustments of a GPOS value record for one instance, in font units.</summary>
/// <param name="XPlacement">The horizontal placement.</param>
/// <param name="YPlacement">The vertical placement, y up.</param>
/// <param name="XAdvance">The horizontal advance adjustment.</param>
/// <param name="YAdvance">The vertical advance adjustment: a positive value lengthens the advance of vertical text (the pen moves further down).</param>
internal readonly record struct ValueAdjustment(int XPlacement, int YPlacement, int XAdvance, int YAdvance);

/// <summary>
/// Resolves the anchors and value records of GPOS (OpenType 1.9.1, "Anchor tables" and "Value record"; chapter 12 FR-LYT-143) to
/// coordinates in font units for the instance being shaped.
/// </summary>
/// <remarks>
/// <para>
/// Device tables (pixel-size adjustments for hinted rendering) are ignored: shaping works in unscaled font units. Variation-index tables
/// add the delta of their delta set in the item variation store of <c>GDEF</c> (<see cref="ItemVariationDeltas"/>), to the field they
/// belong to: the four fields of a value record, and the coordinates of an anchor of format 3.
/// </para>
/// <para>
/// An anchor of format 2 also names a contour point of the glyph outline, which a hinting rasterizer uses after grid-fitting; for
/// unhinted outlines in font units that point lies at the anchor's design coordinates, which are used.
/// </para>
/// </remarks>
internal sealed class AnchorResolver
{
    private readonly ItemVariationDeltas? _deltas;

    /// <summary>Initializes a resolver.</summary>
    /// <param name="deltas">The deltas of the instance, or <see langword="null"/> when the face has no item variation store.</param>
    public AnchorResolver(ItemVariationDeltas? deltas)
    {
        _deltas = deltas;
    }

    /// <summary>Resolves an anchor.</summary>
    /// <param name="anchor">The anchor; it must be present.</param>
    /// <returns>The coordinates in font units, in the coordinate system of the glyph outline.</returns>
    public (int X, int Y) Resolve(in AnchorTable anchor)
    {
        int x = anchor.X;
        int y = anchor.Y;
        if (anchor.Format == 3 && _deltas is not null)
        {
            x = Add(x, _deltas.GetDelta(anchor.XDevice));
            y = Add(y, _deltas.GetDelta(anchor.YDevice));
        }

        return (x, y);
    }

    /// <summary>Resolves a value record; fields the record does not have are 0.</summary>
    /// <param name="value">The record.</param>
    /// <returns>The adjustments.</returns>
    public ValueAdjustment Resolve(in ValueRecord value)
    {
        int xPlacement = value.XPlacement;
        int yPlacement = value.YPlacement;
        int xAdvance = value.XAdvance;
        int yAdvance = value.YAdvance;
        if (_deltas is not null && ((int)value.Format & 0xF0) != 0)
        {
            xPlacement = Add(xPlacement, _deltas.GetDelta(value.XPlacementDevice));
            yPlacement = Add(yPlacement, _deltas.GetDelta(value.YPlacementDevice));
            xAdvance = Add(xAdvance, _deltas.GetDelta(value.XAdvanceDevice));
            yAdvance = Add(yAdvance, _deltas.GetDelta(value.YAdvanceDevice));
        }

        return new ValueAdjustment(xPlacement, yPlacement, xAdvance, yAdvance);
    }

    /// <summary>Adds two values, saturating at the limits of <see cref="int"/> so that hostile fonts cannot wrap positions around.</summary>
    /// <param name="a">The first value.</param>
    /// <param name="b">The second value.</param>
    /// <returns>The sum, clamped.</returns>
    internal static int Add(int a, int b)
    {
        return (int)Math.Clamp((long)a + b, int.MinValue, int.MaxValue);
    }
}
