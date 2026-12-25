// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// A deterministic generator of a typical slide as a display list, for the performance budget of NFR-DLS-001, the benchmarks of
/// E03 and the tests of the encoders and backends that need a realistic page (T03.11.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>Content.</b> The slide is 960 x 540 points and holds <see cref="ShapeCount"/> (40) leaf shapes, each wrapped in an element annotation
/// (<c>BeginElement</c> and <c>EndElement</c>): <see cref="SolidFillShapeCount"/> shapes filled with a solid color,
/// <see cref="GradientFillShapeCount"/> filled with a gradient (linear, radial, rect and shape gradients),
/// <see cref="DashedStrokeShapeCount"/> stroked with dashes (half of them filled as well), <see cref="ImageCount"/> pictures
/// (<c>DrawImage</c> of two raster image resources) and <see cref="GlyphRunCount"/> text boxes, each a glyph run of the box-glyph
/// face; together the runs hold <see cref="GlyphCount"/> glyphs. The first six shapes are at the top level; the other 34 are in three
/// groups (<see cref="GroupCount"/>), each an element annotation with its own transform, so the page has
/// <see cref="ElementCount"/> (43) annotations. The shapes of the second group are drawn in one isolated layer with an outer shadow.
/// </para>
/// <para>
/// <b>Determinism.</b> The seed fixes the order of the shape kinds, the positions and sizes, the colors and the text. Everything
/// is computed with float arithmetic of +, -, * and / only (no transcendental function, no rotation by an angle), and the random numbers
/// come from a generator that is written out in this file, so the display list is bit-identical on every machine and every runtime
/// version. The counts above do not depend on the seed.
/// </para>
/// </remarks>
public static class TypicalSlideScene
{
    /// <summary>The seed of the committed snapshots and of the benchmarks.</summary>
    public const int DefaultSeed = 20261211;

    /// <summary>The number of leaf shapes: 40.</summary>
    public const int ShapeCount = 40;

    /// <summary>The number of shapes that are filled with a solid color and not stroked: 10.</summary>
    public const int SolidFillShapeCount = 10;

    /// <summary>The number of shapes that are filled with a gradient: 8 (3 linear, 3 radial, 1 rect, 1 shape gradient).</summary>
    public const int GradientFillShapeCount = 8;

    /// <summary>The number of shapes that are stroked with a dash pattern: 8; every second one is also filled.</summary>
    public const int DashedStrokeShapeCount = 8;

    /// <summary>The number of groups, each with a transform and an element annotation: 3.</summary>
    public const int GroupCount = 3;

    /// <summary>The number of image resources and of pictures: 2.</summary>
    public const int ImageCount = 2;

    /// <summary>The number of glyph runs and of text shapes: 12.</summary>
    public const int GlyphRunCount = 12;

    /// <summary>The total number of glyphs in the runs: 500.</summary>
    public const int GlyphCount = 500;

    /// <summary>The number of element annotations: the shapes and the groups, 43.</summary>
    public const int ElementCount = ShapeCount + GroupCount;

    /// <summary>The element reference of the slide, the prefix of every element annotation.</summary>
    public const string SlideRef = "slide:256";

    private const int TopLevelShapeCount = 6;
    private const int GridColumns = 7;
    private const int CellWidth = 137;
    private const int CellHeight = 100;
    private const int TextColumns = 2;
    private const float TextEmSize = 10f;

    // 4 * (sqrt(2) - 1) / 3: the control-point distance of a cubic that approximates a quarter circle.
    private const float Kappa = 0.5522848f;

    private static readonly int[] s_runLengths = [60, 52, 48, 44, 40, 40, 38, 36, 34, 32, 38, 38];

    private static readonly string[] s_words =
    [
        "quarterly", "revenue", "growth", "plan", "customer", "pipeline", "launch", "design", "review", "roadmap",
        "milestone", "budget", "team", "market", "risk", "forecast", "goal", "metric", "scale", "focus",
    ];

    private static readonly float[] s_dashPatternA = [8f, 4f];

    private static readonly float[] s_dashPatternB = [12f, 3f, 2f, 3f];

    /// <summary>Gets the size of the page: 960 x 540 points.</summary>
    public static SizeF PageSize { get; } = new SizeF(960f, 540f);

    /// <summary>Gets the page description of the slide.</summary>
    public static PageInfo Info { get; } = new PageInfo(PageKind.Slide, 0, "Typical slide", "en-US", SlideRef);

    /// <summary>Gets the number of glyphs in each of the 12 runs; they add up to <see cref="GlyphCount"/>.</summary>
    public static ReadOnlySpan<int> RunLengths => s_runLengths;

    /// <summary>Creates a builder for the page of the slide, with a white background.</summary>
    /// <returns>An empty builder; pass it to <see cref="Generate(DisplayListBuilder, int)"/>.</returns>
    public static DisplayListBuilder CreateBuilder()
    {
        return new DisplayListBuilder(PageSize, Info, new ColorF(1f, 1f, 1f, 1f));
    }

    /// <summary>Builds the typical slide.</summary>
    /// <param name="seed">The seed of the layout, colors and text.</param>
    /// <param name="face">The face of the text, whose glyph IDs are the character codes; the box-glyph face when omitted. A writer that embeds fonts needs a font that can be parsed.</param>
    /// <returns>The finished display list.</returns>
    public static DisplayList Build(int seed = DefaultSeed, IFontFaceRef? face = null)
    {
        DisplayListBuilder builder = CreateBuilder();
        Generate(builder, seed, face);
        return builder.Build();
    }

    /// <summary>Drives a builder through the typical slide; the caller calls <see cref="DisplayListBuilder.Build"/> afterwards.</summary>
    /// <param name="builder">An empty builder, for example from <see cref="CreateBuilder"/>; a benchmark can reuse the resources of a fresh builder per call.</param>
    /// <param name="seed">The seed of the layout, colors and text.</param>
    /// <param name="face">The face of the text; see <see cref="Build"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="builder"/> already has commands or open scopes.</exception>
    public static void Generate(DisplayListBuilder builder, int seed = DefaultSeed, IFontFaceRef? face = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.CommandCount != 0 || builder.ScopeDepth != 0)
        {
            throw new ArgumentException("The builder must be empty and have no open scope.", nameof(builder));
        }

        new Writer(builder, seed, face ?? BoxGlyphFontFace.Default).Write();
    }

    private enum ShapeKind
    {
        Solid,
        Gradient,
        DashedStroke,
        Picture,
        Text,
    }

    // SplitMix64: a complete generator in a few lines, so the numbers never depend on the runtime.
    private struct SplitMix64
    {
        private ulong _state;

        internal SplitMix64(int seed)
        {
            _state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL;
        }

        // 0 (inclusive) to bound (exclusive).
        internal int Next(int bound)
        {
            _state += 0x9E3779B97F4A7C15UL;
            ulong z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (int)((z >> 33) % (ulong)bound);
        }

        // A multiple of 1/16 from 0 to 1.
        internal float Unit()
        {
            return Next(17) / 16f;
        }
    }

    private sealed class Writer
    {
        private readonly DisplayListBuilder _builder;
        private readonly IFontFaceRef _face;
        private SplitMix64 _random;
        private ShapeKind[] _kinds = [];
        private ImageId[] _images = [];
        private int _shape;
        private int _nonTextShapes;
        private int _textShapes;
        private int _gradients;
        private int _dashed;
        private int _pictures;
        private string _prefix = SlideRef;

        internal Writer(DisplayListBuilder builder, int seed, IFontFaceRef face)
        {
            _builder = builder;
            _face = face;
            _random = new SplitMix64(seed);
        }

        internal void Write()
        {
            _kinds = ShuffledKinds();
            _images =
            [
                _builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("typical slide picture 1"u8), ImageFormat.Jpeg, new Size2I(1280, 960), 96f, 96f)),
                _builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("typical slide picture 2"u8), ImageFormat.Png, new Size2I(800, 600), 96f, 96f)),
            ];

            EmitShapes(TopLevelShapeCount);
            int[] groupEnds = [20, 32, ShapeCount];
            for (int group = 0; group < GroupCount; group++)
            {
                _prefix = string.Create(CultureInfo.InvariantCulture, $"{SlideRef}/group:{group + 1}");
                using (_builder.Element(_prefix))
                using (_builder.Transform(GroupTransform(group)))
                {
                    if (group == 1)
                    {
                        using (_builder.Layer(ShadowLayer()))
                        {
                            EmitShapes(groupEnds[group]);
                        }
                    }
                    else
                    {
                        EmitShapes(groupEnds[group]);
                    }
                }
            }
        }

        // The kinds in a seeded random order: the multiset is fixed, so the counts do not depend on the seed.
        private ShapeKind[] ShuffledKinds()
        {
            var kinds = new ShapeKind[ShapeCount];
            int index = 0;
            index = Fill(kinds, index, ShapeKind.Solid, SolidFillShapeCount);
            index = Fill(kinds, index, ShapeKind.Gradient, GradientFillShapeCount);
            index = Fill(kinds, index, ShapeKind.DashedStroke, DashedStrokeShapeCount);
            index = Fill(kinds, index, ShapeKind.Picture, ImageCount);
            _ = Fill(kinds, index, ShapeKind.Text, GlyphRunCount);
            for (int i = kinds.Length - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
            }

            return kinds;
        }

        private static int Fill(ShapeKind[] kinds, int index, ShapeKind kind, int count)
        {
            for (int i = 0; i < count; i++)
            {
                kinds[index + i] = kind;
            }

            return index + count;
        }

        // A rotation about the center of the page by about 5 degrees, a scale and a shear, written as constants.
        private static Matrix3x2 GroupTransform(int group)
        {
            Matrix3x2 linear = group switch
            {
                0 => new Matrix3x2(0.97f, 0f, 0f, 0.97f, 0f, 0f),
                1 => new Matrix3x2(0.996f, 0.0894f, -0.0894f, 0.996f, 0f, 0f),
                _ => new Matrix3x2(0.98f, 0f, 0.05f, 0.98f, 0f, 0f),
            };

            // p' = (p - c) x M + c for the center c of the page, so the translation is c - c x M.
            float cx = PageSize.Width / 2f;
            float cy = PageSize.Height / 2f;
            float tx = cx - ((cx * linear.M11) + (cy * linear.M21));
            float ty = cy - ((cx * linear.M12) + (cy * linear.M22));
            return new Matrix3x2(linear.M11, linear.M12, linear.M21, linear.M22, tx + (4f * group), ty + 3f);
        }

        private static LayerParams ShadowLayer()
        {
            var shadow = new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 4f, 3f, 0.7853982f);
            return new LayerParams(0.9f, BlendMode.Normal, isolated: true, effects: EffectStack.Create(shadow));
        }

        private void EmitShapes(int end)
        {
            while (_shape < end)
            {
                ShapeKind kind = _kinds[_shape];
                string reference = string.Create(CultureInfo.InvariantCulture, $"{_prefix}/shape:{_shape + 1}");
                using (_builder.Element(reference))
                {
                    EmitShape(kind);
                }

                _shape++;
            }

            // Back to the top-level prefix for the shapes that follow a group.
            _prefix = SlideRef;
        }

        private void EmitShape(ShapeKind kind)
        {
            if (kind == ShapeKind.Text)
            {
                EmitText(_textShapes++);
                return;
            }

            int cell = _nonTextShapes++;
            int jitterX = _random.Next(13);
            int jitterY = _random.Next(13);
            float x = ((cell % GridColumns) * CellWidth) + 10f;
            float y = ((cell / GridColumns) * CellHeight) + 10f;
            float width = 117f - jitterX;
            float height = 80f - jitterY;
            switch (kind)
            {
                case ShapeKind.Solid:
                    EmitSolid(cell, x, y, width, height);
                    break;
                case ShapeKind.Gradient:
                    EmitGradient(_gradients++, x, y, width, height);
                    break;
                case ShapeKind.DashedStroke:
                    EmitDashed(_dashed++, x, y, width, height);
                    break;
                default:
                    EmitPicture(_pictures++, x, y, width, height);
                    break;
            }
        }

        private void EmitSolid(int cell, float x, float y, float width, float height)
        {
            Path path = (cell & 1) == 0 ? Rectangle(x, y, width, height) : Ellipse(x + (width / 2f), y + (height / 2f), width / 2f, height / 2f);
            PaintId paint = _builder.AddPaint(new SolidPaint(RandomColor(1f)));
            _builder.FillPath(_builder.AddPath(path), paint);
        }

        private void EmitGradient(int number, float x, float y, float width, float height)
        {
            Path path = Rectangle(x, y, width, height);
            PathId pathId = _builder.AddPath(path);
            var stops = GradientStops.Create(
            [
                new GradientStop(0f, RandomColor(1f)),
                new GradientStop(0.5f, RandomColor(1f)),
                new GradientStop(1f, RandomColor(0.75f)),
            ]);
            float cx = x + (width / 2f);
            float cy = y + (height / 2f);
            Paint paint = number switch
            {
                < 3 => new LinearGradientPaint(new PointF(x, y), new PointF(x + width, y + height), stops),
                < 6 => new RadialGradientPaint(new PointF(cx - (width / 8f), cy), 0f, new PointF(cx, cy), width / 2f, stops),
                6 => new RectGradientPaint(new RectangleF(x + (width / 4f), y + (height / 4f), width / 2f, height / 2f), new RectangleF(x, y, width, height), stops),
                _ => new ShapeGradientPaint(pathId, new RectangleF(cx - 2f, cy - 2f, 4f, 4f), stops),
            };

            _builder.FillPath(pathId, _builder.AddPaint(paint));
        }

        private void EmitDashed(int number, float x, float y, float width, float height)
        {
            Path path = (number & 2) == 0
                ? Ellipse(x + (width / 2f), y + (height / 2f), width / 2f, height / 2f)
                : Zigzag(x, y, width, height);
            PathId pathId = _builder.AddPath(path);
            if ((number & 1) == 1)
            {
                _builder.FillPath(pathId, _builder.AddPaint(new SolidPaint(RandomColor(0.25f))));
            }

            float strokeWidth = 1.5f + (_random.Next(6) * 0.5f);
            StrokeCap cap = (number & 1) == 0 ? StrokeCap.Round : StrokeCap.Flat;
            StrokeJoin join = (number & 1) == 0 ? StrokeJoin.Round : StrokeJoin.Miter;
            float[] dashes = (number & 1) == 0 ? s_dashPatternA : s_dashPatternB;
            var stroke = new StrokeStyle(strokeWidth, cap, join, StrokeStyle.DefaultMiterLimit, dashes, number, true);
            _builder.StrokePath(pathId, _builder.AddStroke(stroke), _builder.AddPaint(new SolidPaint(RandomColor(1f))));
        }

        private void EmitPicture(int number, float x, float y, float width, float height)
        {
            // The matrix maps the unit square of the image to the destination rectangle.
            var destination = new Matrix3x2(width, 0f, 0f, height, x, y);
            _builder.DrawImage(_images[number % _images.Length], destination, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
        }

        private void EmitText(int number)
        {
            int length = s_runLengths[number];
            string text = RandomText(length);
            uint[] glyphIds = new uint[length];
            float[] advances = new float[length];
            var clusters = new GlyphCluster[length];
            float advance = BoxGlyphFontFace.AdvanceEm * TextEmSize;
            for (int i = 0; i < length; i++)
            {
                glyphIds[i] = text[i];
                advances[i] = advance;
                clusters[i] = new GlyphCluster(i, 1);
            }

            var origin = new PointF(24f + ((number % TextColumns) * 470f), 428f + ((number / TextColumns) * 20f));
            var run = GlyphRun.Create(
                _face,
                TextEmSize,
                glyphIds,
                GlyphPositions.FromAdvances(advances),
                origin,
                GlyphOrientation.Horizontal,
                0,
                "en-US",
                text,
                clusters);
            _builder.DrawGlyphRun(_builder.AddGlyphRun(run), _builder.AddPaint(new SolidPaint(new ColorF(0.1f, 0.1f, 0.1f, 1f))));
        }

        // Words from a fixed list, separated by single spaces, cut to the length; the glyph ID of each box glyph is the character code.
        private string RandomText(int length)
        {
            var text = new System.Text.StringBuilder(length + 16);
            while (text.Length < length)
            {
                if (text.Length > 0)
                {
                    text.Append(' ');
                }

                text.Append(s_words[_random.Next(s_words.Length)]);
            }

            return text.ToString(0, length);
        }

        private ColorF RandomColor(float alpha)
        {
            return new ColorF(_random.Unit(), _random.Unit(), _random.Unit(), alpha);
        }

        private static Path Rectangle(float x, float y, float width, float height)
        {
            return new PathBuilder()
                .MoveTo(new Vector2(x, y))
                .LineTo(new Vector2(x + width, y))
                .LineTo(new Vector2(x + width, y + height))
                .LineTo(new Vector2(x, y + height))
                .Close()
                .ToPath();
        }

        // Four cubic curves, counter-clockwise on a y-down page as seen on screen does not matter: the fill rule is nonzero.
        private static Path Ellipse(float cx, float cy, float rx, float ry)
        {
            float kx = rx * Kappa;
            float ky = ry * Kappa;
            return new PathBuilder()
                .MoveTo(new Vector2(cx + rx, cy))
                .CubicTo(new Vector2(cx + rx, cy + ky), new Vector2(cx + kx, cy + ry), new Vector2(cx, cy + ry))
                .CubicTo(new Vector2(cx - kx, cy + ry), new Vector2(cx - rx, cy + ky), new Vector2(cx - rx, cy))
                .CubicTo(new Vector2(cx - rx, cy - ky), new Vector2(cx - kx, cy - ry), new Vector2(cx, cy - ry))
                .CubicTo(new Vector2(cx + kx, cy - ry), new Vector2(cx + rx, cy - ky), new Vector2(cx + rx, cy))
                .Close()
                .ToPath();
        }

        private static Path Zigzag(float x, float y, float width, float height)
        {
            return new PathBuilder()
                .MoveTo(new Vector2(x, y + height))
                .LineTo(new Vector2(x + (width / 4f), y))
                .LineTo(new Vector2(x + (width / 2f), y + height))
                .LineTo(new Vector2(x + ((width * 3f) / 4f), y))
                .LineTo(new Vector2(x + width, y + height))
                .ToPath();
        }
    }
}
