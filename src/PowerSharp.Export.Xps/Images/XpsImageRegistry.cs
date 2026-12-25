// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Xps.Images;

/// <summary>What the image part of a rendition is made from.</summary>
internal enum XpsRenditionKind
{
    /// <summary>A DrawImage or an image paint: the source when it may pass through, else its crop and effects applied.</summary>
    Picture,

    /// <summary>The tile of a pattern: the whole source, whose crop the brush applies.</summary>
    Tile,

    /// <summary>A raster island, encoded already.</summary>
    Island,
}

/// <summary>One image part of the package (FR-XPS-081).</summary>
internal sealed class XpsImageRendition
{
    public XpsImageRendition(XpsRenditionKind kind, ImageResource? image)
    {
        Kind = kind;
        Image = image;
    }

    public XpsRenditionKind Kind { get; }

    public ImageResource? Image { get; }

    /// <summary>The largest size in points at which the whole image is placed; zero when it is not known.</summary>
    public double PlacedWidth { get; set; }

    public double PlacedHeight { get; set; }

    public string PartName { get; set; } = string.Empty;

    public XpsImageFormat Format { get; set; }

    public double NaturalWidth { get; set; }

    public double NaturalHeight { get; set; }

    public byte[]? Encoded { get; set; }

    public PresentationImage? Source { get; set; }
}

/// <summary>
/// Interns the images of the document, one part per distinct rendition, and encodes them when every placement is known (spec 28 FR-XPS-081 to FR-XPS-084,
/// FR-XPS-087). JPEG sources pass through from the presentation; everything else is PNG, or JPEG when the source is JPEG and opaque.
/// </summary>
internal sealed class XpsImageRegistry(
    Presentation presentation,
    IImageMaterializer materializer,
    XpsImageOptions options,
    XpsPartNames names, IDiagnosticsSink? diagnostics = null,
    ResourceBudget? budget = null)
{
    private const double PointsPerInch = 72d;

    private readonly List<XpsImageRendition> _renditions = [];
    private readonly Dictionary<(XpsRenditionKind Kind, ImageResource Image), int> _byImage = [];
    private readonly Dictionary<string, int> _byPixels = new(StringComparer.Ordinal);

    public IReadOnlyList<XpsImageRendition> Renditions => _renditions;

    public int PassedThrough { get; private set; }

    public int Parts { get; private set; }

    public int Intern(XpsRenditionKind kind, ImageResource image)
    {
        if (!_byImage.TryGetValue((kind, image), out int index))
        {
            index = _renditions.Count;
            _renditions.Add(new XpsImageRendition(kind, image));
            _byImage.Add((kind, image), index);
        }

        return index;
    }

    /// <summary>Records that the whole image is placed at a size.</summary>
    public void Place(int index, double width, double height)
    {
        XpsImageRendition rendition = _renditions[index];
        rendition.PlacedWidth = Math.Max(rendition.PlacedWidth, width);
        rendition.PlacedHeight = Math.Max(rendition.PlacedHeight, height);
    }

    /// <summary>Interns the pixels of a raster island; equal pixels share one part (FR-XPS-056).</summary>
    public int InternIsland(MaterializedImage pixels)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(pixels.Pixels);
        string key = string.Create(CultureInfo.InvariantCulture, $"{pixels.Size.Width}x{pixels.Size.Height}:{Convert.ToHexString(hash.GetHashAndReset())}");
        if (!_byPixels.TryGetValue(key, out int index))
        {
            var rendition = new XpsImageRendition(XpsRenditionKind.Island, image: null);
            (rendition.Encoded, rendition.Format) = EncodeIsland(pixels);
            rendition.NaturalWidth = pixels.Size.Width;
            rendition.NaturalHeight = pixels.Size.Height;
            index = _renditions.Count;
            _renditions.Add(rendition);
            _byPixels.Add(key, index);
        }

        return index;
    }

    /// <summary>Encodes every rendition and names its part; the natural size of each is known afterwards.</summary>
    public void Resolve(CancellationToken ct)
    {
        foreach (XpsImageRendition rendition in _renditions)
        {
            ct.ThrowIfCancellationRequested();
            if (rendition.Image is { } image)
            {
                Encode(image, rendition, ct);
            }

            byte[] digest;
            if (rendition.Encoded is { } encoded)
            {
                digest = SHA256.HashData(encoded);
            }
            else
            {
                using Stream stream = rendition.Source!.OpenRead();
                digest = SHA256.HashData(stream);
            }

            rendition.PartName = names.Image(digest, rendition.Format);
        }
    }

    /// <summary>Writes the image parts, each once.</summary>
    public void WriteParts(XpsPackageWriter package, CancellationToken ct)
    {
        WriteParts(
            (name, format, write) =>
            {
                using Stream part = package.BeginImage(name, format);
                write(part);
            },
            ct);
    }

    /// <summary>Writes the images, each once.</summary>
    /// <param name="writePart">Takes the name of a part, its format and what writes its bytes.</param>
    /// <param name="ct">Cancels the work.</param>
    public void WriteParts(Action<string, XpsImageFormat, Action<Stream>> writePart, CancellationToken ct)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (XpsImageRendition rendition in _renditions)
        {
            ct.ThrowIfCancellationRequested();
            if (!written.Add(rendition.PartName))
            {
                continue;
            }

            if (rendition.Encoded is { } encoded)
            {
                writePart(rendition.PartName, rendition.Format, part => part.Write(encoded));
                rendition.Encoded = null;
            }
            else
            {
                using Stream stream = rendition.Source!.OpenRead();
                writePart(rendition.PartName, rendition.Format, stream.CopyTo);
                PassedThrough++;
            }

            Parts++;
        }
    }

    private void Encode(ImageResource image, XpsImageRendition rendition, CancellationToken ct)
    {
        int width = Math.Max(1, image.PixelSize.Width);
        int height = Math.Max(1, image.PixelSize.Height);
        double dpiX = image.DpiX > 0f ? image.DpiX : 96d;
        double dpiY = image.DpiY > 0f ? image.DpiY : 96d;
        bool tile = rendition.Kind == XpsRenditionKind.Tile;
        double scale = tile ? 1d : Reduction(rendition, width * (double)image.Crop.Width, height * (double)image.Crop.Height);
        PresentationImage? source = presentation.Images.Find(image.Source);
        bool jpeg = image.Format == PowerSharp.Graphics.Images.ImageFormat.Jpeg;
        bool native = jpeg
            ? options.PassThroughJpeg && image.ColorSpace is not (ImageColorSpace.Cmyk or ImageColorSpace.Lab)
            : tile && image.Format == PowerSharp.Graphics.Images.ImageFormat.Png;
        if (source is not null && native && scale >= 1d && (tile || image.IsPassThroughEligible))
        {
            rendition.Source = source;
            rendition.Format = jpeg ? XpsImageFormat.Jpeg : XpsImageFormat.Png;
            rendition.NaturalWidth = width * 96d / dpiX;
            rendition.NaturalHeight = height * 96d / dpiY;
            return;
        }

        if (tile && source is not null && TryDecode(source, ct) is { } decoded)
        {
            // The brush applies the crop, so the whole source is encoded.
            using RasterImage whole = decoded;
            (rendition.Encoded, rendition.Format) = Encode(whole, jpeg: false);
            rendition.NaturalWidth = whole.Width;
            rendition.NaturalHeight = whole.Height;
            return;
        }

        var target = new Size2I(
            Math.Max(1, (int)Math.Ceiling(width * (double)Math.Abs(image.Crop.Width))),
            Math.Max(1, (int)Math.Ceiling(height * (double)Math.Abs(image.Crop.Height))));
        using MaterializedImage pixels = Materialize(image, target, ct);
        using RasterImage raster = ToRaster(pixels);
        if (scale < 1d)
        {
            int reducedWidth = Math.Max(1, (int)Math.Round(pixels.Size.Width * scale));
            int reducedHeight = Math.Max(1, (int)Math.Round(pixels.Size.Height * scale));
            using RasterImage reduced = Resampler.Resample(raster, reducedWidth, reducedHeight);
            (rendition.Encoded, rendition.Format) = Encode(reduced, jpeg);
            rendition.NaturalWidth = reducedWidth;
            rendition.NaturalHeight = reducedHeight;
            return;
        }

        (rendition.Encoded, rendition.Format) = Encode(raster, jpeg);
        rendition.NaturalWidth = pixels.Size.Width;
        rendition.NaturalHeight = pixels.Size.Height;
    }

    private static RasterImage? TryDecode(PresentationImage source, CancellationToken ct)
    {
        try
        {
            return RasterImage.Decode(source.ReadAllBytes().Span, options: null, ct);
        }
        catch (ImageDecodeException)
        {
            return null;
        }
    }

    // The materializer of scene construction throws for a picture that it cannot decode or whose bytes are not there; the part of such a picture is the
    // placeholder that every backend draws for it (spec 14 FR-IMG-635), which the materializer of an empty store makes and reports.
    private MaterializedImage Materialize(ImageResource image, Size2I target, CancellationToken ct)
    {
        try
        {
            return materializer.Materialize(image, target, ct);
        }
        catch (Exception exception) when (exception is ImageDecodeException or KeyNotFoundException)
        {
            using var none = new BlobStore();
            return new ImageMaterializer(new ImageMaterializerOptions { Blobs = none, Diagnostics = diagnostics }).Materialize(image, target, ct);
        }
    }

    // FR-PDF-149: 1 unless the effective resolution at the largest placed size exceeds 1.1 times the limit on an axis.
    private double Reduction(XpsImageRendition rendition, double pixelsAcross, double pixelsDown)
    {
        if (options.SufficientResolution is not { } limit || !(rendition.PlacedWidth > 0d && rendition.PlacedHeight > 0d))
        {
            return 1d;
        }

        double across = pixelsAcross / (rendition.PlacedWidth / PointsPerInch);
        double down = pixelsDown / (rendition.PlacedHeight / PointsPerInch);
        return across > 1.1 * limit || down > 1.1 * limit ? Math.Min(1d, Math.Max(limit / across, limit / down)) : 1d;
    }

    private static RasterImage ToRaster(MaterializedImage pixels)
    {
        var raster = RasterImage.Create(pixels.Size.Width, pixels.Size.Height, PixelFormat.Rgba32Premultiplied);
        ReadOnlySpan<byte> data = pixels.Pixels;
        for (int y = 0; y < pixels.Size.Height; y++)
        {
            data.Slice(y * pixels.Stride, pixels.Size.Width * 4).CopyTo(raster.GetRowSpan(y));
        }

        return raster;
    }

    // An island may be as large as the limits allow, so it is converted without a copy in between, and on the budget of the export.
    private (byte[] Bytes, XpsImageFormat Format) EncodeIsland(MaterializedImage pixels)
    {
        (int width, int height) = (pixels.Size.Width, pixels.Size.Height);
        ReadOnlySpan<byte> source = pixels.Pixels;
        bool opaque = true;
        for (int y = 0; y < height && opaque; y++)
        {
            opaque = IsOpaque(source.Slice(y * pixels.Stride, 4 * width));
        }

        PixelFormat format = opaque ? PixelFormat.Rgb24 : PixelFormat.Rgba32;
        using var straight = RasterImage.Create(width, height, format, dpiX: 0, dpiY: 0, budget);
        for (int y = 0; y < height; y++)
        {
            PixelConverter.ConvertRow(source.Slice(y * pixels.Stride, 4 * width), PixelFormat.Rgba32Premultiplied, straight.GetRowSpan(y), format, width);
        }

        return Encode(straight, jpeg: false);
    }

    private static bool IsOpaque(ReadOnlySpan<byte> row)
    {
        for (int x = 3; x < row.Length; x += 4)
        {
            if (row[x] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }

    // Straight-alpha or opaque samples of an 8-bit image, encoded as PNG with a pHYs of 96 DPI (FR-XPS-083) or as JPEG.
    private (byte[] Bytes, XpsImageFormat Format) Encode(RasterImage image, bool jpeg)
    {
        bool premultiplied = image.PixelFormat == PixelFormat.Rgba32Premultiplied;
        bool opaque = true;
        if (premultiplied)
        {
            for (int y = 0; y < image.Height && opaque; y++)
            {
                Span<byte> row = image.GetRowSpan(y);
                for (int x = 0; x < image.Width; x++)
                {
                    if (row[(x * 4) + 3] != 255)
                    {
                        opaque = false;
                        break;
                    }
                }
            }
        }

        var output = new MemoryStream();
        RasterImage? converted = null;
        try
        {
            if (premultiplied)
            {
                int step = opaque ? 3 : 4;
                converted = RasterImage.Create(image.Width, image.Height, opaque ? PixelFormat.Rgb24 : PixelFormat.Rgba32);
                for (int y = 0; y < image.Height; y++)
                {
                    Span<byte> from = image.GetRowSpan(y);
                    Span<byte> to = converted.GetRowSpan(y);
                    for (int x = 0; x < image.Width; x++)
                    {
                        int alpha = from[(x * 4) + 3];
                        for (int c = 0; c < 3; c++)
                        {
                            int value = from[(x * 4) + c];
                            to[(x * step) + c] = (byte)(alpha is 0 or 255 ? value : Math.Min(255, ((value * 255) + (alpha / 2)) / alpha));
                        }

                        if (!opaque)
                        {
                            to[(x * 4) + 3] = (byte)alpha;
                        }
                    }
                }
            }

            RasterImage encoded = converted ?? image;
            if (jpeg && opaque)
            {
                encoded.Encode(output, new JpegEncoderOptions(Quality: options.JpegQuality, Dpi: 96d));
                return (output.ToArray(), XpsImageFormat.Jpeg);
            }

            encoded.Encode(output, new PngEncoderOptions(Dpi: 96d));
            return (output.ToArray(), XpsImageFormat.Png);
        }
        finally
        {
            converted?.Dispose();
        }
    }
}
