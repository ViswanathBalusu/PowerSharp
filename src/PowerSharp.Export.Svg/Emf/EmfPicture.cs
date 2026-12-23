// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>The pixels of a picture: red, green, blue and alpha, multiplied by the alpha, from the top.</summary>
internal sealed class EmfPicture
{
    private readonly byte[] _pixels;

    private EmfPicture(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
        bool opaque = true;
        bool empty = true;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            opaque &= pixels[i] == byte.MaxValue;
            empty &= pixels[i] == 0;
        }

        IsOpaque = opaque;
        IsEmpty = empty;
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets whether every pixel is opaque.</summary>
    public bool IsOpaque { get; }

    /// <summary>Gets whether every pixel is transparent.</summary>
    public bool IsEmpty { get; }

    /// <summary>Copies rendered pixels.</summary>
    public static EmfPicture From(MaterializedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        byte[] pixels = new byte[checked(4 * image.Size.Width * image.Size.Height)];
        ReadOnlySpan<byte> source = image.Pixels;
        for (int y = 0; y < image.Size.Height; y++)
        {
            source.Slice(y * image.Stride, 4 * image.Size.Width).CopyTo(pixels.AsSpan(4 * image.Size.Width * y));
        }

        return new EmfPicture(image.Size.Width, image.Size.Height, pixels);
    }

    /// <summary>Copies the pixels of an image of any format.</summary>
    public static EmfPicture From(RasterImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        using RasterImage? converted = image.PixelFormat == PixelFormat.Rgba32Premultiplied ? null : PixelConverter.Convert(image, PixelFormat.Rgba32Premultiplied);
        RasterImage source = converted ?? image;
        byte[] pixels = new byte[checked(4 * source.Width * source.Height)];
        for (int y = 0; y < source.Height; y++)
        {
            source.GetRowSpan(y)[..(4 * source.Width)].CopyTo(pixels.AsSpan(4 * source.Width * y));
        }

        return new EmfPicture(source.Width, source.Height, pixels);
    }

    /// <summary>Makes one pixel of a color, which covers an area with it.</summary>
    public static EmfPicture From(ColorF color)
    {
        using var pixel = RasterImage.Create(1, 1, PixelFormat.Rgba32);
        Rgba32 c = Graphics.ColorFExtensions.ToRgba8(color);
        Span<byte> row = pixel.GetRowSpan(0);
        row[0] = c.R;
        row[1] = c.G;
        row[2] = c.B;
        row[3] = c.A;
        return From(pixel);
    }

    /// <summary>Gets the picture with an opacity.</summary>
    /// <param name="opacity">The opacity, 0 to 1.</param>
    public EmfPicture WithOpacity(float opacity)
    {
        if (opacity >= 1f)
        {
            return this;
        }

        int factor = (int)MathF.Round(opacity * 255f);
        byte[] pixels = new byte[_pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(((_pixels[i] * factor) + 127) / 255);
        }

        return new EmfPicture(Width, Height, pixels);
    }

    /// <summary>Encodes the picture as a PNG file, or, when it is opaque and a quality is given, as a JPEG file.</summary>
    /// <param name="jpegQuality">The quality, or <see langword="null"/> for PNG.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The file.</returns>
    public byte[] Encode(int? jpegQuality, CancellationToken ct)
    {
        using var image = RasterImage.Create(Width, Height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < Height; y++)
        {
            _pixels.AsSpan(4 * Width * y, 4 * Width).CopyTo(image.GetRowSpan(y));
        }

        using RasterImage straight = PixelConverter.Convert(image, PixelFormat.Rgba32);
        using var output = new MemoryStream();
        straight.Encode(output, jpegQuality is { } quality && IsOpaque ? new JpegEncoderOptions(quality) : new PngEncoderOptions(), ct);
        return output.ToArray();
    }

    /// <summary>Appends a device-independent bitmap ([MS-WMF] section 2.2.2.9): the header and the rows from the bottom, 24 bits for an opaque picture, else 32 bits with alpha.</summary>
    /// <param name="data">Receives the bitmap.</param>
    public void WriteBits(EmfBuffer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        int pixel = IsOpaque ? 3 : 4;
        int used = Width * pixel;
        int stride = (used + 3) & ~3;
        Span<byte> bits = data.Append(checked(stride * Height));
        bits.Clear();
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> source = _pixels.AsSpan(4 * Width * y, 4 * Width);
            Span<byte> row = bits.Slice(stride * (Height - 1 - y), used);
            for (int x = 0; x < Width; x++)
            {
                row[pixel * x] = source[(4 * x) + 2];
                row[(pixel * x) + 1] = source[(4 * x) + 1];
                row[(pixel * x) + 2] = source[4 * x];
                if (pixel == 4)
                {
                    row[(pixel * x) + 3] = source[(4 * x) + 3];
                }
            }
        }
    }

    /// <summary>Appends the BitmapInfoHeader ([MS-WMF] section 2.2.2.3) of <see cref="WriteBits"/>.</summary>
    public void WriteInfo(EmfBuffer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        data.U32(40);
        data.I32(Width);
        data.I32(Height);
        data.U16(1);
        data.U16(IsOpaque ? (ushort)24 : (ushort)32);

        // BI_RGB without a color table; the size and the resolution say nothing.
        for (int i = 0; i < 6; i++)
        {
            data.U32(0);
        }
    }

    /// <summary>Gets the number of bytes of <see cref="WriteBits"/>.</summary>
    public int BitsLength => checked(((Width * (IsOpaque ? 3 : 4)) + 3) / 4 * 4 * Height);
}
