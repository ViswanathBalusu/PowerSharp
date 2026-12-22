// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading;
using PowerSharp.Export.Pdf.Color;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>The settings of the images of a document.</summary>
internal sealed record PdfImageSettings
{
    public float? Resolution { get; init; }

    public PdfImageCompression Compression { get; init; } = PdfImageCompression.Auto;

    public int JpegQuality { get; init; } = 95;

    public bool PassThroughJpeg { get; init; } = true;

    public ColorKeyMask? TransparentColor { get; init; }

    public int PdfAPart { get; init; }

    public CompressionLevel Level { get; init; } = CompressionLevel.Optimal;

    public long MaxPixels { get; init; } = ResourceLimits.Server.MaxImagePixels;

    public long MaxSide { get; init; } = ResourceLimits.Server.MaxImageDimension;

    public DiagnosticsReporter? Diagnostics { get; init; }

    /// <summary>Gets the file of a picture, or <see langword="null"/> when it cannot be read; without it no file is passed through.</summary>
    public Func<BlobId, IBlobSource?>? Files { get; init; }
}

/// <summary>
/// The image XObjects of a document (spec 27 FR-PDF-140, FR-PDF-141): a picture gets its object number at its first use, the largest size
/// over all its uses is kept, and it is encoded and written at the end of the document, in the order of the numbers. Until then only the
/// description of the picture is held, never its bytes.
/// </summary>
internal sealed class PdfImageRegistry
{
    private static readonly RectangleF s_fullCrop = new(0f, 0f, 1f, 1f);

    private readonly PdfObjectWriter _objects;
    private readonly PdfStreamWriter _streams;
    private readonly IImageMaterializer _materializer;
    private readonly PageTransparencyTracker? _transparency;
    private readonly Dictionary<(ImageResource Image, bool Smooth), Entry> _entries = [];
    private readonly List<Entry> _order = [];
    private ColorSpaceRegistry? _colorSpaces;
    private int _written;

    public PdfImageRegistry(PdfObjectWriter objects, PdfStreamWriter streams, IImageMaterializer materializer, PdfImageSettings settings, PageTransparencyTracker? transparency)
    {
        _objects = objects;
        _streams = streams;
        _materializer = materializer;
        Settings = settings;
        _transparency = transparency;
    }

    public PdfImageSettings Settings { get; }

    /// <summary>Gets the number of images, without soft masks.</summary>
    public int ImageCount => _order.Count;

    public int PassedThroughCount { get; private set; }

    public int FlateCount { get; private set; }

    public int JpegCount { get; private set; }

    public int DownsampledCount { get; private set; }

    /// <summary>Gets the object number of a picture and records the size that this use needs.</summary>
    /// <param name="image">The picture; not a vector picture.</param>
    /// <param name="needed">The pixels that the whole cropped picture needs for this use.</param>
    /// <param name="interpolation">How it is to be sampled.</param>
    /// <param name="pageIndex">The page of the use, for diagnostics.</param>
    /// <returns>The object number.</returns>
    public int Use(ImageResource image, (double Width, double Height) needed, ImageInterpolation interpolation, int pageIndex)
    {
        (ImageResource, bool) key = (image, interpolation != ImageInterpolation.Nearest);
        if (!_entries.TryGetValue(key, out Entry? entry))
        {
            entry = new Entry(image, _objects.AllocateObjectNumber(), interpolation, pageIndex);
            _entries.Add(key, entry);
            _order.Add(entry);

            // FR-PDF-098: the page group is decided with the page, long before the image is encoded.
            if (_transparency is not null && Settings.PdfAPart != 1 && ImageDictionaryPolicy.MayHaveAlpha(image, Settings.Files?.Invoke(image.Source)))
            {
                _transparency.MarkTransparent(entry.Number);
            }
        }

        entry.Needed = (Math.Max(entry.Needed.Width, needed.Width), Math.Max(entry.Needed.Height, needed.Height));
        return entry.Number;
    }

    /// <summary>Encodes and writes the images that are not written yet.</summary>
    /// <param name="ct">A token that cancels the work.</param>
    public void WriteAll(CancellationToken ct)
    {
        for (; _written < _order.Count; _written++)
        {
            ct.ThrowIfCancellationRequested();
            Write(_order[_written], ct);
        }
    }

    private void Write(Entry entry, CancellationToken ct)
    {
        ImageResource image = entry.Image;
        var source = new Size2I(
            ResolutionPolicy.Round((double)image.PixelSize.Width * image.Crop.Width),
            ResolutionPolicy.Round((double)image.PixelSize.Height * image.Crop.Height));
        bool pdfA = Settings.PdfAPart > 0;
        Size2I target = Settings.Resolution is null ? source : ResolutionPolicy.Target(source, entry.Needed);
        if (ImageDictionaryPolicy.NeedsPreResample(entry.Interpolation, pdfA, source, entry.Needed))
        {
            target = new Size2I(ResolutionPolicy.Round(entry.Needed.Width), ResolutionPolicy.Round(entry.Needed.Height));
        }

        Size2I capped = ResolutionPolicy.Cap(target, Settings.MaxPixels, Settings.MaxSide);
        if (capped != target)
        {
            Report(DiagnosticDescriptors.ImageAbovePixelLimitDownsampled, entry);
            target = capped;
        }

        bool reduced = target.Width < source.Width || target.Height < source.Height;
        DownsampledCount += reduced ? 1 : 0;

        ReadOnlyMemory<byte> file = default;
        CmykJpegInfo jpeg = default;
        CmykJpegDecision cmyk = default;
        bool canPass = false;
        if (Settings.PassThroughJpeg && target == source && JpegPassThrough.IsCandidate(image) && Read(image.Source) is { Length: > 0 } bytes)
        {
            if (JpegPassThrough.TryRead(image, bytes.Span, out jpeg))
            {
                file = bytes;
                canPass = true;
                if (jpeg.IsCmyk)
                {
                    ReadOnlyMemory<byte> profile = image.IccProfile is { } icc ? Read(icc) : default;
                    if (profile.Length > 8 && profile.Span[8] > (Settings.PdfAPart == 1 ? 2 : 4))
                    {
                        // PDF 1.4 and PDF/A-1 know version 2 of ICC profiles, later files version 4 (ISO 32000-1 Table 67).
                        profile = default;
                    }

                    cmyk = CmykJpegPolicy.Resolve(jpeg, profile.Span, pdfA, _colorSpaces ??= new ColorSpaceRegistry(_objects, _streams, Settings.Diagnostics));
                    canPass = cmyk.Action == CmykJpegAction.PassThrough;
                }
                else
                {
                    canPass = image.ColorSpace != ImageColorSpace.Cmyk;
                }
            }
            else if (jpeg.IsReadable && !jpeg.IsDctDecodeFrame)
            {
                Report(DiagnosticDescriptors.JPEGVariantCannotPassThrough, entry);
            }
        }

        bool jpegSource = image.Format == ImageFormat.Jpeg;
        ImageEncodings candidates = ImageCompressionPolicy.Candidates(Settings.Compression, jpegSource, canPass, jpegSource && image.Effects.IsEmpty);
        if (candidates == ImageEncodings.PassThrough)
        {
            WritePassThrough(entry, file.Span, jpeg, cmyk);
            return;
        }

        Encode(entry, source, target, canPass, file, jpeg, cmyk, ct);
    }

    private void Encode(Entry entry, Size2I source, Size2I target, bool canPass, ReadOnlyMemory<byte> file, in CmykJpegInfo jpeg, in CmykJpegDecision cmyk, CancellationToken ct)
    {
        ImageResource image = entry.Image;
        using MaterializedImage materialized = _materializer.Materialize(image, target, ct);
        ReadOnlySpan<byte> pixels = materialized.Pixels;
        Size2I size = materialized.Size;
        int stride = materialized.Stride;

        // The materializer halves only; the resampler makes the exact size.
        using RasterImage? resampled = target != source && size != target ? Resample(materialized, target, entry.Interpolation) : null;
        byte[]? packed = null;
        if (resampled is not null)
        {
            size = target;
            stride = 4 * size.Width;
            packed = new byte[checked(stride * size.Height)];
            for (int y = 0; y < size.Height; y++)
            {
                resampled.GetRowSpan(y).CopyTo(packed.AsSpan(y * stride));
            }

            pixels = packed;
        }

        int width = size.Width;
        int height = size.Height;
        int count = checked(width * height);
        byte[] color = ArrayPool<byte>.Shared.Rent(checked(count * 3));
        byte[] alpha = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            _ = RasterIslandWriter.Unpremultiply(pixels, width, height, stride, color, alpha);
            bool stencil = Settings.PdfAPart == 1;
            if (stencil)
            {
                // FR-PDF-102: the alpha is on and off, except where a smaller size mixed the two; other images were flattened.
                foreach (ref byte value in alpha.AsSpan(0, count))
                {
                    value = value < 128 ? (byte)0 : (byte)255;
                }
            }

            ImageSamples? mask = SoftMaskImageEncoder.GetMask(alpha, width, height);

            ReadOnlySpan<byte> rgb = color.AsSpan(0, count * 3);
            ColorKeyMask? key = Settings.TransparentColor;
            if (key is not null && mask is not null)
            {
                Report(DiagnosticDescriptors.ColorKeyMaskIgnoredForImage, entry);
                key = null;
            }

            CompressionLevel level = ImageCompressionPolicy.Level(Settings.Compression, Settings.Level);
            ImageEncodings candidates = ImageCompressionPolicy.Candidates(Settings.Compression, image.Format == ImageFormat.Jpeg, canPass, mask is null);
            ImageSamples samples = FlateImageEncoder.Pack(rgb, width, height, keepDirect: key is not null);
            byte[]? flate = (candidates & ImageEncodings.Flate) != 0 ? FlateImageEncoder.Encode(samples, width, height, level) : null;
            bool gray = samples is { Colors: 1, Palette: null };
            byte[]? encoded = (candidates & ImageEncodings.Jpeg) != 0 ? EncodeJpeg(rgb, width, height, gray, ct) : null;
            ImageEncodings chosen = ImageCompressionPolicy.Smallest(
                flate?.Length, encoded?.Length, (candidates & ImageEncodings.PassThrough) != 0 ? file.Length : null);
            if (chosen == ImageEncodings.PassThrough)
            {
                WritePassThrough(entry, file.Span, jpeg, cmyk);
                return;
            }

            int maskNumber = 0;
            if (mask is { } alphaSamples)
            {
                maskNumber = _objects.AllocateObjectNumber();
                if (!stencil)
                {
                    _transparency?.MarkTransparent(entry.Number);
                }
            }

            int components = gray || samples.Palette is not null ? 1 : 3;
            int[]? ranges = key is null ? null : ImageDictionaryPolicy.ColorKey(key, components);
            bool smooth = ImageDictionaryPolicy.Interpolate(entry.Interpolation, Settings.PdfAPart > 0);
            if (chosen == ImageEncodings.Jpeg)
            {
                JpegCount++;
                var dictionary = new Dictionary(width, height, gray ? 1 : 3, 8) { Jpeg = true, Mask = maskNumber, IsStencilled = stencil, ColorKey = ranges, Interpolate = smooth };
                _ = _streams.Write(entry.Number, encoded, PdfStreamFilter.None, dictionary, WriteEntries);
            }
            else
            {
                FlateCount++;
                var dictionary = new Dictionary(width, height, samples.Colors, samples.Bits) { Palette = samples.Palette, Mask = maskNumber, IsStencilled = stencil, ColorKey = ranges, Interpolate = smooth };
                _ = _streams.Write(entry.Number, flate, PdfStreamFilter.None, dictionary, WriteEntries);
            }

            if (mask is { } written)
            {
                byte[] data = FlateImageEncoder.Encode(written, width, height, level);
                _ = _streams.Write(maskNumber, data, PdfStreamFilter.None, new Dictionary(width, height, 1, written.Bits) { IsStencil = stencil, Interpolate = smooth }, WriteEntries);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(color);
            ArrayPool<byte>.Shared.Return(alpha);
        }
    }

    private static RasterImage Resample(MaterializedImage pixels, Size2I target, ImageInterpolation interpolation)
    {
        using var image = RasterImage.Create(pixels.Size.Width, pixels.Size.Height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < pixels.Size.Height; y++)
        {
            pixels.Pixels.Slice(y * pixels.Stride, 4 * pixels.Size.Width).CopyTo(image.GetRowSpan(y));
        }

        ResampleFilter filter = target.Width > pixels.Size.Width ? ImageDictionaryPolicy.Filter(interpolation) : ResampleFilter.Lanczos3;
        return Resampler.Resample(image, target.Width, target.Height, filter);
    }

    private byte[] EncodeJpeg(ReadOnlySpan<byte> rgb, int width, int height, bool gray, CancellationToken ct)
    {
        using var image = RasterImage.Create(width, height, gray ? PixelFormat.Gray8 : PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                ReadOnlySpan<byte> pixel = rgb.Slice(((y * width) + x) * 3, 3);
                if (gray)
                {
                    row[x] = pixel[0];
                }
                else
                {
                    pixel.CopyTo(row[(4 * x)..]);
                    row[(4 * x) + 3] = 255;
                }
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, ImageCompressionPolicy.JpegOptions(Settings.JpegQuality), ct);
        return output.ToArray();
    }

    private void WritePassThrough(Entry entry, ReadOnlySpan<byte> file, in CmykJpegInfo jpeg, in CmykJpegDecision cmyk)
    {
        PassedThroughCount++;
        int[]? ranges = Settings.TransparentColor is { } key && !jpeg.IsCmyk ? ImageDictionaryPolicy.ColorKey(key, jpeg.ComponentCount) : null;
        var dictionary = new Dictionary(entry.Image.PixelSize.Width, entry.Image.PixelSize.Height, jpeg.ComponentCount, 8)
        {
            Jpeg = true,
            ColorKey = ranges,
            Interpolate = ImageDictionaryPolicy.Interpolate(entry.Interpolation, Settings.PdfAPart > 0),
            Space = jpeg.IsCmyk ? cmyk.ColorSpace : null,
            Inverted = jpeg.IsCmyk && cmyk.NeedsDecodeArray,
        };
        _ = _streams.Write(entry.Number, file, PdfStreamFilter.None, dictionary, WriteEntries);
    }

    private ReadOnlyMemory<byte> Read(BlobId id)
    {
        if (Settings.Files?.Invoke(id) is not { } source || source.Length > Array.MaxLength)
        {
            return default;
        }

        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            return memory;
        }

        byte[] bytes = new byte[source.Length];
        using Stream stream = source.OpenRead();
        stream.ReadExactly(bytes);
        return bytes;
    }

    private void Report(DiagnosticDescriptor descriptor, Entry entry)
    {
        DiagnosticsReporter? reporter = Settings.Diagnostics;
        if (reporter is null || !reporter.IsEnabled(descriptor))
        {
            return;
        }

        string image = entry.Number.ToString(CultureInfo.InvariantCulture);
        KeyValuePair<string, string>[] arguments = [new("image", image)];
        reporter.Report(descriptor, new DiagnosticLocation(PageIndex: entry.PageIndex), arguments, descriptor.Code + "|" + image);
    }

    // ISO 32000-2 Tables 87 and 145; no /Intent, /Alternates, /OPI or /Name (FR-PDF-157).
    private static void WriteEntries(PdfValueWriter values, Dictionary image)
    {
        values.WriteName("Type"u8);
        values.WriteName("XObject"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Image"u8);
        values.WriteName("Width"u8);
        values.WriteInteger(image.Width);
        values.WriteName("Height"u8);
        values.WriteInteger(image.Height);
        if (image.IsStencil)
        {
            // ISO 32000-1 section 8.9.6.2: with this decode array a sample of 1 is painted.
            values.WriteName("ImageMask"u8);
            values.WriteBoolean(true);
            values.WriteName("Decode"u8);
            values.BeginArray();
            values.WriteInteger(1);
            values.WriteInteger(0);
            values.EndArray();
        }
        else
        {
            WriteColorSpace(values, image);
        }

        values.WriteName("BitsPerComponent"u8);
        values.WriteInteger(image.Bits);
        if (image.Inverted)
        {
            CmykJpegPolicy.WriteDecodeArray(values);
        }

        if (image.ColorKey is { } ranges)
        {
            values.WriteName("Mask"u8);
            values.BeginArray();
            foreach (int value in ranges)
            {
                values.WriteInteger(value);
            }

            values.EndArray();
        }

        if (image.Mask != 0)
        {
            values.WriteName(image.IsStencilled ? "Mask"u8 : "SMask"u8);
            values.WriteReference(image.Mask);
        }

        if (image.Interpolate)
        {
            values.WriteName("Interpolate"u8);
            values.WriteBoolean(true);
        }

        values.WriteName("Filter"u8);
        if (image.Jpeg)
        {
            values.WriteName("DCTDecode"u8);
            return;
        }

        values.WriteName("FlateDecode"u8);
        values.WriteName("DecodeParms"u8);
        values.BeginDictionary();
        values.WriteName("Predictor"u8);
        values.WriteInteger(15);
        values.WriteName("Colors"u8);
        values.WriteInteger(image.Colors);
        values.WriteName("BitsPerComponent"u8);
        values.WriteInteger(image.Bits);
        values.WriteName("Columns"u8);
        values.WriteInteger(image.Width);
        values.EndDictionary();
    }

    private static void WriteColorSpace(PdfValueWriter values, Dictionary image)
    {
        values.WriteName("ColorSpace"u8);
        if (image.Space is { } space)
        {
            space.WriteValue(values);
        }
        else if (image.Palette is { } palette)
        {
            values.BeginArray();
            values.WriteName("Indexed"u8);
            values.WriteName("DeviceRGB"u8);
            values.WriteInteger((palette.Length / 3) - 1);
            values.WriteHexString(palette);
            values.EndArray();
        }
        else
        {
            values.WriteName(image.Colors switch { 1 => "DeviceGray"u8, 4 => "DeviceCMYK"u8, _ => "DeviceRGB"u8 });
        }
    }

    private readonly record struct Dictionary(int Width, int Height, int Colors, int Bits)
    {
        public bool Jpeg { get; init; }

        public byte[]? Palette { get; init; }

        public PdfColorSpace? Space { get; init; }

        public bool Inverted { get; init; }

        public int[]? ColorKey { get; init; }

        public int Mask { get; init; }

        // Whether the mask is a stencil (/Mask), not a soft mask.
        public bool IsStencilled { get; init; }

        // Whether the image is a stencil itself.
        public bool IsStencil { get; init; }

        public bool Interpolate { get; init; }
    }

    private sealed class Entry(ImageResource image, int number, ImageInterpolation interpolation, int pageIndex)
    {
        public ImageResource Image { get; } = image;

        public int Number { get; } = number;

        public ImageInterpolation Interpolation { get; } = interpolation;

        public int PageIndex { get; } = pageIndex;

        public (double Width, double Height) Needed { get; set; }
    }
}
