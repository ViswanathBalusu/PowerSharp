// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Import.Pdf.Images;

/// <summary>An image in the blob store.</summary>
/// <param name="Blob">The file.</param>
/// <param name="Format">PNG or JPEG.</param>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
/// <param name="IsPlaceholder">Whether it stands for an image that could not be decoded.</param>
internal sealed record StoredImage(BlobId Blob, ImageFormat Format, int Width, int Height, bool IsPlaceholder = false)
{
    /// <summary>Gets the alt text of a placeholder, or <see langword="null"/>.</summary>
    public string? AlternateText => IsPlaceholder ? ImageFallbacks.AlternateText : null;

    /// <summary>Gets the pattern that has to be painted through the opacity of a stencil mask, or <see langword="null"/> when the colors are in the file.</summary>
    public PdfPattern? Pattern { get; init; }
}

/// <summary>A picture: an image and its place on the slide.</summary>
/// <param name="Image">The image.</param>
/// <param name="Placement">Its place.</param>
internal sealed record PlacedImage(StoredImage Image, ImagePlacement Placement);

/// <summary>
/// Puts the images of a document into a blob store (spec 31 FR-IMP-165 to FR-IMP-167): JPEG files that viewers show like the PDF page as they are, everything else
/// as PNG. The store is addressed by content, so equal images are one file; an XObject that is used again is not decoded again.
/// </summary>
internal sealed class ImageStore
{
    private readonly PdfObjectStore _objects;
    private readonly ColorSpaceReader _spaces;
    private readonly BlobStore _blobs;
    private readonly ImageDecoder _decoder;
    private readonly PdfImportLimits _limits;
    private readonly Dictionary<(PdfReference Image, PdfPaint? Paint), StoredImage> _known = [];
    private StoredImage? _placeholder;

    /// <summary>Initializes a store.</summary>
    /// <param name="document">The document.</param>
    /// <param name="spaces">The reader of the color spaces.</param>
    /// <param name="blobs">Receives the files.</param>
    public ImageStore(PdfDocument document, ColorSpaceReader spaces, BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(spaces);
        ArgumentNullException.ThrowIfNull(blobs);
        _objects = document.Store;
        _spaces = spaces;
        _blobs = blobs;
        _decoder = new ImageDecoder(document, spaces);
        _limits = _objects.Limits;
    }

    /// <summary>Gets the number of images that were decoded or passed through, repeated uses not counted.</summary>
    public int DecodedCount { get; private set; }

    /// <summary>Stores an image and finds its place. A sheared image is resampled into its bounds (PS3120).</summary>
    /// <param name="mark">The image.</param>
    /// <param name="pageToSlide">The matrix from the page to the slide.</param>
    /// <returns>The picture, or <see langword="null"/> when the image paints nothing.</returns>
    public PlacedImage? Place(ImageMark mark, in PdfMatrix pageToSlide)
    {
        ArgumentNullException.ThrowIfNull(mark);
        var placement = ImagePlacement.Create(mark.Matrix * pageToSlide);
        if (!placement.IsSheared)
        {
            return Store(mark) is { } image ? new PlacedImage(image, placement) : null;
        }

        if (IsInvisible(mark))
        {
            return null;
        }

        using RasterImage? pixels = Decode(mark, Open(mark), withAlpha: true);
        if (pixels is null)
        {
            return new PlacedImage(Placeholder(), placement);
        }

        _objects.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfGeometryApproximated);
        using RasterImage resampled = placement.Resample(pixels, _limits.MaxImagePixels, _objects.Guard);
        return new PlacedImage(Encode(resampled) with { Pattern = PatternOf(mark) }, placement);
    }

    /// <summary>Stores an image.</summary>
    /// <param name="mark">The image.</param>
    /// <returns>The file, a placeholder when the image cannot be decoded (PS3113), or <see langword="null"/> when the image paints nothing.</returns>
    public StoredImage? Store(ImageMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        if (IsInvisible(mark))
        {
            return null;
        }

        // The paint is a part of what a stencil mask shows.
        (PdfReference Image, PdfPaint? Paint)? key = mark.Stream?.Reference is { } reference ? (reference, _decoder.IsStencil(mark.Dictionary) ? mark.Paint : null) : null;
        if (key is { } known && _known.TryGetValue(known, out StoredImage? stored))
        {
            return stored.IsPlaceholder ? Placeholder() : stored;
        }

        DecodedCount++;
        PdfDecodedData data = Open(mark);
        stored = PassThrough(mark, data);
        if (stored is null)
        {
            using RasterImage? pixels = Decode(mark, data, withAlpha: false);
            stored = pixels is null ? Placeholder() : Encode(pixels) with { Pattern = PatternOf(mark) };
        }

        if (key is { } added)
        {
            _known[added] = stored;
        }

        return stored;
    }

    private bool IsInvisible(ImageMark mark)
    {
        return mark.Paint.IsNone && _decoder.IsStencil(mark.Dictionary);
    }

    /// <summary>Tells whether an image is the mask that its paint shows through.</summary>
    /// <param name="mark">The image.</param>
    /// <returns><see langword="true"/> for a stencil mask.</returns>
    public bool IsStencil(ImageMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        return _decoder.IsStencil(mark.Dictionary);
    }

    private PdfPattern? PatternOf(ImageMark mark)
    {
        return _decoder.IsStencil(mark.Dictionary) ? mark.Paint.Pattern : null;
    }

    private PdfDecodedData Open(ImageMark mark)
    {
        return mark.Stream is { } stream ? _decoder.Open(stream) : _decoder.Open(mark.Dictionary, mark.InlineData);
    }

    private StoredImage Placeholder()
    {
        ImageFallbacks.ReportPlaceholder(_objects.Guard);
        return _placeholder ??= new StoredImage(_blobs.Add(ImageFallbacks.CreatePlaceholder()), ImageFormat.Png, 1, 1, IsPlaceholder: true);
    }

    // FR-IMP-166. The file is used when a viewer shows it like the page: the color space is that of the file, and nothing changes the samples.
    private StoredImage? PassThrough(ImageMark mark, PdfDecodedData data)
    {
        PdfDictionary dictionary = mark.Dictionary;
        PdfObject filter = _objects.Resolve(dictionary.Get("Filter"u8));
        bool isAlone = data is { ImageFilter: PdfFilterKind.Dct, Status: PdfDecodeStatus.Complete } && filter.AsArray() is null or { Count: 1 };
        if (!isAlone || _decoder.IsStencil(dictionary) || _objects.Resolve(dictionary.Get("SMask"u8)) is PdfStream
            || _objects.Resolve(dictionary.Get("Mask"u8)) is PdfStream or PdfArray)
        {
            return null;
        }

        PdfColorSpace? space = _spaces.Read(dictionary.Get("ColorSpace"u8), mark.Resources);
        if (space is not (DeviceGraySpace or DeviceRgbSpace or IccBasedSpace { IsDeviceEquivalent: true }) || !IsDefault(_decoder.ReadDecode(dictionary, space.Components), space.Components))
        {
            return null;
        }

        // A viewer does not know /ColorTransform, so the file has to say the same.
        if (space.Components == 3 && DctFilter.ReadColorTransform(data.ImageParameters, _objects.Resolve) == false)
        {
            return null;
        }

        if (!ImageSniffer.TryIdentify(data.Data.Span, out ImageInfo? info) || info.Format != ImageFormat.Jpeg || info.SamplesPerPixel != space.Components || info.BitsPerSample != 8
            || info.PixelWidth <= 0 || info.PixelHeight <= 0 || (long)info.PixelWidth * info.PixelHeight > _limits.MaxImagePixels)
        {
            return null;
        }

        return new StoredImage(_blobs.Add(data.Data.Span), ImageFormat.Jpeg, info.PixelWidth, info.PixelHeight);
    }

    private static bool IsDefault(double[]? decode, int components)
    {
        for (int i = 0; decode is not null && i < 2 * components; i++)
        {
            if (decode[i] != i % 2)
            {
                return false;
            }
        }

        return true;
    }

    private RasterImage? Decode(ImageMark mark, PdfDecodedData data, bool withAlpha)
    {
        if (_decoder.IsStencil(mark.Dictionary))
        {
            if (_decoder.DecodeMask(mark.Dictionary, data, isStencil: true) is not { } mask)
            {
                return null;
            }

            PdfRgb color = mark.Paint.Color;
            return Compose(mask.Width, mask.Height, [], color, mask.Values, withAlpha);
        }

        PdfPixels? pixels = _decoder.Decode(mark.Dictionary, data, mark.Resources, out PdfColorSpace? space);
        if (pixels is null)
        {
            return null;
        }

        pixels = ImageMasks.Apply(pixels, mark.Dictionary, space!, _decoder, _objects);
        return Compose(pixels.Width, pixels.Height, pixels.Rgb, default, pixels.Alpha, withAlpha);
    }

    // The colors, or one color when there are none, with an alpha channel only when a pixel needs it.
    private RasterImage Compose(int width, int height, ReadOnlySpan<byte> rgb, PdfRgb color, byte[]? alpha, bool withAlpha)
    {
        bool hasAlpha = withAlpha || (alpha is not null && alpha.AsSpan().ContainsAnyExcept((byte)255));
        int bytes = hasAlpha ? 4 : 3;
        var image = RasterImage.Create(width, height, hasAlpha ? PixelFormat.Rgba32 : PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            _objects.Guard.Tick();
            Span<byte> row = image.GetRowSpan(y);
            if (!hasAlpha && !rgb.IsEmpty)
            {
                rgb.Slice(y * width * 3, width * 3).CopyTo(row);
                continue;
            }

            for (int x = 0; x < width; x++)
            {
                int index = (y * width) + x;
                Span<byte> pixel = row.Slice(x * bytes, bytes);
                (pixel[0], pixel[1], pixel[2]) = rgb.IsEmpty ? (color.R, color.G, color.B) : (rgb[3 * index], rgb[(3 * index) + 1], rgb[(3 * index) + 2]);
                if (hasAlpha)
                {
                    pixel[3] = alpha is null ? (byte)255 : alpha[index];
                }
            }
        }

        return image;
    }

    private StoredImage Encode(RasterImage image)
    {
        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(), _objects.Guard.CancellationToken);
        return new StoredImage(_blobs.Add(stream.GetBuffer().AsSpan(0, (int)stream.Length)), ImageFormat.Png, image.Width, image.Height);
    }
}
