// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// The exact comparison of two pictures of four 8-bit channels (T25.13.02): which pixels differ, by how much at most, and the three pictures that a person needs to see why.
/// </summary>
internal sealed class ImageDiff
{
    // A changed pixel is shown in this color and an equal one as a pale gray of its own, so that the place in the scene can be seen.
    private static readonly byte[] s_changed = [255, 0, 80, 255];

    private readonly RasterImage _expected;
    private readonly RasterImage _actual;

    private ImageDiff(RasterImage expected, RasterImage actual)
    {
        _expected = expected;
        _actual = actual;
        HasSameSize = expected.Width == actual.Width && expected.Height == actual.Height;
        if (HasSameSize)
        {
            Count();
        }
    }

    /// <summary>Gets whether the pictures have the same size; without that no pixels are compared.</summary>
    public bool HasSameSize { get; }

    /// <summary>Gets the number of pixels with a channel that differs.</summary>
    public int ChangedPixels { get; private set; }

    /// <summary>Gets the largest difference of a channel, from 0 to 255.</summary>
    public int MaxChannelDelta { get; private set; }

    /// <summary>Gets the first pixel that differs, row by row.</summary>
    public (int X, int Y) First { get; private set; }

    /// <summary>Gets whether every byte is the same.</summary>
    public bool IsEqual => HasSameSize && ChangedPixels == 0;

    /// <summary>Compares two pictures.</summary>
    /// <param name="expected">The golden picture, in RGBA order.</param>
    /// <param name="actual">The rendered picture, in RGBA order.</param>
    /// <returns>The comparison.</returns>
    public static ImageDiff Compare(RasterImage expected, RasterImage actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        return new ImageDiff(expected, actual);
    }

    /// <summary>Writes the actual picture, the expected one and, when the sizes agree, the picture of the differences.</summary>
    /// <param name="folder">The folder; it is created.</param>
    /// <param name="name">The start of the file names.</param>
    /// <returns>The paths of the files.</returns>
    public IReadOnlyList<string> Write(string folder, string name)
    {
        _ = Directory.CreateDirectory(folder);
        List<string> files = [];
        Add("actual", ToRgba(_actual));
        Add("expected", ToRgba(_expected));
        if (HasSameSize)
        {
            Add("difference", Draw());
        }

        return files;

        void Add(string kind, RgbaImage image)
        {
            string path = Path.Combine(folder, name + "-" + kind + ".png");
            File.WriteAllBytes(path, TestPng.Write(image));
            files.Add(path);
        }
    }

    /// <summary>Gives the comparison as one line.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return !HasSameSize ? string.Create(CultureInfo.InvariantCulture, $"the golden has {_expected.Width} x {_expected.Height} pixels and the render {_actual.Width} x {_actual.Height}")
            : IsEqual ? "equal"
            : string.Create(CultureInfo.InvariantCulture, $"{ChangedPixels} of {_actual.Width * _actual.Height} pixels differ, by at most {MaxChannelDelta} in a channel, first at ({First.X}, {First.Y})");
    }

    private static RgbaImage ToRgba(RasterImage image)
    {
        var copy = new RgbaImage(image.Width, image.Height);
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..(image.Width * 4)].CopyTo(copy.Pixels.AsSpan(y * image.Width * 4));
        }

        return copy;
    }

    private void Count()
    {
        for (int y = 0; y < _actual.Height; y++)
        {
            ReadOnlySpan<byte> expected = _expected.GetRowSpan(y);
            ReadOnlySpan<byte> actual = _actual.GetRowSpan(y);
            for (int x = 0; x < _actual.Width; x++)
            {
                int delta = Delta(expected, actual, x);
                if (delta == 0)
                {
                    continue;
                }

                First = ChangedPixels == 0 ? (x, y) : First;
                ChangedPixels++;
                MaxChannelDelta = Math.Max(MaxChannelDelta, delta);
            }
        }
    }

    private static int Delta(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, int x)
    {
        int delta = 0;
        for (int channel = 0; channel < 4; channel++)
        {
            delta = Math.Max(delta, Math.Abs(expected[(x * 4) + channel] - actual[(x * 4) + channel]));
        }

        return delta;
    }

    private RgbaImage Draw()
    {
        RgbaImage picture = ToRgba(_expected);
        for (int y = 0; y < _actual.Height; y++)
        {
            ReadOnlySpan<byte> expected = _expected.GetRowSpan(y);
            ReadOnlySpan<byte> actual = _actual.GetRowSpan(y);
            for (int x = 0; x < _actual.Width; x++)
            {
                Span<byte> pixel = picture.Pixels.AsSpan(((y * _actual.Width) + x) * 4, 4);
                if (Delta(expected, actual, x) > 0)
                {
                    s_changed.CopyTo(pixel);
                }
                else
                {
                    pixel[..3].Fill((byte)(192 + ((pixel[0] + pixel[1] + pixel[2]) / 12)));
                    pixel[3] = 255;
                }
            }
        }

        return picture;
    }
}
