// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>Gets the samples of the soft mask of an image from its alpha values (spec 27 FR-PDF-145).</summary>
internal static class SoftMaskImageEncoder
{
    /// <summary>Gets the mask, or <see langword="null"/> when every pixel is opaque.</summary>
    /// <param name="alpha">One byte per pixel.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <returns>Gray samples of 1 bit when the values are only 0 and 255, of 8 bits otherwise.</returns>
    public static ImageSamples? GetMask(ReadOnlySpan<byte> alpha, int width, int height)
    {
        int count = checked(width * height);
        bool opaque = true;
        bool binary = true;
        for (int i = 0; i < count; i++)
        {
            byte value = alpha[i];
            opaque &= value == 255;
            binary &= value is 0 or 255;
        }

        if (opaque)
        {
            return null;
        }

        if (!binary)
        {
            return new ImageSamples(1, 8, alpha[..count].ToArray());
        }

        byte[] bits = new byte[count];
        for (int i = 0; i < count; i++)
        {
            bits[i] = alpha[i] == 0 ? (byte)0 : (byte)1;
        }

        return new ImageSamples(1, 1, FlateImageEncoder.Pack(bits, width, height, 1));
    }
}
