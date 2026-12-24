// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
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
        using BlendMemo? memo = BlendMemo.IsSeparable(mode) ? new BlendMemo(mode, overPicture) : null;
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

                if (memo is not null && memo.Enter(over[i + 3], row[i + 3]))
                {
                    row[i] = memo.Get(over[i], row[i]);
                    row[i + 1] = memo.Get(over[i + 1], row[i + 1]);
                    row[i + 2] = memo.Get(over[i + 2], row[i + 2]);
                    row[i + 3] = memo.Alpha;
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

    /// <summary>
    /// Keeps the channels that a blend gave for one pair of alphas, because most pictures and paints are opaque. The other pairs are computed for
    /// each pixel, until one comes twice in a row.
    /// </summary>
    private sealed class BlendMemo(BlendMode mode, bool overPicture) : IDisposable
    {
        private const int Size = 256 * 256;
        private const int MaxGeneration = (1 << 24) - 1;

        // For a channel of the paint and one of the picture: the generation of the entry, and the result in the lowest byte.
        private uint[]? _values;
        private uint _generation;
        private int _pair = -1;
        private int _last = -1;
        private double _alphaS;
        private double _alphaB;
        private double _alpha;

        /// <summary>Gets the alpha of the result for the pair of alphas.</summary>
        internal byte Alpha { get; private set; }

        /// <summary>Tells whether a mode blends each channel on its own.</summary>
        internal static bool IsSeparable(BlendMode mode)
        {
            return mode is not (BlendMode.Hue or BlendMode.Saturation or BlendMode.Color or BlendMode.Luminosity);
        }

        /// <summary>Goes on to a pixel. Tells whether <see cref="Get"/> has its channels.</summary>
        internal bool Enter(byte paint, byte picture)
        {
            int pair = (paint << 8) | picture;
            if (pair == _pair)
            {
                return true;
            }

            if (pair != _last)
            {
                _last = pair;
                return false;
            }

            _pair = pair;
            _alphaS = paint / 255.0;
            _alphaB = picture / 255.0;
            _alpha = _alphaS + (_alphaB * (1 - _alphaS));
            Alpha = overPicture ? ImageEffectKernels.ToByte(_alpha) : picture;
            _values ??= ArrayPool<uint>.Shared.Rent(Size);
            if (_generation is 0 or MaxGeneration)
            {
                _values.AsSpan(0, Size).Clear();
                _generation = 0;
            }

            _generation++;
            return true;
        }

        /// <summary>Gets a channel of the result.</summary>
        internal byte Get(byte source, byte backdrop)
        {
            ref uint value = ref _values![(source << 8) | backdrop];
            if (value >> 8 != _generation)
            {
                double blended = FilterPrimitives.BlendRgb(mode, (backdrop / 255.0, 0, 0), (source / 255.0, 0, 0)).R;
                byte result = overPicture ? Over(source, blended, backdrop, _alphaS, _alphaB, _alpha) : Mix(source, blended, backdrop, _alphaS, _alphaB);
                value = (_generation << 8) | result;
            }

            return (byte)value;
        }

        public void Dispose()
        {
            if (_values is not null)
            {
                ArrayPool<uint>.Shared.Return(_values);
                _values = null;
            }
        }
    }
}
