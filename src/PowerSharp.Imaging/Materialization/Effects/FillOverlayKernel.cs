// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Layers;
using PowerSharp.Imaging.Svg.Filters;

namespace PowerSharp.Imaging;

/// <summary>
/// The <c>fillOverlay</c> image effect (spec 14 T14.15.05, FR-FMT-163): the paint blended over the pixel with the blend mode inside the alpha of
/// the image, by the formula of spec 25 FR-RAS-237 with the blend functions of the SVG filters.
/// </summary>
internal static class FillOverlayKernel
{
    /// <summary>Blends a paint image over an image, keeping the alpha of the image.</summary>
    /// <param name="image">The image in <see cref="PixelFormat.Rgba32"/> (straight alpha); it is changed.</param>
    /// <param name="paint">The paint, the same size as the image, in <see cref="PixelFormat.Rgba32"/> (straight alpha).</param>
    /// <param name="mode">The blend mode.</param>
    /// <param name="overPicture">
    /// Whether the paint composites over the picture, as PowerPoint draws <c>a:fillOverlay</c>: where the picture is transparent the paint
    /// shows. Otherwise it stays inside the alpha of the picture.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    internal static void Apply(RasterImage image, RasterImage paint, BlendMode mode, bool overPicture, CancellationToken cancellationToken)
    {
        for (int y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Span<byte> row = image.GetRowSpan(y);
            ReadOnlySpan<byte> over = paint.GetRowSpan(y);
            for (int i = 0; i < row.Length; i += 4)
            {
                double alphaS = over[i + 3] / 255.0;
                double alphaB = row[i + 3] / 255.0;
                if (alphaS == 0 || (alphaB == 0 && !overPicture))
                {
                    continue;
                }

                (double r, double g, double b) = FilterPrimitives.BlendRgb(
                    mode,
                    (row[i] / 255.0, row[i + 1] / 255.0, row[i + 2] / 255.0),
                    (over[i] / 255.0, over[i + 1] / 255.0, over[i + 2] / 255.0));
                if (!overPicture)
                {
                    row[i] = Mix(over[i], r, row[i], alphaS, alphaB);
                    row[i + 1] = Mix(over[i + 1], g, row[i + 1], alphaS, alphaB);
                    row[i + 2] = Mix(over[i + 2], b, row[i + 2], alphaS, alphaB);
                    continue;
                }

                double alpha = alphaS + (alphaB * (1 - alphaS));
                row[i] = Over(over[i], r, row[i], alphaS, alphaB, alpha);
                row[i + 1] = Over(over[i + 1], g, row[i + 1], alphaS, alphaB, alpha);
                row[i + 2] = Over(over[i + 2], b, row[i + 2], alphaS, alphaB, alpha);
                row[i + 3] = ImageEffectKernels.ToByte(alpha);
            }
        }
    }

    // Source-over with a blend: c_o = a_s (1 - a_b) C_s + a_s a_b B + (1 - a_s) a_b C_b, premultiplied.
    private static byte Over(byte source, double blended, byte backdrop, double alphaS, double alphaB, double alpha)
    {
        double premultiplied = (alphaS * (1 - alphaB) * (source / 255.0)) + (alphaS * alphaB * blended) + ((1 - alphaS) * alphaB * (backdrop / 255.0));
        return ImageEffectKernels.ToByte(premultiplied / alpha);
    }

    // c_o = a_s a_b ((1 - a_b) C_s + a_b B) + (1 - a_s) c_b, premultiplied; the alpha stays a_b.
    private static byte Mix(byte source, double blended, byte backdrop, double alphaS, double alphaB)
    {
        double mixed = ((1 - alphaB) * (source / 255.0)) + (alphaB * blended);
        double premultiplied = (alphaS * alphaB * mixed) + ((1 - alphaS) * (backdrop / 255.0) * alphaB);
        return ImageEffectKernels.ToByte(premultiplied / alphaB);
    }
}
