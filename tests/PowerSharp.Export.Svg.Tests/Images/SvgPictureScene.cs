// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Svg.Effects;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Images;

/// <summary>A page of 200 by 100 points with pictures from memory, and the document that it gives.</summary>
internal sealed class SvgPictureScene
{
    public static readonly RectangleF Whole = new(0f, 0f, 1f, 1f);

    private readonly Dictionary<BlobId, byte[]> _files = [];

    public DisplayListBuilder Builder { get; } = new(new SizeF(200f, 100f));

    public SvgProfile Profile { get; init; } = SvgProfile.Svg11;

    public SvgEffectsMode Effects { get; init; } = SvgEffectsMode.Filters;

    public float? Resolution { get; init; }

    public bool DeleteCroppedAreas { get; init; } = true;

    public float? MetafileDpi { get; init; }

    public bool Accessibility { get; init; }

    public bool SplitRectGradients { get; init; } = true;

    public long PixelLimit { get; init; } = 1_000_000;

    public SvgResourceWriter? Resources { get; init; }

    public SvgSharedImages? Shared { get; init; }

    public DiagnosticsReporter? Reporter { get; init; }

    public DisplayList? Page { get; private set; }

    public SvgImageWriter? Images { get; private set; }

    public SvgRasterIslandWriter? Islands { get; private set; }

    /// <summary>The pixels of the pictures of the document, in the order of their URIs.</summary>
    public List<byte[]> Written { get; } = [];

    /// <summary>A PNG file whose pixel (x, y) is (10x, 10y, 0), opaque.</summary>
    public ImageResource Png(int width, int height, RectangleF? crop = null)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                row[4 * x] = (byte)(10 * x);
                row[(4 * x) + 1] = (byte)(10 * y);
                row[(4 * x) + 3] = 255;
            }
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        return Add(file.ToArray(), Graphics.Images.ImageFormat.Png, width, height, crop);
    }

    public ImageResource Add(byte[] file, Graphics.Images.ImageFormat format, int width, int height, RectangleF? crop = null)
    {
        var id = BlobId.Compute(file);
        _files[id] = file;
        return ImageResource.CreateRaster(id, format, new Size2I(width, height), 96f, 96f, ImageColorSpace.Srgb, null, crop ?? Whole);
    }

    public byte[] File(ImageResource image)
    {
        return _files[image.Source];
    }

    public void Draw(ImageResource image, float x, float y, float width, float height, RectangleF? source = null, float opacity = 1f)
    {
        Builder.DrawImage(Builder.AddImage(image), new Matrix3x2(width, 0f, 0f, height, x, y), source ?? Whole, ImageInterpolation.Bilinear, opacity);
    }

    public static Path Rectangle(float x, float y, float width, float height)
    {
        return new PathBuilder().MoveTo(new Vector2(x, y)).LineTo(new Vector2(x + width, y)).LineTo(new Vector2(x + width, y + height)).LineTo(new Vector2(x, y + height)).Close().ToPath();
    }

    public static void Fill(DisplayListBuilder builder, float x, float y, float width, float height, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(x, y, width, height)), builder.AddPaint(new SolidPaint(color)));
    }

    /// <summary>The definitions and the body, without the root element; the picture data are <c>IMG1</c>, <c>IMG2</c>, ….</summary>
    public string Emit()
    {
        Page = Builder.Build();
        DisplayList page = Page;
        var definitions = new SvgDefinitions();
        var body = new SvgPageBuffer();
        using var materializer = new Materializer(_files);
        Images = new SvgImageWriter(
            definitions,
            Profile,
            new SvgImageEncoder(materializer, id => _files.TryGetValue(id, out byte[]? file) ? file : null, Resolution, 95),
            SvgImageUsage.Count(page, DeleteCroppedAreas, CancellationToken.None),
            DeleteCroppedAreas,
            Resources,
            Shared);
        Islands = new SvgRasterIslandWriter(new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = materializer }), Images, Profile, 72f, PixelLimit, null, Reporter);
        var services = new SvgPageServices { Images = Images, Islands = Islands, Effects = new SvgEffectRouter(Effects, Profile, Reporter), MetafileDpi = MetafileDpi };
        var shared = new SvgSharedContent(definitions);
        shared.CountPage(page);
        new SvgPageEmitter(body, definitions, Accessibility, profile: Profile, sharedContent: shared, splitRectGradients: SplitRectGradients, services: services).EmitPage(page);
        using var text = new StringWriter();
        using (var output = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = output.StartElement("svg").Attribute("xmlns:xlink", "x");
            definitions.WriteTo(output);
            body.ReplayTo(output);
            _ = output.EndElement();
            output.Finish();
        }

        string svg = text.ToString();
        svg = svg.Contains("</svg>", StringComparison.Ordinal) ? svg[(svg.IndexOf('>', StringComparison.Ordinal) + 1)..^"</svg>".Length] : string.Empty;
        return Regex.Replace(svg, "base64,([A-Za-z0-9+/=]+)", Take, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }

    /// <summary>Decodes a written picture to straight RGBA.</summary>
    public static byte[] Pixels(byte[] file, out int width, out int height)
    {
        using var decoded = RasterImage.Decode(file);
        using RasterImage rgba = PowerSharp.Imaging.Processing.PixelConverter.Convert(decoded, PixelFormat.Rgba32);
        (width, height) = (rgba.Width, rgba.Height);
        byte[] pixels = new byte[4 * width * height];
        for (int y = 0; y < height; y++)
        {
            rgba.GetRowSpan(y)[..(4 * width)].CopyTo(pixels.AsSpan(4 * width * y));
        }

        return pixels;
    }

    private string Take(Match match)
    {
        Written.Add(Convert.FromBase64String(match.Groups[1].Value));
        return "base64,IMG" + Written.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // Decodes and crops, at the full size.
    private sealed class Materializer(Dictionary<BlobId, byte[]> files) : IImageMaterializer, IDisposable
    {
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        public void Dispose()
        {
            _budget.Dispose();
        }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            byte[] pixels = Pixels(files[image.Source], out int width, out _);
            int left = (int)Math.Round(image.Crop.X * image.PixelSize.Width);
            int top = (int)Math.Round(image.Crop.Y * image.PixelSize.Height);
            var size = new Size2I((int)Math.Round(image.Crop.Width * image.PixelSize.Width), (int)Math.Round(image.Crop.Height * image.PixelSize.Height));
            RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(4 * size.Width * size.Height);
            for (int y = 0; y < size.Height; y++)
            {
                pixels.AsSpan(4 * ((width * (top + y)) + left), 4 * size.Width).CopyTo(buffer.Span[(4 * size.Width * y)..]);
            }

            return new MaterializedImage(buffer, size, 4 * size.Width);
        }
    }
}
