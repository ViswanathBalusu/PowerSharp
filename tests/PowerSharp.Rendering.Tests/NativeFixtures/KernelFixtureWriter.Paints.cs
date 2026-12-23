// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>
/// Paints (S26.07); <c>lut.rs</c>, <c>linear_radial.rs</c>, <c>rect.rs</c>, <c>shape.rs</c>, <c>pattern.rs</c> and <c>image_paint.rs</c> in
/// <c>native/crates/ps-paint/tests</c> read the inputs from the files.
/// </content>
internal static partial class KernelFixtureWriter
{
    private const int PaintSide = 64;

    private const int GradientSide = 100;

    // The three colors of a stop have the values of its index and its quarter, so a pixel tells the entry of the table and with it t.
    private static readonly GradientStops s_ruler = Ruler();

    /// <summary><c>gradient-lut.txt</c>.</summary>
    public static string GradientTables()
    {
        var text = new StringBuilder(128 * 1024);
        var sequence = new Sequence(61);
        for (int i = 0; i < 100; i++)
        {
            GradientStops stops = i switch
            {
                0 => GradientStops.Solid(new ColorF(0.2f, 0.4f, 0.6f, 0.5f)),
                1 => s_ruler,
                2 => GradientStops.Create([new GradientStop(0.25f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(0.25f, new ColorF(0f, 1f, 0f, 0f)), new GradientStop(0.25f, new ColorF(0f, 0f, 1f, 1f))]),
                _ => RandomStops(sequence),
            };
            foreach (GradientSpace space in Enum.GetValues<GradientSpace>())
            {
                foreach (AlphaInterpolation alpha in Enum.GetValues<AlphaInterpolation>())
                {
                    ReadOnlySpan<byte> entries = GradientLut.Create(stops, space, alpha).Entries;
                    text.Append(CultureInfo.InvariantCulture, $"lut.{i} {space} {alpha} {Describe(stops)} => {Convert.ToHexStringLower(entries[..4])} {Convert.ToHexStringLower(entries[^4..])} {SumPixels(FnvOffset, entries):x16}\n");
                }
            }
        }

        return text.ToString();
    }

    /// <summary><c>gradient-t.txt</c>.</summary>
    public static string Gradients()
    {
        var text = new StringBuilder(128 * 1024);
        int index = 0;
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Where(static scene => scene.Category == "paint"))
        {
            var toPixels = Matrix3x2.CreateScale(GradientSide / info.PageWidth, GradientSide / info.PageHeight);
            foreach (Paint paint in ConformanceScenes.Load(info.Name).List.Resources.Paints.AsSpan())
            {
                Append(paint, toPixels);
            }
        }

        // The focus on each edge and corner of the bounds, over all of them and beyond, and bounds without an area.
        var bounds = new RectangleF(10, 20, 60, 50);
        foreach (RectangleF focus in new RectangleF[]
        {
            new(10, 40, 0, 0), new(70, 40, 0, 0), new(40, 20, 0, 0), new(40, 70, 0, 0), new(10, 20, 0, 0), new(70, 70, 0, 0),
            new(10, 20, 0, 50), new(10, 70, 60, 0), new(40, 45, 0, 0), new(10, 20, 60, 50), new(0, 10, 90, 80), new(25, 30, 20, 10),
        })
        {
            Append(new RectGradientPaint(focus, bounds, s_ruler), Matrix3x2.Identity);
            Append(new RectGradientPaint(focus, bounds, s_ruler, transform: Matrix3x2.CreateRotation(0.4f, new Vector2(50, 50))), Matrix3x2.CreateScale(1.1f, 0.9f));
        }

        Append(new RectGradientPaint(new RectangleF(50, 50, 0, 0), new RectangleF(50, 50, 0, 0), s_ruler), Matrix3x2.Identity);
        AppendShapes(text);
        return text.ToString();

        void Append(Paint paint, Matrix3x2 current)
        {
            GradientStops stops;
            string modes;
            string shape;
            Paint ruled;
            Matrix3x2 own;
            switch (paint)
            {
                case LinearGradientPaint p:
                    (stops, own, modes) = (p.Stops, p.Transform, $"{p.Extend} {p.Space} {p.AlphaInterpolation}");
                    shape = "linear " + Hex([p.Start.X, p.Start.Y, p.End.X, p.End.Y]);
                    ruled = new LinearGradientPaint(p.Start, p.End, s_ruler, p.Extend, transform: p.Transform);
                    break;
                case RadialGradientPaint p:
                    (stops, own, modes) = (p.Stops, p.Transform, $"{p.Extend} {p.Space} {p.AlphaInterpolation}");
                    shape = "radial " + Hex([p.FocalCenter.X, p.FocalCenter.Y, p.FocalRadius, p.Center.X, p.Center.Y, p.Radius]);
                    ruled = new RadialGradientPaint(p.FocalCenter, p.FocalRadius, p.Center, p.Radius, s_ruler, p.Extend, transform: p.Transform);
                    break;
                case RectGradientPaint p:
                    (stops, own, modes) = (p.Stops, p.Transform, $"{ExtendMode.Pad} {p.Space} {p.AlphaInterpolation}");
                    shape = "rect " + Hex(p.Focus) + " " + Hex(p.Bounds);
                    ruled = new RectGradientPaint(p.Focus, p.Bounds, s_ruler, transform: p.Transform);
                    break;
                default:
                    return;
            }

            text.Append(CultureInfo.InvariantCulture, $"gradient.{index++} {modes} {Describe(stops)} {Hex(own)} {Hex(current)} {shape} => {Shaded(ruled)} {Shaded(paint)}\n");

            string Shaded(Paint of)
            {
                return ShaderFactory.TryCreate(of, current, out SpanSource source) ? Shade(source, GradientSide) : "none";
            }
        }
    }

    /// <summary><c>pattern.txt</c>.</summary>
    public static string Patterns()
    {
        var text = new StringBuilder(64 * 1024);
        int index = 0;
        foreach (float scale in new[] { 0.5f, 0.75f, 1f, 1.25f, 1.7f, 2f, 4f })
        {
            foreach (Matrix3x2 turn in new[]
            {
                Matrix3x2.Identity, Matrix3x2.CreateTranslation(3.3f, -7.7f), Matrix3x2.CreateScale(-1f, 1f), Matrix3x2.CreateScale(1.03f, -0.97f), Matrix3x2.CreateRotation(0.5f),
                new Matrix3x2(1f, 0.2f, -0.6f, 1f, 5f, 9f),
            })
            {
                var size = new Size2I(9 + (index % 4), 7);
                Matrix3x2 current = Matrix3x2.CreateScale(scale) * turn;
                // The first size is that of the image at a scale of 1.
                RectangleF rect = index % 2 == 0 ? new RectangleF(0, 0, size.Width, size.Height) : new RectangleF(1.5f, -2.25f, 11.3f, 6.4f);
                Matrix3x2 own = index % 3 == 0 ? Matrix3x2.CreateTranslation(2.5f, 1.25f) : Matrix3x2.Identity;
                string pixels = WithPaint(size, ImageInterpolation.Bilinear, image => PatternPaint.FromImage(image, rect, own), current, box: null);
                text.Append(CultureInfo.InvariantCulture, $"pattern.{index++} {size.Width} {size.Height} {Hex(own)} {Hex(current)} {Hex(rect)} => {pixels}\n");
            }
        }

        return text.ToString();
    }

    /// <summary><c>image-paint.txt</c>.</summary>
    public static string ImagePaints()
    {
        var text = new StringBuilder(64 * 1024);
        int index = 0;
        foreach (ImageTileMode mode in Enum.GetValues<ImageTileMode>())
        {
            foreach (float scale in new[] { 0.4f, 1f, 2.7f })
            {
                foreach (ImageInterpolation interpolation in new[] { ImageInterpolation.Bilinear, ImageInterpolation.Nearest, ImageInterpolation.Bicubic })
                {
                    var size = new Size2I(11, 6 + (index % 3));
                    var alignment = (ImageAlignment)(index % 9);
                    var box = new RectangleF(4.5f, 3f, 48f, 55.25f);
                    Matrix3x2 current = index % 2 == 0 ? Matrix3x2.Identity : Matrix3x2.CreateRotation(-0.3f, new Vector2(20f, 30f));
                    Matrix3x2 own = index % 5 == 0 ? Matrix3x2.CreateSkew(0.2f, 0f) : Matrix3x2.CreateTranslation(0.5f, 0.25f);
                    string pixels = WithPaint(size, interpolation, image => new ImagePaint(image, mode, alignment, scale, scale * 1.1f, own), current, box);
                    text.Append(CultureInfo.InvariantCulture, $"image.{index++} {mode} {(int)alignment} {interpolation} {size.Width} {size.Height} {Hex(own)} {Hex(current)} {Hex(box)} {Hex([scale, scale * 1.1f])} => {pixels}\n");
                }
            }
        }

        return text.ToString();
    }

    private static void AppendShapes(StringBuilder text)
    {
        Path[] paths =
        [
            Polygon(8, 8, 56, 8, 56, 56, 8, 56),
            Polygon(2, 2, 60, 2, 60, 22, 22, 22, 22, 60, 2, 60),
            Polygon(32, 3, 49, 58, 4, 24, 60, 24, 15, 58),
            new PathBuilder().MoveTo(new Vector2(5, 30)).CubicTo(new Vector2(5, -5), new Vector2(60, -5), new Vector2(60, 30)).QuadTo(new Vector2(40, 70), new Vector2(5, 30)).Close().ToPath(),
            Polygon(-300, -200, 400, -250, 350, 500),
            Polygon(20, 20, 20.2f, 20, 20.2f, 20.2f),
        ];
        RectangleF[] focuses = [new(30, 14, 0, 0), new(12, 10, 20, 8), new(5, 5, 50, 50)];
        Matrix3x2[] transforms = [Matrix3x2.Identity, Matrix3x2.CreateRotation(0.35f, new Vector2(32, 32)) * Matrix3x2.CreateScale(0.9f, 0.7f)];
        int index = 0;
        foreach (Path path in paths)
        {
            foreach (RectangleF focus in focuses)
            {
                foreach (Matrix3x2 transform in transforms)
                {
                    var builder = new DisplayListBuilder(new SizeF(PaintSide, PaintSide));
                    var paint = new ShapeGradientPaint(builder.AddPath(path), focus, s_ruler);
                    builder.FillPath(new PathId(0), builder.AddPaint(paint));
                    text.Append(CultureInfo.InvariantCulture, $"shape.{index++} {Hex(transform)} {Hex(focus)} {Describe(path)} => {OnPage(builder.Build(), paint, transform, null, null, null)}\n");
                }
            }
        }
    }

    private static string WithPaint(Size2I size, ImageInterpolation interpolation, Func<ImageId, Paint> create, Matrix3x2 current, RectangleF? box)
    {
        var builder = new DisplayListBuilder(new SizeF(PaintSide, PaintSide));
        Paint paint = create(builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("texture"u8), ImageFormat.Png, size, 96, 96)));
        builder.FillPath(builder.AddPath(Polygon(0, 0, 1, 0, 1, 1)), builder.AddPaint(paint));
        using var materializer = new TextureMaterializer(size);
        return OnPage(builder.Build(), paint, current, box, materializer, interpolation);
    }

    private static string OnPage(DisplayList page, Paint paint, Matrix3x2 current, RectangleF? box, IImageMaterializer? materializer, ImageInterpolation? interpolation)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(PaintSide, PaintSide);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, interpolationOverride: interpolation) { ImageMaterializer = materializer };
        context.BeginPage(page);
        try
        {
            return ShaderFactory.TryCreate(context, paint, current, out SpanSource source, box: box) ? Shade(source, PaintSide) : "none";
        }
        finally
        {
            context.EndPage();
        }
    }

    private static string Shade(SpanSource source, int side)
    {
        if (source.Shader is not { } shader)
        {
            return "solid:" + Convert.ToHexStringLower([source.Red, source.Green, source.Blue, source.Alpha]);
        }

        ulong sum = FnvOffset;
        byte[] row = new byte[side * 4];
        for (int y = 0; y < side; y++)
        {
            shader.Shade(0, y, row);
            sum = SumPixels(sum, row);
        }

        return sum.ToString("x16", CultureInfo.InvariantCulture);
    }

    // The four bytes of a pixel, the first the lowest, are one value.
    private static ulong SumPixels(ulong sum, ReadOnlySpan<byte> pixels)
    {
        foreach (uint pixel in MemoryMarshal.Cast<byte, uint>(pixels))
        {
            sum = Fnv(sum, (ulong)pixel);
        }

        return sum;
    }

    private static string Hex(RectangleF rect)
    {
        return Hex([rect.X, rect.Y, rect.Width, rect.Height]);
    }

    // The offset and the color of each stop, separated by commas.
    private static string Describe(GradientStops stops)
    {
        var numbers = new List<float>();
        foreach (GradientStop stop in stops.AsSpan())
        {
            numbers.AddRange([stop.Offset, stop.Color.R, stop.Color.G, stop.Color.B, stop.Color.A]);
        }

        return Hex([.. numbers]).Replace(' ', ',');
    }

    private static GradientStops Ruler()
    {
        var stops = new GradientStop[8];
        for (int i = 0; i < stops.Length; i++)
        {
            int quarter = i / 2;
            stops[i] = new GradientStop((quarter + (i % 2)) / 4f, new ColorF(i % 2, quarter / 3f, 1f, 1f));
        }

        return GradientStops.Create(stops);
    }

    private static GradientStops RandomStops(Sequence r)
    {
        var stops = new GradientStop[1 + (int)r.Below(8)];
        float offset = 0f;
        for (int i = 0; i < stops.Length; i++)
        {
            // Every third stop is at the offset of the one before it.
            offset = r.Below(3) == 0 ? offset : (float)r.Between(offset, 1);
            float alpha = r.Below(3) == 0 ? 1f : r.Below(4) == 0 ? 0f : (float)r.Between(0, 1);
            stops[i] = new GradientStop(offset, new ColorF((float)r.Between(0, 1), (float)r.Between(0, 1), (float)r.Between(0, 1), alpha));
        }

        return GradientStops.Create(stops);
    }

    // Premultiplied pixels made of the column and the row by integer arithmetic, which the Rust tests repeat.
    private static void Texture(Span<byte> pixels, int width)
    {
        for (int i = 0; i < pixels.Length / 4; i++)
        {
            (int x, int y) = (i % width, i / width);
            int alpha = 255 - (((x * 37) + (y * 91)) % 160);
            pixels[4 * i] = (byte)(((x * 53) + (y * 29)) % (alpha + 1));
            pixels[(4 * i) + 1] = (byte)(((x * x * 11) + (y * 67)) % (alpha + 1));
            pixels[(4 * i) + 2] = (byte)(((x * y * 19) + 41) % (alpha + 1));
            pixels[(4 * i) + 3] = (byte)alpha;
        }
    }

    // The texture in the size of the image, whatever is asked for.
    private sealed class TextureMaterializer(Size2I size) : IImageMaterializer, IDisposable
    {
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(size.Width * size.Height * 4);
            Texture(buffer.Span[..(size.Width * size.Height * 4)], size.Width);
            return new MaterializedImage(buffer, size, size.Width * 4);
        }

        public void Dispose()
        {
            _budget.Dispose();
        }
    }
}
