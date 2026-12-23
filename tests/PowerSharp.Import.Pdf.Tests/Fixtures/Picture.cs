// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>A black-and-white picture that the tests write as rows of '#' and '.'.</summary>
internal sealed class Picture(int width, int height)
{
    private readonly byte[] _pixels = new byte[width * height];

    public int Width => width;

    public int Height => height;

    public int this[int x, int y]
    {
        get => x < 0 || y < 0 || x >= width || y >= height ? 0 : _pixels[(y * width) + x];
        set => _pixels[(y * width) + x] = (byte)value;
    }

    public static Picture Parse(string text)
    {
        string[] rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var picture = new Picture(rows[0].Length, rows.Length);
        for (int y = 0; y < rows.Length; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
            {
                picture[x, y] = rows[y][x] == '#' ? 1 : 0;
            }
        }

        return picture;
    }

    /// <summary>Makes a picture with shapes, noise and repeated rows, the same for the same seed.</summary>
    public static Picture Sample(int width, int height, int seed)
    {
        var picture = new Picture(width, height);
        uint state = (uint)seed * 2654435761;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                state = (state * 1103515245) + 12345;
                bool repeated = y % 7 is 3 or 4;
                int shape = ((x + (seed * 3)) / 5 % 3 == 0) ^ (y / 6 % 2 == 0) ? 1 : 0;
                picture[x, y] = repeated ? picture[x, y - 1] : (state >> 16) % 11 == 0 ? 1 - shape : shape;
            }
        }

        return picture;
    }

    /// <summary>Makes a slightly different picture, with an optional shift.</summary>
    public Picture Altered(int newWidth, int newHeight, int shiftX, int shiftY, int seed)
    {
        var picture = new Picture(newWidth, newHeight);
        uint state = (uint)seed * 2654435761;
        for (int y = 0; y < newHeight; y++)
        {
            for (int x = 0; x < newWidth; x++)
            {
                state = (state * 1103515245) + 12345;
                int pixel = this[x - shiftX, y - shiftY];
                bool uniform = true;
                for (int i = 0; i < 9; i++)
                {
                    uniform &= this[x - shiftX + (i % 3) - 1, y - shiftY + (i / 3) - 1] == pixel;
                }

                picture[x, y] = !uniform && (state >> 16) % 5 == 0 ? 1 - pixel : pixel;
            }
        }

        return picture;
    }

    public byte[] Packed()
    {
        int stride = (width + 7) / 8;
        byte[] data = new byte[stride * height];
        for (int i = 0; i < _pixels.Length; i++)
        {
            data[(i / width * stride) + (i % width / 8)] |= (byte)(_pixels[i] << (7 - (i % width % 8)));
        }

        return data;
    }

    public override string ToString()
    {
        var text = new StringBuilder();
        for (int y = 0; y < height; y++)
        {
            _ = text.Append('\n');
            for (int x = 0; x < width; x++)
            {
                _ = text.Append(this[x, y] != 0 ? '#' : '.');
            }
        }

        return text.ToString();
    }
}
