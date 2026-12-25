// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Tests.Raster.Images;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <summary>
/// <c>layers.txt</c>, <c>softmask.txt</c> and <c>effects.txt</c>: small pages in the binary form of display lists and the checksums of their
/// managed pixels. <c>blend.txt</c> and <c>operators.txt</c>: pairs of pixels from <see cref="Pairs"/>, which the Rust tests make again.
/// </summary>
internal static partial class KernelFixtureWriter
{
    private const int LayerSide = 48;

    private const int PairsPerMode = 4096;

    private const int PairsPerBlock = 256;

    private const int PairColumns = 64;

    /// <summary>Which layers a page has.</summary>
    private enum LayerPages
    {
        Groups,
        Masks,
    }

    /// <summary><c>layers.txt</c>.</summary>
    public static string LayerPagesText()
    {
        var text = new StringBuilder();
        for (int i = 0; i < 32; i++)
        {
            var r = new Sequence((ulong)i + 2600);
            Append(text, $"layer.{i}", Page(builder =>
            {
                Content(r, builder, 0, LayerPages.Groups);
                Layer(r, builder, 1 + (i % 4), LayerPages.Groups);
                Layer(r, builder, i % 3, LayerPages.Groups);
            }));
        }

        // A layer whose bounds do not meet the page leaves it as it is, and what follows is in the state before it.
        RectangleF?[] hints = [new RectangleF(100, 0, 20, 20), new RectangleF(5, 5, 0, 20), new RectangleF(-30, -30, 30, 60)];
        for (int i = 0; i < hints.Length; i++)
        {
            Append(text, $"empty.{i}", Page(builder =>
            {
                builder.PushTransform(Matrix3x2.CreateRotation(0.1f));
                builder.PushLayer(new LayerParams(0.5f, isolated: i != 1, bounds: hints[i]));
                Fill(builder, new ColorF(1, 0, 0, 1), 0, 0, 48, 48);
                builder.PushLayer(new LayerParams(0.5f, BlendMode.Multiply));
                Fill(builder, new ColorF(1, 0, 0, 1), 0, 0, 48, 48);
                builder.PopLayer();
                builder.PopLayer();
                Fill(builder, new ColorF(0, 0.5f, 1, 0.75f), 10, 10, 20, 20);
                builder.PopTransform();
                Fill(builder, new ColorF(0, 1, 0, 0.5f), 20, 20, 20, 20);
            }));
        }

        return text.ToString();
    }

    /// <summary><c>softmask.txt</c>.</summary>
    public static string SoftMasks()
    {
        var text = new StringBuilder();
        for (int i = 0; i < 24; i++)
        {
            var r = new Sequence((ulong)i + 2700);
            Append(text, $"mask.{i}", Page(builder =>
            {
                Content(r, builder, 0, LayerPages.Groups);
                // The first four: each kind with and without what is optional.
                SoftMask mask = Mask(r, builder, i);
                RectangleF? bounds = i % 3 == 0 ? new RectangleF(4.5f, 6.25f, 33, 30) : null;
                EffectStack? effects = i % 8 == 7 ? EffectStack.Create(new BlurEffect(4, true)) : null;
                builder.PushTransform(Matrix3x2.CreateRotation(0.05f * (i % 5)));
                builder.PushLayer(new LayerParams((i % 4 + 1) / 4f, isolated: i % 2 == 0, mask: mask, effects: effects, bounds: bounds));
                Content(r, builder, 1, LayerPages.Masks);
                builder.PopLayer();
                builder.PopTransform();
            }));
        }

        return text.ToString();
    }

    /// <summary><c>effects.txt</c>.</summary>
    public static string EffectPages()
    {
        var text = new StringBuilder();
        float[] radii = [0.5f, 1.5f, 4f, 9f, 16.5f, 24f, 50f];
        for (int i = 0; i < radii.Length; i++)
        {
            float radius = radii[i];
            var red = new ColorF(0.9f, 0.1f, 0.2f, 0.8f);
            Append(text, $"blur.grow{i}", WithEffects(i, _ => [new BlurEffect(radius, true)]));
            Append(text, $"blur.keep{i}", WithEffects(i, _ => [new BlurEffect(radius, false)]));
            Append(text, $"blur.edge{i}", WithEffects(i, _ => [new SoftEdgeEffect(radius)]));
            Append(text, $"blur.glow{i}", WithEffects(i, _ => [new GlowEffect(red, radius)]));
            Append(text, $"stack.outer{i}", WithEffects(i, _ => [new OuterShadowEffect(red, radius, 3, 0.7f)]));
            Append(text, $"stack.inner{i}", WithEffects(i, _ => [new InnerShadowEffect(red, radius, 2.5f, 0.7f)]));
            Append(text, $"stack.mirror{i}", WithEffects(i, _ => [new ReflectionEffect(radius, 0.8f, 0f, 0f, 0.6f, 2, MathF.PI / 2, MathF.PI / 2, scaleY: -1f)]));
        }

        Effect[] extremes =
        [
            new OuterShadowEffect(new ColorF(0, 0, 0, 1), 0, 0, 0),
            new OuterShadowEffect(new ColorF(0, 0, 0, 0), 5, 5, 0),
            new OuterShadowEffect(new ColorF(0, 0, 1, 1), 2, 6, 2.5f, 1.5f, -0.4f, 0.9f, -0.3f, EffectAlignment.TopLeft),
            new OuterShadowEffect(new ColorF(0, 0, 1, 1), 2, 6, 2.5f, 0.001f, 1f),
            new OuterShadowEffect(new ColorF(0, 0, 1, 1), 2, 1000, 0),
            new InnerShadowEffect(new ColorF(0, 0, 0, 1), 0, 0, 0),
            new InnerShadowEffect(new ColorF(0, 0, 0, 1), 0, 200, 1),
            new InnerShadowEffect(new ColorF(1, 1, 0, 0.004f), 3, 2, 1),
            new ReflectionEffect(0, 1f, 1f, 0f, 1f, 0, 0, 0, alignment: EffectAlignment.Center),
            new ReflectionEffect(1, 1f, 0f, 0.5f, 0.5f, 1, 1, 4, 0.5f, -2f, 0.2f, 0.1f, EffectAlignment.TopRight),
            new ReflectionEffect(1, 0.2f, 1f, 1f, 0.25f, 30, 3, 1, -1f, 1f),
            new GlowEffect(new ColorF(1, 1, 1, 0), 6),
            new BlurEffect(0, true),
            new SoftEdgeEffect(0),
        ];
        for (int i = 0; i < extremes.Length; i++)
        {
            Append(text, $"stack.extreme{i}", WithEffects(i, _ => [extremes[i]]));
        }

        for (int i = 0; i < 16; i++)
        {
            Append(text, $"stack.overlay{i}", WithEffects(i, builder => [new FillOverlayEffect(builder.AddPaint(AnyPaint(new Sequence((ulong)i + 2900), builder)), (BlendMode)i)]));
        }

        for (int i = 0; i < 12; i++)
        {
            var r = new Sequence((ulong)i + 3000);
            Append(text, $"stack.full{i}", WithEffects(i, builder =>
            [
                new GlowEffect(Colour(r), Number(r, 0, 6)),
                new FillOverlayEffect(builder.AddPaint(AnyPaint(r, builder)), (BlendMode)r.Below(16)),
                new OuterShadowEffect(Colour(r), Number(r, 0, 8), Number(r, 0, 8), Number(r, 0, 6), Number(r, 0.5, 1.5), Number(r, 0.5, 1.5), Number(r, -0.3, 0.3), 0, (EffectAlignment)r.Below(9)),
                new SoftEdgeEffect(Number(r, 0, 5)),
                new BlurEffect(Number(r, 0, 3), i % 2 == 0),
                new InnerShadowEffect(Colour(r), Number(r, 0, 8), Number(r, 0, 8), Number(r, 0, 6)),
                new ReflectionEffect(Number(r, 0, 3), 0.9f, 0.1f, 0f, 1f, 1, Number(r, 0, 6), Number(r, 0, 6), scaleY: -1f, alignment: (EffectAlignment)r.Below(9)),
            ]));
        }

        return text.ToString();
    }

    /// <summary><c>blend.txt</c>.</summary>
    public static string Blends()
    {
        var text = new StringBuilder();
        for (int mode = 1; mode < 16; mode++)
        {
            var r = new Sequence((ulong)mode + 2500);
            byte[] results = new byte[PairsPerBlock * 4];
            for (int i = 0; i < PairsPerMode; i++)
            {
                (byte[] source, byte[] pixel, byte alpha) = Pair(r, isGroup: true);
                BlendCompositor.BlendPixel((BlendMode)mode, pixel, alpha, source[0], source[1], source[2], source[3]);
                pixel.CopyTo(results, i % PairsPerBlock * 4);
                if ((i + 1) % PairsPerBlock == 0)
                {
                    text.Append(CultureInfo.InvariantCulture, $"blend.{mode}.{i / PairsPerBlock} {mode} => {SumPixels(FnvOffset, results):x16}\n");
                }
            }
        }

        return text.ToString();
    }

    /// <summary><c>operators.txt</c>: every operator after every blend mode.</summary>
    public static string Operators()
    {
        var text = new StringBuilder();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        const int Rows = PairsPerMode / PairColumns;
        using Surface parent = pool.Rent(PairColumns, Rows);
        using Surface layer = pool.Rent(PairColumns, Rows);
        var context = new RenderContext(pool, parent, budget, RasterLimits.Default);
        foreach (CompositeOperator composite in Enum.GetValues<CompositeOperator>())
        {
            for (int mode = 0; mode < 16; mode++)
            {
                // SourceOver with a mode alone does not go through the operators.
                if (composite == CompositeOperator.SourceOver)
                {
                    continue;
                }

                var r = new Sequence((ulong)(((int)composite * 16) + mode) + 5000);
                for (int i = 0; i < PairsPerMode; i++)
                {
                    (byte[] source, byte[] pixel, _) = Pair(r, isGroup: false);
                    source.CopyTo(layer.GetRow(i / PairColumns)[(i % PairColumns * 4)..]);
                    pixel.CopyTo(parent.GetRow(i / PairColumns)[(i % PairColumns * 4)..]);
                }

                Assert.IsTrue(context.Clips.TryResolve(context, out ClipView clip));
                var content = new LayerContent(layer, new LayerRect(0, 0, PairColumns, Rows));
                CompositeOperators.Composite(context, new LayerStack(), content, parent, 255, in clip, (BlendMode)mode, composite);
                ulong sum = FnvOffset;
                for (int y = 0; y < Rows; y++)
                {
                    sum = SumPixels(sum, parent.GetRow(y)[..(PairColumns * 4)]);
                }

                text.Append(CultureInfo.InvariantCulture, $"operator.{(int)composite}.{mode} {(int)composite} {mode} => {sum:x16}\n");
            }
        }

        return text.ToString();
    }

    // Two premultiplied pixels and the alpha under the second one, which is more than its own when `isGroup`. Many are at the ends of the ranges.
    private static (byte[] Source, byte[] Pixel, byte Alpha) Pair(Sequence r, bool isGroup)
    {
        byte source = Alpha();
        byte[] first = [Channel(source), Channel(source), Channel(source), source];
        byte full = Alpha();
        byte[] second = [Channel(full), Channel(full), Channel(full), full];
        if (isGroup && r.Below(3) == 0)
        {
            second[3] = (byte)r.Below(full + 1UL);
        }

        return (first, second, full);

        byte Alpha()
        {
            ReadOnlySpan<byte> edges = [0, 1, 2, 127, 128, 254, 255, 255];
            return r.Below(3) == 0 ? edges[(int)r.Below(8)] : (byte)r.Below(256);
        }

        byte Channel(byte alpha)
        {
            return r.Below(6) switch
            {
                0 => 0,
                1 => alpha,
                _ => (byte)r.Below(alpha + 1UL),
            };
        }
    }

    private static void Append(StringBuilder text, string id, DisplayList page)
    {
        var bytes = new ArrayBufferWriter<byte>();
        PsdlWriter.Write(page, bytes);
        ulong sum = SumPixels(FnvOffset, ImageTestSupport.Render(page, LayerSide, null));
        text.Append(CultureInfo.InvariantCulture, $"{id} {Convert.ToHexStringLower(bytes.WrittenSpan)} => {sum:x16}\n");
    }

    private static DisplayList Page(Action<DisplayListBuilder> draw)
    {
        var builder = new DisplayListBuilder(new SizeF(LayerSide, LayerSide));
        draw(builder);
        return builder.Build();
    }

    // Two overlapping shapes with a hole of transparent pixels, over a page that is not empty.
    private static DisplayList WithEffects(int index, Func<DisplayListBuilder, Effect[]> effects)
    {
        return Page(builder =>
        {
            Fill(builder, new ColorF(0.8f, 0.9f, 0.3f, 0.6f), 0, 20, 48, 14);
            RectangleF? bounds = index % 2 == 0 ? new RectangleF(10, 8, 22, 18) : null;
            builder.PushTransform(index % 3 == 0 ? Matrix3x2.Identity : Matrix3x2.CreateRotation(0.2f, new Vector2(20, 20)) * Matrix3x2.CreateScale(1.1f, 0.9f));
            builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(effects(builder)), bounds: bounds));
            Fill(builder, new ColorF(0.1f, 0.4f, 0.9f, 1f), 10, 8, 16, 12);
            builder.FillPath(builder.AddPath(Polygon(18, 12, 32.5f, 14, 25, 26)), builder.AddPaint(new SolidPaint(new ColorF(0.9f, 0.6f, 0.1f, 0.7f))));
            builder.PopLayer();
            builder.PopTransform();
        });
    }

    private static float Number(Sequence r, double low, double high)
    {
        return (float)r.Between(low, high);
    }

    private static ColorF Colour(Sequence r)
    {
        return new ColorF(Number(r, 0, 1), Number(r, 0, 1), Number(r, 0, 1), r.Below(2) == 0 ? 1f : Number(r, 0, 1));
    }

    private static Paint AnyPaint(Sequence r, DisplayListBuilder builder)
    {
        return r.Below(4) switch
        {
            0 => new LinearGradientPaint(new PointF(Number(r, 0, 20), Number(r, 0, 20)), new PointF(Number(r, 21, 48), Number(r, 21, 48)), RandomStops(r)),
            1 => new RadialGradientPaint(new PointF(20, 20), 2, new PointF(Number(r, 18, 22), 20), Number(r, 10, 40), RandomStops(r)),
            2 => new ShapeGradientPaint(builder.AddPath(Polygon(2, 2, 46, 6, 40, 44, 4, 40)), new RectangleF(18, 18, 8, 8), RandomStops(r)),
            _ => new SolidPaint(Colour(r)),
        };
    }

    private static Path AnyPath(Sequence r)
    {
        float[] points = new float[2 * (3 + (int)r.Below(3))];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = Number(r, -8, 56);
        }

        return Polygon(points);
    }

    private static void Fill(DisplayListBuilder builder, ColorF color, float x, float y, float width, float height)
    {
        Path path = Polygon(x, y, x + width, y, x + width, y + height, x, y + height);
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)));
    }

    private static void Content(Sequence r, DisplayListBuilder builder, int depth, LayerPages kind)
    {
        int count = 2 + (int)r.Below(2);
        for (int i = 0; i < count; i++)
        {
            bool isMoved = r.Below(3) == 0;
            bool isClipped = r.Below(3) == 0;
            if (isMoved)
            {
                builder.PushTransform(Matrix3x2.CreateRotation(Number(r, -0.4, 0.4), new Vector2(24, 24)) * Matrix3x2.CreateScale(Number(r, 0.6, 1.4)));
            }

            if (isClipped)
            {
                builder.PushClip(builder.AddPath(AnyPath(r)));
            }

            builder.FillPath(builder.AddPath(AnyPath(r)), builder.AddPaint(AnyPaint(r, builder)));
            if (depth > 0 && i == 0)
            {
                Layer(r, builder, depth - 1, kind);
            }

            if (isClipped)
            {
                builder.PopClip();
            }

            if (isMoved)
            {
                builder.PopTransform();
            }
        }
    }

    private static void Layer(Sequence r, DisplayListBuilder builder, int depth, LayerPages kind)
    {
        PathId? clip = r.Below(3) == 0 ? builder.AddPath(AnyPath(r)) : null;
        SoftMask? mask = kind == LayerPages.Masks && r.Below(2) == 0 ? Mask(r, builder, (int)r.Below(16)) : null;
        builder.PushLayer(new LayerParams(
            r.Below(3) == 0 ? 1f : Number(r, 0.05, 1),
            r.Below(2) == 0 ? BlendMode.Normal : (BlendMode)r.Below(16),
            isolated: r.Below(2) == 0,
            clip,
            mask,
            bounds: r.Below(2) == 0 ? new RectangleF(Number(r, -5, 15), Number(r, -5, 15), Number(r, 10, 50), Number(r, 10, 50)) : null,
            composite: r.Below(4) == 0 ? (CompositeOperator)r.Below(13) : CompositeOperator.SourceOver));
        Content(r, builder, depth, kind);
        builder.PopLayer();
    }

    private static SoftMask Mask(Sequence r, DisplayListBuilder builder, int index)
    {
        SubListId content = builder.ImportSubList(Page(inner => Content(r, inner, 0, LayerPages.Groups)));
        byte[] table = [];
        if ((index & 2) != 0)
        {
            table = [.. Enumerable.Range(0, 256).Select(i => (byte)(255 - (i * i / 255)))];
        }

        return (index & 1) == 0
            ? SoftMask.CreateAlpha(content, table)
            : (index & 4) == 0 ? SoftMask.CreateLuminosity(content, Colour(r), table) : SoftMask.CreateLuminosity(content);
    }
}
