// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>The pixels of an image.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Rgb">Three bytes of sRGB for each pixel.</param>
/// <param name="Alpha">The opacity, one byte for each pixel, or <see langword="null"/> when all are opaque.</param>
internal sealed record PdfPixels(int Width, int Height, byte[] Rgb, byte[]? Alpha);

/// <summary>One byte for each pixel: the opacity that a mask gives.</summary>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Values">The values, 255 for opaque.</param>
internal sealed record PdfAlphaPlane(int Width, int Height, byte[] Values);

/// <summary>
/// Decodes images to 8-bit sRGB (spec 31 FR-IMP-160 and FR-IMP-168): the filters, the samples, the <c>/Decode</c> array and the color space. An image above
/// <see cref="PdfImportLimits.MaxImagePixels"/> is reduced row by row with a box filter (PS3119), so its full size is never held as pixels.
/// </summary>
/// <remarks>
/// What the data says about itself wins over the dictionary for JPEG and JPEG 2000, as ISO 32000-2 sections 7.4.8 and 7.4.9 ask, except for the color space.
/// Rows that the data does not hold are white, and transparent in a stencil mask (PS3106). Data without a single row is not an image.
/// </remarks>
internal sealed class ImageDecoder
{
    private const byte Opaque = 255;

    private readonly PdfObjectStore _store;
    private readonly PdfStreamDecoder _streams;
    private readonly ColorSpaceReader _spaces;
    private readonly PdfImportLimits _limits;
    private readonly LimitGuard _guard;
    private readonly long _maxPixels;

    /// <summary>Initializes a decoder.</summary>
    /// <param name="document">The document.</param>
    /// <param name="spaces">The reader of the color spaces.</param>
    public ImageDecoder(PdfDocument document, ColorSpaceReader spaces)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(spaces);
        _store = document.Store;
        _streams = document.Streams;
        _spaces = spaces;
        _limits = _store.Limits;
        _guard = _store.Guard;

        // Four bytes of each pixel have to fit into an array.
        _maxPixels = Math.Min(_limits.MaxImagePixels, Array.MaxLength / 4);
    }

    /// <summary>Applies the filters in front of an image filter.</summary>
    /// <param name="stream">The image XObject.</param>
    /// <returns>The data.</returns>
    public PdfDecodedData Open(PdfStream stream)
    {
        return _streams.DecodeImageData(stream);
    }

    /// <summary>Applies the filters of an inline image in front of an image filter.</summary>
    /// <param name="dictionary">Its dictionary.</param>
    /// <param name="data">Its data.</param>
    /// <returns>The data.</returns>
    public PdfDecodedData Open(PdfDictionary dictionary, ReadOnlyMemory<byte> data)
    {
        return _streams.Pipeline.DecodeImageData(dictionary, data);
    }

    /// <summary>Tells whether an image is a stencil mask.</summary>
    /// <param name="dictionary">The dictionary of the image.</param>
    /// <returns><see langword="true"/> for <c>/ImageMask true</c>.</returns>
    public bool IsStencil(PdfDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        return _store.Resolve(dictionary.Get("ImageMask"u8)).AsBoolean() ?? false;
    }

    /// <summary>Reads the <c>/Decode</c> array.</summary>
    /// <param name="dictionary">The dictionary of the image.</param>
    /// <param name="components">The number of components.</param>
    /// <returns>Two numbers for each component, or <see langword="null"/> when the array is absent or damaged (PS3104).</returns>
    public double[]? ReadDecode(PdfDictionary dictionary, int components)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        PdfObject value = _store.Resolve(dictionary.Get("Decode"u8));
        if (value.IsNull)
        {
            return null;
        }

        double[]? decode = PdfNumbers.Read(value, _store.Resolve);
        if (decode is not null && decode.Length >= 2 * components)
        {
            return decode;
        }

        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        return null;
    }

    /// <summary>Decodes an image that is not a stencil mask, with its color-key mask and the opacity in its data. Other masks are left to <see cref="ImageMasks"/>.</summary>
    /// <param name="dictionary">The dictionary of the image.</param>
    /// <param name="data">What <see cref="Open(PdfStream)"/> returned.</param>
    /// <param name="resources">The resources in which its color space is looked up.</param>
    /// <param name="space">The color space that was used.</param>
    /// <returns>The pixels, or <see langword="null"/> when the image cannot be decoded.</returns>
    public PdfPixels? Decode(PdfDictionary dictionary, PdfDecodedData data, PdfDictionary resources, out PdfColorSpace? space)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        space = _spaces.Read(dictionary.Get("ColorSpace"u8), resources);
        if (space?.Kind == PdfColorSpaceKind.Pattern)
        {
            space = null;
        }

        if (ReadSource(dictionary, data, isStencil: false, ref space) is not { } source || space is null)
        {
            return null;
        }

        // JPEG 2000 ignores the array (ISO 32000-2 table 87).
        double[]? decode = data.ImageFilter == PdfFilterKind.Jpx ? null : ReadDecode(dictionary, space.Components);
        int[]? key = ImageMasks.ReadColorKey(dictionary, space.Components, _store);
        PdfPixels? pixels = ReadRows(source, space, decode, key);
        if (pixels is null || source.Alpha.IsEmpty)
        {
            return pixels;
        }

        var opacity = new PdfAlphaPlane(source.Width, source.Alpha.Length / source.Width, source.Alpha.ToArray());
        pixels = pixels with { Alpha = ImageMasks.Resample(opacity, pixels.Width, pixels.Height, isSoft: true) };
        if (source.IsPremultiplied)
        {
            ImageMasks.RemoveMatte(pixels, PdfRgb.Black);
        }

        return pixels;
    }

    /// <summary>Decodes a mask.</summary>
    /// <param name="dictionary">The dictionary of the mask.</param>
    /// <param name="data">What <see cref="Open(PdfStream)"/> returned.</param>
    /// <param name="isStencil">Whether 0 is opaque, as in stencil and explicit masks; in a soft mask the highest value is.</param>
    /// <returns>The opacity, or <see langword="null"/> when the mask cannot be decoded.</returns>
    public PdfAlphaPlane? DecodeMask(PdfDictionary dictionary, PdfDecodedData data, bool isStencil)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        PdfColorSpace? space = DeviceGraySpace.Instance;
        if (ReadSource(dictionary, data, isStencil, ref space) is not { } source)
        {
            return null;
        }

        // The first component counts when there are more, which only damaged files have.
        PdfPixels? pixels = ReadRows(source, DeviceGraySpace.Instance, ReadDecode(dictionary, 1), key: null);
        if (pixels is null)
        {
            return null;
        }

        byte[] values = new byte[pixels.Width * pixels.Height];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = pixels.Rgb[3 * i];
        }

        if (isStencil)
        {
            // Missing rows are white and so become transparent.
            SampleReader.Invert(values, Opaque);
        }

        return new PdfAlphaPlane(pixels.Width, pixels.Height, values);
    }

    // Finds the size, the depth and the samples, and corrects a color space that does not fit the data.
    private Source? ReadSource(PdfDictionary dictionary, PdfDecodedData data, bool isStencil, ref PdfColorSpace? space)
    {
        long? width = _store.Resolve(dictionary.Get("Width"u8)).AsInteger();
        long? height = _store.Resolve(dictionary.Get("Height"u8)).AsInteger();
        if (data.Status == PdfDecodeStatus.Unavailable)
        {
            return null;
        }

        if (data.ImageFilter == PdfFilterKind.Unknown)
        {
            long? bits = isStencil ? 1 : _store.Resolve(dictionary.Get("BitsPerComponent"u8)).AsInteger();
            return space is not null && IsSize(width) && IsSize(height) && bits is { } depth && SampleReader.IsDepth(depth)
                ? new Source(data.Data, (int)width!, (int)height!, space.Components, (int)depth)
                : null;
        }

        if (_streams.Pipeline.DecodeSamples(data, dictionary) is not { Width: > 0, Height: > 0, Components: > 0 } samples)
        {
            return null;
        }

        // Of JPEG 2000 the first components count; other data has to have as many as the color space.
        bool fits = space is not null && (space.Components == samples.Components || (data.ImageFilter == PdfFilterKind.Jpx && space.Components < samples.Components));
        if (!fits)
        {
            if (space is not null)
            {
                _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            }

            space = FromSamples(samples);
        }

        // Fax and JBIG2 data can end early, and then the dictionary knows the height.
        bool stated = data.ImageFilter is PdfFilterKind.CcittFax or PdfFilterKind.Jbig2 && samples.ReducedBy == 1 && IsSize(height);
        return new Source(samples.Data, samples.Width, stated ? (int)height!.Value : samples.Height, samples.Components, samples.BitsPerComponent)
        {
            Alpha = samples.Alpha,
            IsPremultiplied = samples.AlphaPremultiplied,
        };
    }

    private PdfColorSpace? FromSamples(PdfImageSamples samples)
    {
        PdfColorSpace? stated = samples.Color switch
        {
            PdfSampleColor.Gray => DeviceGraySpace.Instance,
            PdfSampleColor.Srgb => DeviceRgbSpace.Instance,
            PdfSampleColor.Cmyk => _spaces.Cmyk,
            PdfSampleColor.Icc => IccBasedSpace.FromProfile(samples.IccProfile.Span, samples.Components),
            _ => null,
        };
        if (stated is not null && stated.Components <= samples.Components)
        {
            return stated;
        }

        // Two components are a gray and something else, and more than four begin with the process colors.
        return _spaces.Device(samples.Components) ?? (samples.Components == 2 ? DeviceGraySpace.Instance : _spaces.Cmyk);
    }

    private static bool IsSize(long? value)
    {
        return value is > 0 and <= int.MaxValue;
    }

    private PdfPixels? ReadRows(Source source, PdfColorSpace space, double[]? decode, int[]? key)
    {
        long rowLength = SampleReader.RowLength((long)source.Width * source.Components, source.Bits);
        int rows = (int)Math.Min(source.Height, source.Data.Length / rowLength);
        if (rows == 0)
        {
            return null;
        }

        int factor = ImageFallbacks.ReductionFactor(source.Width, source.Height, _maxPixels);
        if (factor > 1)
        {
            _ = _guard.Check(_limits[PdfLimitKind.MaxImagePixels], Math.Max((long)source.Width * source.Height, Math.Min(_limits.MaxImagePixels, long.MaxValue - 1) + 1));
            if (source.Width > _maxPixels)
            {
                return null;
            }
        }

        int width = ImageFallbacks.Reduce(source.Width, factor);
        int height = ImageFallbacks.Reduce(source.Height, factor);
        long missing = (long)(height - ImageFallbacks.Reduce(rows, factor)) * width * 3;
        if (rows < source.Height)
        {
            // Pixels without data cost memory too, so they count like decoded data.
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfDecodeError);
            _ = _guard.Charge(_limits[PdfLimitKind.MaxTotalDecodedBytes], missing);
        }

        byte[] rgb = new byte[width * height * 3];
        byte[]? alpha = key is null ? null : new byte[width * height];
        var converter = new RowConverter(space, source.Width, source.Components, source.Bits, decode);
        BoxReducer? reducer = factor > 1 ? new BoxReducer(source.Width, factor) : null;
        byte[] line = reducer is null ? [] : new byte[source.Width * 3];
        byte[] lineAlpha = reducer is null || key is null ? [] : new byte[source.Width];
        ReadOnlySpan<byte> data = source.Data.Span;
        for (int y = 0; y < rows; y++)
        {
            _guard.Tick();
            Span<byte> colors = reducer is null ? rgb.AsSpan(y * width * 3, width * 3) : line;
            Span<byte> opacity = key is null ? default : reducer is null ? alpha.AsSpan(y * width, width) : lineAlpha;
            converter.Convert(data.Slice((int)(y * rowLength), (int)rowLength), colors);
            if (key is not null)
            {
                ImageMasks.ApplyColorKey(converter, key, source.Components, opacity);
            }

            if (reducer is not null)
            {
                reducer.Add(colors, opacity);
                if ((y + 1) % factor == 0 || y == rows - 1)
                {
                    int target = y / factor;
                    reducer.Flush(rgb.AsSpan(target * width * 3, width * 3), key is null ? default : alpha.AsSpan(target * width, width));
                }
            }
        }

        int filled = ImageFallbacks.Reduce(rows, factor);
        rgb.AsSpan(filled * width * 3).Fill(Opaque);
        alpha.AsSpan(key is null ? 0 : filled * width).Fill(Opaque);
        return new PdfPixels(width, height, rgb, alpha);
    }

    private readonly record struct Source(ReadOnlyMemory<byte> Data, int Width, int Height, int Components, int Bits)
    {
        public ReadOnlyMemory<byte> Alpha { get; init; }

        public bool IsPremultiplied { get; init; }
    }
}
