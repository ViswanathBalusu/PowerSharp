// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Debug;

/// <summary>
/// A display list with every kind of command, paint, effect, image effect and glyph run (the comparer tests, T03.09.05). Every number goes
/// through <see cref="V"/> and every enumeration or flag through <see cref="Ch{T}"/>, so a test can build the list again with exactly one
/// number moved by a quarter or one choice changed, and compare the result with the original.
/// </summary>
internal sealed class RichScene
{
    private readonly int _mutate;
    private readonly int _choice;
    private int _numbers;
    private int _choices;

    private RichScene(int mutate, int choice)
    {
        _mutate = mutate;
        _choice = choice;
    }

    /// <summary>Gets the number of choices of the list.</summary>
    internal static int ChoiceCount { get; } = CountChoices();

    /// <summary>Builds the list with the number of the given index moved (-1 for none) and reports how many numbers it has.</summary>
    internal static DisplayList Build(int mutate, out int numbers)
    {
        var scene = new RichScene(mutate, -1);
        DisplayList list = scene.BuildList();
        numbers = scene._numbers;
        return list;
    }

    /// <summary>Builds the list with the choice of the given index changed.</summary>
    internal static DisplayList BuildWithChoice(int choice)
    {
        return new RichScene(-1, choice).BuildList();
    }

    private static int CountChoices()
    {
        var scene = new RichScene(-1, -1);
        scene.BuildList();
        return scene._choices;
    }

    // A number that moves by a quarter (up when it is at most one half, so a value in [0, 1] stays in it) when it is the one chosen.
    private float V(float value)
    {
        return _numbers++ == _mutate ? (value <= 0.5f ? value + 0.25f : value - 0.25f) : value;
    }

    private T Ch<T>(T value, T alternative)
    {
        return _choices++ == _choice ? alternative : value;
    }

    private ColorF C(float r, float g, float b, float a)
    {
        return new ColorF(V(r), V(g), V(b), V(a));
    }

    private PointF P(float x, float y)
    {
        return new PointF(V(x), V(y));
    }

    private RectangleF R(float x, float y, float width, float height)
    {
        return new RectangleF(V(x), V(y), V(width), V(height));
    }

    private Matrix3x2 M(float m11, float m12, float m21, float m22, float m31, float m32)
    {
        return new Matrix3x2(V(m11), V(m12), V(m21), V(m22), V(m31), V(m32));
    }

    private Path Box(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(V(x), V(y)))
            .LineTo(new Vector2(V(x + width), V(y)))
            .LineTo(new Vector2(V(x + width), V(y + height)))
            .LineTo(new Vector2(V(x), V(y + height)))
            .Close()
            .ToPath();
    }

    private GradientStops Stops()
    {
        return GradientStops.Create([
            new GradientStop(V(0f), C(1f, 0f, 0f, 1f)),
            new GradientStop(V(0.5f), C(0f, 0f, 1f, 0.5f)),
            new GradientStop(V(0.75f), C(0f, 1f, 0f, 1f)),
            new GradientStop(V(1f), C(1f, 0f, 0f, 1f)),
        ]);
    }

    private DisplayList BuildList()
    {
        var builder = new DisplayListBuilder(
            new SizeF(V(800f), V(600f)),
            new PageInfo(Ch(PageKind.HandoutPage, PageKind.NotesPage), 12, Ch("Rich", "Rich 2"), Ch<string?>("de-DE", "en-US"), Ch<string?>("slide:7", null)),
            C(0.96f, 0.96f, 0.9f, 0.5f));
        var pixels = BlobId.Compute("rich picture"u8);
        var profile = BlobId.Compute("rich profile"u8);
        var vectorBytes = BlobId.Compute("rich drawing"u8);

        // Sub-lists: a mask, a luminosity mask, a pattern tile and a vector image's drawing.
        DisplayListBuilder maskDraw = builder.BeginSubList();
        maskDraw.FillPath(maskDraw.AddPath(Box(0f, 0f, 50f, 50f)), maskDraw.AddPaint(new SolidPaint(C(1f, 1f, 1f, 1f))));
        SubListId alphaMask = maskDraw.EndSubList();

        DisplayListBuilder lumaDraw = builder.BeginSubList();
        lumaDraw.FillPath(lumaDraw.AddPath(Box(5f, 5f, 40f, 40f)), lumaDraw.AddPaint(new SolidPaint(C(0.5f, 0.5f, 0.5f, 1f))));
        SubListId lumaMask = lumaDraw.EndSubList();

        DisplayListBuilder tileDraw = builder.BeginSubList();
        using (tileDraw.Transform(Matrix3x2.CreateTranslation(V(1f), V(2f))))
        using (tileDraw.Artifact(Ch(ArtifactKind.Layout, ArtifactKind.Background)))
        {
            tileDraw.FillPath(tileDraw.AddPath(Box(0f, 0f, 3f, 3f)), tileDraw.AddPaint(new SolidPaint(C(0f, 0f, 1f, 0.5f))));
        }

        SubListId tile = tileDraw.EndSubList();

        DisplayListBuilder svgDraw = builder.BeginSubList();
        svgDraw.FillPath(svgDraw.AddPath(Box(0f, 0f, 120f, 80f)), svgDraw.AddPaint(new SolidPaint(C(1f, 0f, 0f, 1f))));
        SubListId svgContent = svgDraw.EndSubList();

        // Images: a raster picture with every blip effect and a vector image with a nested chain.
        PaintId overlayPaint = builder.AddPaint(new SolidPaint(C(0.2f, 0.4f, 0.6f, 0.8f)));
        ImageId picture = builder.AddImage(ImageResource.CreateRaster(
            pixels,
            Ch(ImageFormat.Jpeg, ImageFormat.Png),
            new Size2I(1024, 768),
            V(72.5f),
            V(72.5f),
            ImageColorSpace.ProfiledRgb,
            Ch<BlobId?>(profile, BlobId.Compute("rich other profile"u8)),
            R(0.1f, 0.2f, 0.7f, 0.6f),
            ImageEffectChain.Create(
                new AlphaBiLevelEffect(V(0.25f)),
                new AlphaCeilingEffect(),
                new AlphaFloorEffect(),
                new AlphaInverseEffect(Ch<ColorF?>(null, new ColorF(1f, 0f, 0f, 1f))),
                new AlphaInverseEffect(C(1f, 0f, 0f, 1f)),
                new AlphaModulateEffect(ImageEffectChain.Create(new GrayscaleEffect(), new BlurImageEffect(V(2f), Ch(true, false)))),
                new AlphaModulateFixedEffect(V(0.5f)),
                new AlphaReplaceEffect(V(0.75f)),
                new BiLevelEffect(V(0.5f)),
                new BlurImageEffect(V(1.5f), Ch(false, true)),
                new ColorChangeEffect(C(1f, 1f, 1f, 1f), C(0f, 0f, 0f, 0f), Ch(false, true)),
                new ColorReplaceEffect(C(0f, 0f, 1f, 0.5f)),
                new DuotoneEffect(C(0f, 0f, 0.5f, 1f), C(1f, 1f, 0.5f, 1f)),
                new FillOverlayImageEffect(overlayPaint, Ch(BlendMode.SoftLight, BlendMode.Multiply)),
                new HslEffect(Angle.FromDegrees(30.0), V(0.2f), V(-0.1f)),
                new LuminanceEffect(V(0.2f), V(-0.3f)),
                new TintEffect(Angle.FromDegrees(210.0), V(0.4f)))));
        ImageId gray = builder.AddImage(ImageResource.CreateRaster(pixels, ImageFormat.Png, new Size2I(4, 4), 0f, 0f, Ch(ImageColorSpace.Gray, ImageColorSpace.Srgb)));
        ImageId drawing = builder.AddImage(ImageResource.CreateVector(
            vectorBytes,
            ImageFormat.Svg,
            svgContent,
            new SizeF(V(120f), V(80f)),
            effects: ImageEffectChain.Create(new GrayscaleEffect()),
            pixelSize: new Size2I(240, 160)));

        // Paints of every kind.
        PathId blob = builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(V(0f), V(0f)))
            .QuadTo(new Vector2(V(10f), V(-5f)), new Vector2(V(20f), V(0f)))
            .CubicTo(new Vector2(V(25f), V(10f)), new Vector2(V(15f), V(20f)), new Vector2(V(0f), V(15f)))
            .Close()
            .MoveTo(new Vector2(V(5f), V(5f)))
            .Close()
            .ToPath());
        PaintId linear = builder.AddPaint(new LinearGradientPaint(
            P(0f, 0f),
            P(100f, 50f),
            Stops(),
            Ch(ExtendMode.Repeat, ExtendMode.Reflect),
            Ch(GradientSpace.LinearSrgb, GradientSpace.Srgb),
            Ch(AlphaInterpolation.Straight, AlphaInterpolation.Premultiplied),
            M(1f, 0.25f, -0.25f, 1f, 3f, 4f)));
        PaintId radial = builder.AddPaint(new RadialGradientPaint(P(10f, 10f), V(2f), P(12f, 12f), V(30f), Stops(), ExtendMode.Pad, GradientSpace.Srgb, AlphaInterpolation.Premultiplied, null));
        PaintId sweep = builder.AddPaint(new SweepGradientPaint(P(50f, 50f), V(0f), V(6.2832f), Stops(), Ch(ExtendMode.Repeat, ExtendMode.Pad), GradientSpace.LinearSrgb, AlphaInterpolation.Straight, M(1f, 0.25f, -0.25f, 1f, 3f, 4f)));
        PaintId rectGradient = builder.AddPaint(new RectGradientPaint(R(40f, 40f, 20f, 20f), R(0f, 0f, 100f, 100f), Stops(), GradientSpace.LinearSrgb, AlphaInterpolation.Straight, M(1f, 0.25f, -0.25f, 1f, 3f, 4f)));
        PaintId shapeGradient = builder.AddPaint(new ShapeGradientPaint(blob, R(5f, 5f, 4f, 4f), Stops(), GradientSpace.Srgb, AlphaInterpolation.Premultiplied, null));
        PaintId patternSub = builder.AddPaint(PatternPaint.FromSubList(tile, R(0f, 0f, 6f, 6f), M(1f, 0.25f, -0.25f, 1f, 3f, 4f)));
        PaintId patternImage = builder.AddPaint(PatternPaint.FromImage(picture, R(0f, 0f, 16f, 12f)));
        PaintId imagePaint = builder.AddPaint(new ImagePaint(drawing, Ch(ImageTileMode.FlipXY, ImageTileMode.Tile), Ch(ImageAlignment.BottomRight, ImageAlignment.Center), V(0.5f), V(2f), M(1f, 0.25f, -0.25f, 1f, 3f, 4f)));
        PaintId solid = builder.AddPaint(new SolidPaint(C(0.1f, 0.2f, 0.3f, 1f)));

        StrokeId hairline = builder.AddStroke(StrokeStyle.Hairline);
        StrokeId fancy = builder.AddStroke(new StrokeStyle(
            V(3.5f),
            Ch(StrokeCap.Square, StrokeCap.Round),
            Ch(StrokeJoin.Bevel, StrokeJoin.Round),
            V(4f),
            [V(5f), V(2f), V(1f), V(2f)],
            V(1.5f),
            Ch(false, true)));

        // Glyph runs: horizontal with a cluster map, and vertical.
        var second = new BoxGlyphFontFace(Ch("Second", "Third"), Ch(700, 400), Ch(FontFaceStyle.Italic, FontFaceStyle.Normal), Ch(2, 1));
        GlyphRunId horizontal = builder.AddGlyphRun(GlyphRun.Create(
            BoxGlyphFontFace.Default,
            V(12f),
            [10u, 11u, 12u],
            GlyphPositions.Create([V(7.2f), V(7.2f), V(7.2f)], [P(0f, 0f), P(0.5f, -1f), P(0f, 0f)]),
            P(30f, 200f),
            GlyphOrientation.Horizontal,
            Ch(1, 0),
            Ch<string?>(null, "en"),
            Ch("a\tb\u0001", "a\tb\u0002"),
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1), new GlyphCluster(2, Ch(1, 2))]));
        GlyphRunId vertical = builder.AddGlyphRun(GlyphRun.Create(
            second,
            V(16f),
            [1u, 2u],
            GlyphPositions.FromAdvances([V(16f), V(16f)]),
            P(300f, 100f),
            GlyphOrientation.Vertical,
            0,
            "ja",
            "縦書",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)],
            [VerticalGlyphForm.Upright, Ch(VerticalGlyphForm.Rotated90, VerticalGlyphForm.Upright)]));

        using (builder.Element("slide:7/group:1"))
        using (builder.Transform(M(1f, 0f, 0f, 1f, 10f, 20f)))
        {
            using (builder.Artifact(Ch(ArtifactKind.Background, ArtifactKind.Pagination)))
            {
                builder.FillPath(builder.AddPath(Box(0f, 0f, 780f, 580f)), solid, Ch(FillRule.NonZero, FillRule.EvenOdd));
            }

            builder.StrokePath(blob, hairline, linear);

            using (builder.Clip(blob, Ch(FillRule.EvenOdd, FillRule.NonZero), Ch(false, true)))
            {
                builder.FillPath(blob, radial, FillRule.EvenOdd);
                builder.FillPath(blob, sweep);
                builder.FillPath(blob, rectGradient);
                builder.FillPath(blob, shapeGradient);
            }

            using (builder.ClipGlyphs(horizontal))
            {
                builder.FillPath(blob, patternSub);
                builder.FillPath(blob, patternImage);
            }

            builder.StrokePath(blob, fancy, imagePaint);
            builder.DrawImage(picture, M(100f, 0f, 0f, 75f, 0f, 0f), R(0f, 0f, 1f, 1f), Ch(ImageInterpolation.Bicubic, ImageInterpolation.Nearest), V(0.5f));
            builder.DrawImage(drawing, M(120f, 0f, 0f, 80f, 300f, 0f), R(-0.1f, 0.25f, 0.5f, 0.75f), ImageInterpolation.Nearest, V(0.25f));
            builder.DrawImage(gray, Matrix3x2.CreateScale(4f, 4f), new RectangleF(0f, 0f, 1f, 1f));
            builder.DrawGlyphRun(horizontal, solid);
            builder.DrawGlyphRun(vertical, linear, fancy, radial);
            builder.DrawList(tile, Matrix3x2.CreateTranslation(V(500f), V(400f)));
        }

        // Layers: a blend mode and operator, an alpha mask with a table, a luminosity mask with a backdrop, and every effect.
        using (builder.Layer(new LayerParams(V(0.5f), Ch(BlendMode.Multiply, BlendMode.Screen), Ch(false, true), composite: Ch(CompositeOperator.Xor, CompositeOperator.SourceIn))))
        {
            builder.FillPath(blob, solid);
        }

        byte[] table = new byte[SoftMask.TransferTableLength];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (byte)(255 - i);
        }

        var effects = EffectStack.Create(
            new OuterShadowEffect(C(0f, 0f, 0f, 0.4f), V(3f), V(5f), V(0.5f), V(1.1f), V(0.9f), V(0.1f), V(-0.1f), Ch(EffectAlignment.TopLeft, EffectAlignment.Center), Ch(false, true)),
            new InnerShadowEffect(C(0f, 0f, 1f, 0.5f), V(2f), V(3f), V(1.5f)),
            new GlowEffect(C(1f, 0f, 0f, 1f), V(4f)),
            new SoftEdgeEffect(V(2.5f)),
            new ReflectionEffect(V(1f), V(0.5f), V(0f), V(0f), V(0.5f), V(2f), V(1.5707964f), V(1.5707964f), V(1f), V(-1f), V(0f), V(0f), Ch(EffectAlignment.Bottom, EffectAlignment.Top), Ch(true, false)),
            new BlurEffect(V(3f), Ch(true, false)),
            new FillOverlayEffect(solid, Ch(BlendMode.Overlay, BlendMode.Darken)));
        SoftMask alpha = Ch(true, false) ? SoftMask.CreateAlpha(alphaMask, table) : SoftMask.CreateAlpha(alphaMask);
        using (builder.Layer(new LayerParams(1f, BlendMode.Normal, false, blob, alpha, effects, R(0f, 0f, 200f, 200f))))
        {
            builder.FillPath(blob, solid);
        }

        SoftMask luminosity = Ch(true, false)
            ? SoftMask.CreateLuminosity(lumaMask, C(0.5f, 0.5f, 0.5f, 1f), table)
            : SoftMask.CreateLuminosity(lumaMask, C(0.5f, 0.5f, 0.5f, 1f));
        using (builder.Layer(new LayerParams(V(0.25f), BlendMode.Screen, true, mask: luminosity)))
        {
            builder.FillPath(blob, linear);
        }

        return builder.Build();
    }
}
