// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Effects;

/// <summary>
/// The tiles that a pass of an effect runs in (spec 25 FR-RAS-240, T25.17.03): squares of <see cref="TileSize"/> pixels, so that what the
/// pass reads again and again stays in the cache.
/// </summary>
/// <remarks>
/// <para>
/// <b>Same result.</b> The pixels that a pass writes are cut into tiles, and each tile reads, beside its own place, a border as wide as the
/// pass reaches (<see cref="WithBorder"/>). The input of a pass is complete before the pass begins and is never the plane that it writes, so
/// the border holds the pixels of the tiles around it whatever the order of the tiles is, and the bytes are those of a pass over the whole.
/// Tiles never change the rectangle of an effect: they are parts of the one that it has without them.
/// </para>
/// <para>
/// <b>Passes.</b> The two passes of a blur kernel have its half width as the border and read it from the plane before. The erosion of a soft
/// edge and the dilation of a glow compute the distances of a tile and its border on their own, with a border as wide as the distance that
/// they compare with; <see cref="SideFor"/> makes these tiles larger when the border is wide, because the border is work done again. The
/// shadow and the reflection of a transform go through the tiles of their output and read the plane where the transform maps them to. A pass
/// that reads only the pixel that it writes, or a few rows around it, goes row by row: its rows are in the cache as they are.
/// </para>
/// </remarks>
internal static class EffectTiler
{
    /// <summary>The side of a tile in pixels.</summary>
    internal const int TileSize = 256;

    /// <summary>Cuts a rectangle into tiles, row after row from its top left corner.</summary>
    /// <param name="output">The pixels that a pass writes.</param>
    /// <param name="side">The side of a tile; at least 1.</param>
    /// <returns>The tiles; the last ones of a row and of a column can be smaller.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="side"/> is below 1.</exception>
    internal static Tiles Cut(LayerRect output, int side)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(side, 1);
        return new Tiles(output, side);
    }

    /// <summary>Gives the pixels that a tile reads: its own and those around it that a pass reaches.</summary>
    /// <param name="tile">The tile.</param>
    /// <param name="reach">How far the pass reaches, in pixels.</param>
    /// <param name="input">The pixels that there are.</param>
    /// <returns>The tile grown by the reach within <paramref name="input"/>.</returns>
    internal static LayerRect WithBorder(LayerRect tile, int reach, LayerRect input)
    {
        return GaussianBlur.Intersect(GaussianBlur.Grow(tile, reach), input);
    }

    /// <summary>Gives the side of the tiles of a pass that computes its border again: four times the border when that is more than a tile, so that the borders are never much more than the tiles.</summary>
    /// <param name="side">The side of the other tiles.</param>
    /// <param name="reach">The border.</param>
    /// <returns>The side.</returns>
    internal static int SideFor(int side, int reach)
    {
        return (int)Math.Min(int.MaxValue, Math.Max(side, 4L * reach));
    }

    /// <summary>The tiles of a rectangle.</summary>
    internal struct Tiles
    {
        private readonly LayerRect _output;
        private readonly int _side;
        private long _left;
        private long _top;

        internal Tiles(LayerRect output, int side)
        {
            _output = output;
            _side = side;
            _left = output.Left - (long)side;
            _top = output.IsEmpty ? output.Bottom : output.Top;
        }

        /// <summary>Gets the tile of this step.</summary>
        public readonly LayerRect Current => new(
            (int)_left,
            (int)_top,
            (int)Math.Min(_output.Right, _left + _side),
            (int)Math.Min(_output.Bottom, _top + _side));

        /// <summary>Gives the enumerator: itself.</summary>
        public readonly Tiles GetEnumerator()
        {
            return this;
        }

        /// <summary>Goes to the next tile.</summary>
        public bool MoveNext()
        {
            _left += _side;
            if (_left >= _output.Right)
            {
                _left = _output.Left;
                _top += _side;
            }

            return _top < _output.Bottom;
        }
    }
}
