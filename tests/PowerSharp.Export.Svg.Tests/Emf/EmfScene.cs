// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Export.Svg.Tests.Effects;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;
using VectorImage = PowerSharp.Imaging.VectorImage;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>A page whose metafile is written, read back by the reader of the library and compared with the page.</summary>
internal sealed class EmfScene : IDisposable
{
    public static readonly RectangleF Whole = new(0f, 0f, 1f, 1f);

    private DisplayList? _page;

    public EmfScene(float width = 200f, float height = 120f, bool white = true)
    {
        Builder = new DisplayListBuilder(new SizeF(width, height), default, white ? new ColorF(1f, 1f, 1f, 1f) : null);
    }

    public DisplayListBuilder Builder { get; }

    public BlobStore Blobs { get; } = new();

    public EmfExportOptions Options { get; init; } = EmfExportOptions.Default;

    public DisplayList Page => _page ??= Builder.Build();

    public EmfExportResult? Result { get; private set; }

    public static ColorF Color(uint rgb, float alpha = 1f)
    {
        return new ColorF(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
    }

    public static GradientStops Stops(params (float Offset, uint Rgb)[] stops)
    {
        return GradientStops.Create([.. stops.Select(s => new GradientStop(s.Offset, Color(s.Rgb)))]);
    }

    public static Path Rectangle(float x, float y, float width, float height)
    {
        return new PathBuilder().MoveTo(new Vector2(x, y)).LineTo(new Vector2(x + width, y)).LineTo(new Vector2(x + width, y + height)).LineTo(new Vector2(x, y + height)).Close().ToPath();
    }

    public static Path Ellipse(float x, float y, float width, float height)
    {
        var center = new Vector2(x + (width / 2f), y + (height / 2f));
        var radii = new Vector2(width / 2f, height / 2f);
        return new PathBuilder().MoveTo(center + new Vector2(radii.X, 0f)).ArcTo(center, radii, 0f, 0f, MathF.Tau).Close().ToPath();
    }

    public void Fill(Path path, uint rgb, float alpha = 1f, FillRule rule = FillRule.NonZero)
    {
        Fill(path, new SolidPaint(Color(rgb, alpha)), rule);
    }

    public void Fill(Path path, Paint paint, FillRule rule = FillRule.NonZero)
    {
        Builder.FillPath(Builder.AddPath(path), Builder.AddPaint(paint), rule);
    }

    public void Stroke(Path path, StrokeStyle style, uint rgb, float alpha = 1f)
    {
        Stroke(path, style, new SolidPaint(Color(rgb, alpha)));
    }

    public void Stroke(Path path, StrokeStyle style, Paint paint)
    {
        Builder.StrokePath(Builder.AddPath(path), Builder.AddStroke(style), Builder.AddPaint(paint));
    }

    /// <summary>Stores a picture whose pixel (x, y) the function gives as RGBA.</summary>
    public ImageResource Image(int width, int height, Func<int, int, uint> rgba, RectangleF? crop = null)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(row[(4 * x)..], rgba(x, y));
            }
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        BlobId id = Blobs.Add(file.ToArray());
        return ImageResource.CreateRaster(id, Graphics.Images.ImageFormat.Png, new Size2I(width, height), 96f, 96f, ImageColorSpace.Srgb, null, crop ?? Whole);
    }

    /// <summary>A picture with a gradient, a dark frame of two pixels and a circle, which shows turns and mirrors.</summary>
    public ImageResource Photo(int width = 80, int height = 60, bool transparent = false, RectangleF? crop = null)
    {
        return Image(
            width,
            height,
            (x, y) =>
            {
                bool frame = x < 2 || y < 2 || x >= width - 2 || y >= height - 2;
                double dx = x - (width * 0.3), dy = y - (height * 0.35);
                bool circle = (dx * dx) + (dy * dy) < height * height / 25.0;
                uint alpha = transparent ? (uint)(255 * x / (width - 1)) : 255u;
                uint rgb = frame ? 0x203040u : circle ? 0xFFD020u : ((uint)(255 * x / (width - 1)) << 16) | ((uint)(200 * y / (height - 1)) << 8) | 0x60u;
                return (rgb << 8) | alpha;
            },
            crop);
    }

    public EmfFile Write(EmfMode mode = EmfMode.Dual)
    {
        using var output = new MemoryStream();
        Result = EmfDocumentWriter.WriteList(Page, output, Options with { Mode = mode }, CancellationToken.None, Blobs);
        return new EmfFile(output.ToArray());
    }

    /// <summary>The similarity (SSIM) of the picture of the file with that of the page, at 192 pixels per inch, by the records that the player is told to use.</summary>
    public double Compare(EmfFile file, bool gdi, string? name = null)
    {
        return Compare(Page, file.Bytes, gdi, new ImageMaterializer(new ImageMaterializerOptions { Blobs = Blobs }), name: name);
    }

    public static double Compare(DisplayList page, byte[] file, bool gdi, IImageMaterializer? images, IFontProvider? fonts = null, float dpi = 192f, string? name = null)
    {
        var size = new PixelSize((int)MathF.Round(page.PageSize.Width * dpi / 72f), (int)MathF.Round(page.PageSize.Height * dpi / 72f));
        using var read = new BlobStore();
        double[] expected = Draw(page, size, images);
        double[] actual = Draw(Read(file, gdi, read, fonts).Content, size, new ImageMaterializer(new ImageMaterializerOptions { Blobs = read }));
        Save(name, file, gdi, expected, actual, size);
        return SvgEffectTuningTests.Ssim(expected, actual, size.Width);
    }

    public static VectorImage Read(byte[] file, bool gdi, BlobStore blobs, IFontProvider? fonts = null)
    {
        return MetafileInterpreter.Interpret(
            file, new MetafileOptions { Blobs = blobs, Fonts = fonts, Preference = gdi ? MetafileRecordPreference.Emf : default });
    }

    public void Dispose()
    {
        Blobs.Dispose();
    }

    // The brightness on the color of the page, which the backend leaves out of its pixels, or on white.
    private static double[] Draw(DisplayList page, PixelSize size, IImageMaterializer? images)
    {
        using RasterImage image = new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = images }).Rasterize(page, size, CancellationToken.None);
        using RasterImage rgba = Imaging.Processing.PixelConverter.Convert(image, PixelFormat.Rgba32Premultiplied);
        ColorF paper = page.Background ?? new ColorF(1f, 1f, 1f, 1f);
        double under = (255 * paper.A * ((0.299 * paper.R) + (0.587 * paper.G) + (0.114 * paper.B))) + (255 * (1 - paper.A));
        double[] result = new double[size.Width * size.Height];
        for (int y = 0; y < size.Height; y++)
        {
            ReadOnlySpan<byte> row = rgba.GetRowSpan(y);
            for (int x = 0; x < size.Width; x++)
            {
                result[(y * size.Width) + x] = (0.299 * row[4 * x]) + (0.587 * row[(4 * x) + 1]) + (0.114 * row[(4 * x) + 2]) + (under * (255 - row[(4 * x) + 3]) / 255);
            }
        }

        return result;
    }

    // For looking at a scene: with POWERSHARP_EMF_OUT set to a folder, the file and both pictures are saved there.
    private static void Save(string? scene, byte[] file, bool gdi, double[] expected, double[] actual, PixelSize size)
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_EMF_OUT") is not { Length: > 0 } folder)
        {
            return;
        }

        string name = System.IO.Path.Combine(folder, scene ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))[..8]) + (gdi ? "-gdi" : "-plus");
        File.WriteAllBytes(name + ".emf", file);
        using var both = RasterImage.Create(size.Width, 2 * size.Height, PixelFormat.Rgba32);
        for (int y = 0; y < 2 * size.Height; y++)
        {
            double[] source = y < size.Height ? expected : actual;
            Span<byte> row = both.GetRowSpan(y);
            for (int x = 0; x < size.Width; x++)
            {
                byte value = (byte)Math.Clamp(source[((y % size.Height) * size.Width) + x], 0, 255);
                (row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]) = (value, value, value, 255);
            }
        }

        using FileStream output = File.Create(name + ".png");
        both.Encode(output, new PngEncoderOptions());
    }
}
