// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Imaging;

/// <summary>An image of the test harnesses: 8 bits each of red, green, blue and alpha, with straight alpha, rows from the top without padding (T36.04.01).</summary>
public sealed class RgbaImage
{
    /// <summary>Initializes a transparent image.</summary>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    public RgbaImage(int width, int height)
        : this(width, height, new byte[checked(Positive(width, nameof(width)) * Positive(height, nameof(height)) * 4)])
    {
    }

    /// <summary>Initializes an image over existing pixels.</summary>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="pixels">The pixels, <paramref name="width"/> × <paramref name="height"/> × 4 bytes. The image keeps the array.</param>
    /// <exception cref="ArgumentException">The array has another length.</exception>
    public RgbaImage(int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != checked(Positive(width, nameof(width)) * Positive(height, nameof(height)) * 4))
        {
            throw new ArgumentException($"An image of {width} x {height} needs {width * height * 4} bytes, not {pixels.Length}.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the pixels: red, green, blue, alpha.</summary>
    public byte[] Pixels { get; }

    /// <summary>Gets or sets a pixel.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    public (byte R, byte G, byte B, byte A) this[int x, int y]
    {
        get
        {
            int i = Offset(x, y);
            return (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
        }

        set
        {
            int i = Offset(x, y);
            (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]) = value;
        }
    }

    /// <summary>Copies an image from premultiplied pixels.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="premultiplied">The pixels: red, green, blue, each multiplied by alpha, and alpha.</param>
    /// <returns>The image with straight alpha.</returns>
    public static RgbaImage FromPremultiplied(int width, int height, ReadOnlySpan<byte> premultiplied)
    {
        RgbaImage image = new(width, height, premultiplied.ToArray());
        byte[] pixels = image.Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int alpha = pixels[i + 3];
            if (alpha is 0 or 255)
            {
                continue;
            }

            for (int c = i; c < i + 3; c++)
            {
                pixels[c] = (byte)Math.Min(255, ((pixels[c] * 255) + (alpha / 2)) / alpha);
            }
        }

        return image;
    }

    /// <summary>Copies the image.</summary>
    /// <returns>The copy.</returns>
    public RgbaImage Clone()
    {
        return new RgbaImage(Width, Height, [.. Pixels]);
    }

    /// <summary>Cuts out a rectangle.</summary>
    /// <param name="x">The left column.</param>
    /// <param name="y">The top row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The part.</returns>
    public RgbaImage Crop(int x, int y, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x + width, Width, nameof(width));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(y + height, Height, nameof(height));
        RgbaImage part = new(width, height);
        for (int row = 0; row < height; row++)
        {
            Pixels.AsSpan(Offset(x, y + row), width * 4).CopyTo(part.Pixels.AsSpan(row * width * 4));
        }

        return part;
    }

    /// <summary>Composites the image over an opaque gray, with gamma-encoded values (spec 36 section 6.3 step 2, RR-TST-005).</summary>
    /// <param name="background">The gray: 255 for white, 0 for black.</param>
    /// <returns>The opaque image, or this one when it is opaque already.</returns>
    public RgbaImage Over(byte background)
    {
        bool opaque = true;
        for (int i = 3; i < Pixels.Length && opaque; i += 4)
        {
            opaque = Pixels[i] == 255;
        }

        if (opaque)
        {
            return this;
        }

        RgbaImage result = Clone();
        byte[] pixels = result.Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int alpha = pixels[i + 3];
            for (int c = i; c < i + 3; c++)
            {
                pixels[c] = (byte)(((pixels[c] * alpha) + (background * (255 - alpha)) + 127) / 255);
            }

            pixels[i + 3] = 255;
        }

        return result;
    }

    private static int Positive(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, name);
        return value;
    }

    private int Offset(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return ((y * Width) + x) * 4;
    }
}
