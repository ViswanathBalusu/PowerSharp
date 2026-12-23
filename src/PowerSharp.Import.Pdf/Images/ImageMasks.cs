// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>
/// The masks of images (ISO 32000-2 sections 8.9.6 and 11.6.5.2, spec 31 FR-IMP-162 and FR-IMP-163), which become the opacity of the picture. A soft mask comes
/// before another one, and opacity in the image data before both.
/// </summary>
internal static class ImageMasks
{
    private const byte Opaque = 255;

    /// <summary>Gives an image the opacity of its explicit or soft mask.</summary>
    /// <param name="pixels">The image.</param>
    /// <param name="dictionary">Its dictionary.</param>
    /// <param name="space">Its color space, in which <c>/Matte</c> is given.</param>
    /// <param name="decoder">Decodes the mask.</param>
    /// <param name="store">The objects of the document.</param>
    /// <returns>The image with its opacity; unchanged when it has no mask or the mask cannot be decoded.</returns>
    public static PdfPixels Apply(PdfPixels pixels, PdfDictionary dictionary, PdfColorSpace space, ImageDecoder decoder, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(decoder);
        ArgumentNullException.ThrowIfNull(store);
        PdfStream? soft = store.Resolve(dictionary.Get("SMask"u8)).AsStream();
        PdfStream? mask = soft ?? store.Resolve(dictionary.Get("Mask"u8)).AsStream();
        if (mask is null || (soft is not null && HasOwnOpacity(dictionary, store)))
        {
            return pixels;
        }

        if (decoder.DecodeMask(mask.Dictionary, decoder.Open(mask), isStencil: soft is null) is not { } plane)
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return pixels;
        }

        pixels = pixels with { Alpha = Resample(plane, pixels.Width, pixels.Height, isSoft: soft is not null) };
        if (soft is not null && PdfNumbers.Read(soft.Dictionary.Get("Matte"u8), store.Resolve) is { } matte && matte.Length == space.Components)
        {
            space.Clamp(matte);
            RemoveMatte(pixels, space.ToRgb(matte));
        }

        return pixels;
    }

    /// <summary>Reads a color-key mask.</summary>
    /// <param name="dictionary">The dictionary of the image.</param>
    /// <param name="components">The number of its components.</param>
    /// <param name="store">The objects of the document.</param>
    /// <returns>The lowest and the highest transparent sample of each component, or <see langword="null"/> when there is no usable one or a soft mask replaces it.</returns>
    public static int[]? ReadColorKey(PdfDictionary dictionary, int components, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(store);
        if (store.Resolve(dictionary.Get("Mask"u8)) is not PdfArray array || store.Resolve(dictionary.Get("SMask"u8)) is PdfStream || HasOwnOpacity(dictionary, store))
        {
            return null;
        }

        int[]? key = array.Count >= 2 * components ? new int[2 * components] : null;
        for (int i = 0; i < key?.Length; i++)
        {
            if (store.Resolve(array[i]).AsNumber() is not { } value)
            {
                key = null;
                break;
            }

            key[i] = (int)Math.Clamp(value, -1, ushort.MaxValue + 1);
        }

        if (key is null)
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return key;
    }

    /// <summary>Finds the transparent pixels of the row that was converted last.</summary>
    /// <param name="converter">The converter, which still has the samples.</param>
    /// <param name="key">The color-key mask.</param>
    /// <param name="stride">The components of a pixel in the data.</param>
    /// <param name="alpha">Receives the opacity: 0 for a pixel whose samples are all in their ranges.</param>
    public static void ApplyColorKey(RowConverter converter, ReadOnlySpan<int> key, int stride, Span<byte> alpha)
    {
        ArgumentNullException.ThrowIfNull(converter);
        for (int x = 0; x < alpha.Length; x++)
        {
            bool inside = true;
            for (int c = 0; inside && c < key.Length / 2; c++)
            {
                int sample = converter.Sample((x * stride) + c);
                inside = sample >= key[2 * c] && sample <= key[(2 * c) + 1];
            }

            alpha[x] = inside ? (byte)0 : Opaque;
        }
    }

    /// <summary>Scales a mask to the size of its image.</summary>
    /// <param name="plane">The mask.</param>
    /// <param name="width">The width of the image.</param>
    /// <param name="height">The height of the image.</param>
    /// <param name="isSoft">Whether values between pixels are interpolated; the edges of other masks stay hard when they are enlarged.</param>
    /// <returns>The opacity of each pixel of the image.</returns>
    public static byte[] Resample(PdfAlphaPlane plane, int width, int height, bool isSoft)
    {
        ArgumentNullException.ThrowIfNull(plane);
        if (plane.Width == width && plane.Height == height)
        {
            return plane.Values;
        }

        using var source = RasterImage.Create(plane.Width, plane.Height, PixelFormat.Gray8);
        for (int y = 0; y < plane.Height; y++)
        {
            plane.Values.AsSpan(y * plane.Width, plane.Width).CopyTo(source.GetRowSpan(y));
        }

        using RasterImage scaled = Resampler.Resample(source, width, height, isSoft ? ResampleFilter.Triangle : ResampleFilter.Box);
        byte[] result = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            scaled.GetRowSpan(y)[..width].CopyTo(result.AsSpan(y * width));
        }

        return result;
    }

    /// <summary>
    /// Takes the matte color out of colors that were blended with it in advance: <c>c = m + (c' - m) / alpha</c> (section 11.6.5.2). It is done in sRGB, which is
    /// exact for DeviceGray and DeviceRGB.
    /// </summary>
    /// <param name="pixels">The image, whose colors are changed.</param>
    /// <param name="matte">The matte color.</param>
    public static void RemoveMatte(PdfPixels pixels, PdfRgb matte)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Alpha is not { } alpha)
        {
            return;
        }

        for (int i = 0; i < alpha.Length; i++)
        {
            if (alpha[i] is > 0 and < Opaque)
            {
                Span<byte> color = pixels.Rgb.AsSpan(3 * i, 3);
                color[0] = Remove(color[0], matte.R, alpha[i]);
                color[1] = Remove(color[1], matte.G, alpha[i]);
                color[2] = Remove(color[2], matte.B, alpha[i]);
            }
        }
    }

    private static byte Remove(int color, int matte, int alpha)
    {
        return (byte)Math.Clamp(matte + (int)Math.Round((color - matte) * 255.0 / alpha, MidpointRounding.AwayFromZero), 0, 255);
    }

    // JPEG 2000 data whose own opacity the image uses.
    private static bool HasOwnOpacity(PdfDictionary dictionary, PdfObjectStore store)
    {
        return store.Resolve(dictionary.Get("SMaskInData"u8)).AsInteger() is 1 or 2;
    }
}
