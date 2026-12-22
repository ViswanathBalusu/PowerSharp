// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>A checked paint of a color glyph: a tree without cycles whose depth and size are within the limits. Coordinates are font units, y up.</summary>
internal abstract record ColrNode
{
    /// <summary>Gets the paint that draws nothing. It replaces damaged paints and counts as bounded.</summary>
    public static ColrNode Nothing { get; } = new Layers([]);

    /// <summary>Gets a value indicating whether the paint covers a finite area ("Bounded and unbounded color glyphs" of the COLR specification).</summary>
    public abstract bool IsBounded { get; }

    /// <summary>Paints drawn from the bottom to the top.</summary>
    internal sealed record Layers(ColrNode[] Items) : ColrNode
    {
        public override bool IsBounded { get; } = System.Array.TrueForAll(Items, static item => item.IsBounded);
    }

    /// <summary>A color or gradient that covers the plane.</summary>
    internal sealed record Fill(ColrFill Content) : ColrNode
    {
        public override bool IsBounded => false;
    }

    /// <summary>A paint inside the outline of a glyph.</summary>
    internal sealed record Glyph(ushort GlyphId, ColrNode Child) : ColrNode
    {
        public override bool IsBounded => true;
    }

    /// <summary>A transformed paint.</summary>
    internal sealed record Transform(Matrix3x2 Matrix, ColrNode Child) : ColrNode
    {
        public override bool IsBounded => Child.IsBounded;
    }

    /// <summary>A paint inside the clip box of a color glyph.</summary>
    internal sealed record Clip(RectangleF Box, ColrNode Child) : ColrNode
    {
        public override bool IsBounded => true;
    }

    /// <summary>A source paint combined with a backdrop.</summary>
    internal sealed record Composite(int Mode, ColrNode Source, ColrNode Backdrop) : ColrNode
    {
        // COLRv1 composite modes: 0 CLEAR, 1 SRC, 2 DEST, 5 SRC_IN, 6 DEST_IN, 7 SRC_OUT, 8 DEST_OUT.
        public override bool IsBounded => Mode switch
        {
            0 => true,
            1 or 7 => Source.IsBounded,
            2 or 8 => Backdrop.IsBounded,
            5 or 6 => Source.IsBounded || Backdrop.IsBounded,
            _ => Source.IsBounded && Backdrop.IsBounded,
        };
    }
}
