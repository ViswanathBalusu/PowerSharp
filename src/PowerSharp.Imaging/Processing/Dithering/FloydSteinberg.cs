// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Imaging.Processing.Quantization;

namespace PowerSharp.Imaging.Processing.Dithering;

/// <summary>
/// Floyd–Steinberg error diffusion (spec 14 FR-IMG-592): the error of each pixel goes to the right (7/16), below left (3/16), below
/// (5/16) and below right (1/16), left to right on every row.
/// </summary>
/// <remarks>
/// Values and errors are 16-bit fixed point with 4 fraction bits. A value with its carried error is clamped to [0, 255] and rounded to
/// the nearest level for the palette look-up; the error is the clamped value minus the colour of the entry. The 7, 3 and 5 shares
/// are rounded (halves up) and the 1/16 share is what remains, so no error is lost inside the image. Alpha is not dithered;
/// transparent pixels take no error and give none.
/// </remarks>
internal sealed class FloydSteinberg
{
    private const int Maximum = 255 * 16;

    // Errors carried into the current and the next row, three channels per pixel with one pixel of padding on each side.
    private short[] _current;
    private short[] _next;

    /// <summary>Initializes a new instance for rows of a width; rows are then mapped from the top.</summary>
    internal FloydSteinberg(int width)
    {
        _current = new short[checked((width + 2) * 3)];
        _next = new short[_current.Length];
    }

    /// <summary>Maps the next row.</summary>
    /// <param name="rgba">The straight RGBA8 pixels of the row.</param>
    /// <param name="output">Receives one index per pixel.</param>
    /// <param name="lookup">The palette.</param>
    internal void MapRow(ReadOnlySpan<byte> rgba, Span<byte> output, PaletteLookup lookup)
    {
        ReadOnlySpan<byte> palette = lookup.Palette;
        Span<int> values = stackalloc int[3];
        for (int x = 0; x < output.Length; x++)
        {
            byte alpha = rgba[(x * 4) + 3];
            if (alpha == 0)
            {
                output[x] = (byte)lookup.Find(BinaryPrimitives.ReadUInt32BigEndian(rgba[(x * 4)..]));
                continue;
            }

            int at = (x + 1) * 3;
            uint wanted = 0;
            for (int c = 0; c < 3; c++)
            {
                values[c] = Math.Clamp((rgba[(x * 4) + c] * 16) + _current[at + c], 0, Maximum);
                wanted = (wanted << 8) | (uint)((values[c] + 8) >> 4);
            }

            int index = lookup.Find((wanted << 8) | alpha);
            output[x] = (byte)index;
            for (int c = 0; c < 3; c++)
            {
                int error = values[c] - (palette[(index * 4) + c] * 16);
                int right = ((error * 7) + 8) >> 4;
                int belowLeft = ((error * 3) + 8) >> 4;
                int below = ((error * 5) + 8) >> 4;
                _current[at + 3 + c] += (short)right;
                _next[at - 3 + c] += (short)belowLeft;
                _next[at + c] += (short)below;
                _next[at + 3 + c] += (short)(error - right - belowLeft - below);
            }
        }

        (_current, _next) = (_next, _current);
        Array.Clear(_next);
    }
}
