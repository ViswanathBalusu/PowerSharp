// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Raster.Text;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Text;

/// <summary>
/// The glyph coverage mask cache (T25.10.05, FR-RAS-093, NFR-RAS-011): keys on the grids of the quantization, byte-identical surfaces with the
/// cache disabled, cold and warm on a mixed page of 500 glyphs (curved outlines, several sizes and phases, bold and oblique runs, a gradient,
/// strokes, a rotated run, a non-rectangular clip and glyphs that the surface cuts), the byte budget and the least recently used order,
/// concurrent renders that share one cache, and the hit, miss and eviction counters on <c>Meter("PowerSharp")</c>. Every expectation compares
/// a render with the cache against the same render without it, or computes the numbers of the quantization independently.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-093")]
[Requirement("NFR-RAS-011")]
[DoNotParallelize] // Resource: the process-wide Meter named "PowerSharp"; the listener of the counter test sees every glyph cache.
public sealed class GlyphMaskCacheTests
{
    private const int Width = 400;

    private const int Height = 300;

    private static readonly ColorF s_ink = new(0.1f, 0.2f, 0.7f, 1f);

    private static readonly ColorF s_translucent = new(0.8f, 0.2f, 0.1f, 0.6f);

    // ------------------------------------------------------------------ a face with curves and counters

    // Sixty-four glyphs with curved and straight contours, holes and several contours, so that coverage has many different values.
    private sealed class CurvedFace : IFontFaceRef
    {
        private static readonly BoxGlyphFontFace s_marker = new("PowerSharp Curved Test Face");

        private readonly Path[] _outlines;
        private long _lookups;

        internal CurvedFace()
        {
            _outlines = new Path[64];
            for (uint g = 0; g < _outlines.Length; g++)
            {
                _outlines[g] = Build(g);
            }
        }

        internal long Lookups => Interlocked.Read(ref _lookups);

        public FontFaceIdentity Identity => s_marker.Identity;

        public int UnitsPerEm => 1000;

        public int GlyphCount => _outlines.Length;

        public FontFaceMetrics Metrics => s_marker.Metrics;

        public FontProgram Program => s_marker.Program;

        public Path GetOutline(uint glyphId)
        {
            _ = Interlocked.Increment(ref _lookups);
            return _outlines[glyphId];
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.6f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }

        private static Path Build(uint g)
        {
            var b = new PathBuilder();
            float k = (g % 5) * 0.02f;
            switch (g % 4)
            {
                case 0:
                    // A ring: the outer ellipse one way, the counter the other way.
                    Ellipse(b, 0.3f, 0.35f, 0.24f + k, 0.33f, false);
                    Ellipse(b, 0.3f, 0.35f, 0.11f, 0.2f, true);
                    break;
                case 1:
                    // A triangle with a bulging side.
                    b.MoveTo(new Vector2(0.05f, 0f));
                    b.LineTo(new Vector2(0.55f + k, 0f));
                    b.QuadTo(new Vector2(0.62f, 0.42f), new Vector2(0.3f, 0.7f));
                    b.Close();
                    break;
                case 2:
                    // A slanted stem and a dot.
                    b.MoveTo(new Vector2(0.1f, 0f));
                    b.LineTo(new Vector2(0.22f + k, 0f));
                    b.LineTo(new Vector2(0.5f, 0.52f));
                    b.LineTo(new Vector2(0.38f, 0.52f));
                    b.Close();
                    b.MoveTo(new Vector2(0.33f, 0.58f));
                    b.LineTo(new Vector2(0.47f, 0.58f));
                    b.LineTo(new Vector2(0.47f, 0.72f));
                    b.LineTo(new Vector2(0.33f, 0.72f));
                    b.Close();
                    break;
                default:
                    // An S-like curve.
                    b.MoveTo(new Vector2(0.1f, 0.1f));
                    b.CubicTo(new Vector2(0.3f, -0.05f), new Vector2(0.55f + k, 0.2f), new Vector2(0.3f, 0.35f));
                    b.CubicTo(new Vector2(0.1f, 0.5f), new Vector2(0.1f, 0.65f), new Vector2(0.45f, 0.7f));
                    b.LineTo(new Vector2(0.5f, 0.6f));
                    b.CubicTo(new Vector2(0.3f, 0.58f), new Vector2(0.3f, 0.5f), new Vector2(0.4f, 0.42f));
                    b.CubicTo(new Vector2(0.65f, 0.25f), new Vector2(0.4f, -0.1f), new Vector2(0.05f, 0f));
                    b.Close();
                    break;
            }

            return b.ToPath();
        }

        private static void Ellipse(PathBuilder b, float cx, float cy, float rx, float ry, bool reverse)
        {
            const float K = 0.5522847f;
            float s = reverse ? -1f : 1f;
            b.MoveTo(new Vector2(cx + rx, cy));
            b.CubicTo(new Vector2(cx + rx, cy + (s * K * ry)), new Vector2(cx + (K * rx), cy + (s * ry)), new Vector2(cx, cy + (s * ry)));
            b.CubicTo(new Vector2(cx - (K * rx), cy + (s * ry)), new Vector2(cx - rx, cy + (s * K * ry)), new Vector2(cx - rx, cy));
            b.CubicTo(new Vector2(cx - rx, cy - (s * K * ry)), new Vector2(cx - (K * rx), cy - (s * ry)), new Vector2(cx, cy - (s * ry)));
            b.CubicTo(new Vector2(cx + (K * rx), cy - (s * ry)), new Vector2(cx + rx, cy - (s * K * ry)), new Vector2(cx + rx, cy));
            b.Close();
        }
    }

    // ------------------------------------------------------------------ scenes and rendering

    private static GlyphRun Run(IFontFaceRef face, float emSize, float originX, float originY, float advance, uint[] glyphs, SyntheticStyle style = default)
    {
        float[] advances = new float[glyphs.Length];
        var clusters = new GlyphCluster[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            advances[i] = advance;
            clusters[i] = new GlyphCluster(i, 1);
        }

        return GlyphRun.Create(
            face,
            emSize,
            glyphs,
            GlyphPositions.FromAdvances(advances),
            new PointF(originX, originY),
            GlyphOrientation.Horizontal,
            0,
            null,
            new string('x', glyphs.Length),
            clusters,
            new VerticalGlyphForm[glyphs.Length],
            style);
    }

    private static uint[] Glyphs(int count, int seed)
    {
        // A small alphabet, so that glyphs repeat within a run and between runs.
        uint[] glyphs = new uint[count];
        for (int i = 0; i < count; i++)
        {
            glyphs[i] = (uint)(((i * 7) + (seed * 3)) % 24);
        }

        return glyphs;
    }

    private static Path Circle(float cx, float cy, float r)
    {
        const float K = 0.5522847f;
        return new PathBuilder()
            .MoveTo(new Vector2(cx + r, cy))
            .CubicTo(new Vector2(cx + r, cy + (K * r)), new Vector2(cx + (K * r), cy + r), new Vector2(cx, cy + r))
            .CubicTo(new Vector2(cx - (K * r), cy + r), new Vector2(cx - r, cy + (K * r)), new Vector2(cx - r, cy))
            .CubicTo(new Vector2(cx - r, cy - (K * r)), new Vector2(cx - (K * r), cy - r), new Vector2(cx, cy - r))
            .CubicTo(new Vector2(cx + (K * r), cy - r), new Vector2(cx + r, cy - (K * r)), new Vector2(cx + r, cy))
            .Close()
            .ToPath();
    }

    // A page of 675 glyph draws in runs of 25: 16 plain runs at sizes and phases that cycle, a bold run, an oblique run, a bold oblique run, a
    // run with a gradient and a stroke, a run turned and scaled by a transform, two runs under a circular clip, two runs that the surface cuts
    // and two under a rectangular clip that cuts some of their glyphs.
    private static DisplayList MixedPage(IFontFaceRef face)
    {
        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        PaintId ink = builder.AddPaint(new SolidPaint(s_ink));
        PaintId translucent = builder.AddPaint(new SolidPaint(s_translucent));
        PaintId gradient = builder.AddPaint(new LinearGradientPaint(
            new PointF(0f, 0f),
            new PointF(Width, 0f),
            GradientStops.Create([new GradientStop(0f, s_ink), new GradientStop(1f, s_translucent)])));
        StrokeId hairStroke = builder.AddStroke(new StrokeStyle(0.8f, StrokeCap.Round, StrokeJoin.Round));
        float[] sizes = [9f, 10.5f, 12f, 14.3f];
        for (int r = 0; r < 16; r++)
        {
            float em = sizes[r % 4];
            GlyphRun run = Run(face, em, 5.3f + ((r % 4) * 0.37f), 16f + (r * 13f), (em * 0.55f) + 0.13f, Glyphs(25, r));
            builder.DrawGlyphRun(builder.AddGlyphRun(run), r % 3 == 0 ? translucent : ink);
        }

        // Synthetic styles: they enter the key through the bold width and the matrix.
        float angle = (float)(12d * Math.PI / 180d);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 12f, 150f, 20f, 7f, Glyphs(25, 3), new SyntheticStyle(0.06f, 0f))), ink);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 12f, 150f, 36f, 7f, Glyphs(25, 3), new SyntheticStyle(0f, angle))), ink);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 12f, 150f, 52f, 7f, Glyphs(25, 3), new SyntheticStyle(0.06f, angle))), ink);

        // A gradient fill with a stroke, and the same glyphs turned and scaled.
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 16f, 150f, 80f, 9f, Glyphs(25, 5))), gradient, hairStroke, translucent);
        builder.PushTransform(Matrix3x2.CreateRotation(0.12f) * Matrix3x2.CreateScale(1.3f) * Matrix3x2.CreateTranslation(160f, 100f));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 10f, 0f, 0f, 6.1f, Glyphs(25, 7))), ink);
        builder.PopTransform();

        // A circular clip, which makes a clip mask, and a rectangular one on whole pixels.
        using (builder.Clip(builder.AddPath(Circle(300f, 70f, 40f))))
        {
            builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 11f, 262f, 60f, 6.4f, Glyphs(25, 2))), ink);
            builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 11f, 262f, 80f, 6.4f, Glyphs(25, 2))), ink);
        }


        // The surface cuts these glyphs; the same glyphs at the same phases are drawn whole above, so some keys are cached already.
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 12f, -9.7f, 250f, 6.6f + 0.13f, Glyphs(25, 0))), ink);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 12f, 5.3f, 292f, 6.6f + 0.13f, Glyphs(25, 0))), ink);

        // The rest: glyphs under a rectangular clip that cuts some of them.
        var rect = new PathBuilder()
            .MoveTo(new Vector2(240f, 150f))
            .LineTo(new Vector2(333f, 150f))
            .LineTo(new Vector2(333f, 200f))
            .LineTo(new Vector2(240f, 200f))
            .Close()
            .ToPath();
        using (builder.Clip(builder.AddPath(rect)))
        {
            builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 14.3f, 230.3f, 170f, 8f, Glyphs(25, 11))), ink);
            builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 14.3f, 230.3f, 190f, 8f, Glyphs(25, 11))), ink);
        }


        return builder.Build();
    }

    // The 500 glyphs of the task in 20 runs of 25: sizes and phases that cycle, one style per fifth run.
    private static DisplayList FiveHundredGlyphs(IFontFaceRef face)
    {
        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        PaintId ink = builder.AddPaint(new SolidPaint(s_ink));
        float[] sizes = [9f, 10.5f, 12f, 14.3f, 17f];
        for (int r = 0; r < 20; r++)
        {
            float em = sizes[r % 5];
            SyntheticStyle style = r % 5 == 4 ? new SyntheticStyle(0.05f, 0.2f) : default;
            GlyphRun run = Run(face, em, 5.3f + ((r % 4) * 0.37f), 14f + (r * 14f), (em * 0.55f) + 0.13f, Glyphs(25, r), style);
            builder.DrawGlyphRun(builder.AddGlyphRun(run), ink);
        }

        return builder.Build();
    }

    // Renders a page into a fresh surface with the given cache, or without one.
    private static byte[] Render(DisplayList page, GlyphMaskCache? cache, bool antialias = true)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(Width, Height);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, antialias: antialias)
        {
            GlyphMasks = cache,
        };
        new CommandExecutor().RenderToSurface(page, context);
        return target.Bytes.ToArray();
    }

    // The bytes that the masks of a page take: the size of a cache that holds all of them after one render.
    private static long NeededBytes(DisplayList page)
    {
        var cache = new GlyphMaskCache(RasterBackendOptions.DefaultGlyphCacheBytes);
        _ = Render(page, cache);
        Assert.AreEqual(0L, cache.Evictions);
        return cache.Bytes;
    }

    private static int Painted(byte[] pixels)
    {
        int count = 0;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                count++;
            }
        }

        return count;
    }

    // ------------------------------------------------------------------ keys

    private static GlyphCacheKey KeyOf(double m11, double m12, double m21, double m22, double x, double y, SyntheticStyle style = default, bool aliased = false, uint glyph = 5u, IFontFaceRef? face = null)
    {
        Assert.IsTrue(GlyphPlacement.TryCreate(m11, m12, m21, m22, x, y, out GlyphPlacement placement));
        IFontFaceRef f = face ?? BoxGlyphFontFace.Default;
        return GlyphCacheKey.Create(SyntheticGlyphs.MaskKey(f, glyph, style, in placement), f.Identity.GetHashCode(), aliased);
    }

    [TestMethod]
    public void TheKey_IgnoresTheWholePixelAndTheSubQuantumPart_OfTheOrigin()
    {
        GlyphCacheKey origin = KeyOf(12, 0, 0, -12, 10.1, 20.1);

        // A whole-pixel move keeps the phase: (10.1, 20.1) is at phase (0, 0) and so is (25.1, 7.1).
        Assert.AreEqual(origin, KeyOf(12, 0, 0, -12, 25.1, 7.1));
        Assert.AreEqual(origin.Hash, KeyOf(12, 0, 0, -12, 25.1, 7.1).Hash);

        // The 1/4-pixel grid rounds halves up: 10.124 is 40.496 quarters, which is 40; 10.125 is 40.5, which is 41.
        Assert.AreEqual(origin, KeyOf(12, 0, 0, -12, 10.124, 20.1));
        GlyphCacheKey nextPhase = KeyOf(12, 0, 0, -12, 10.125, 20.1);
        Assert.AreNotEqual(origin, nextPhase);
        Assert.AreEqual(1, nextPhase.Glyph.PhaseX);
        Assert.AreEqual(0, nextPhase.Glyph.PhaseY);
        Assert.AreEqual(2, KeyOf(12, 0, 0, -12, 10.1, 20.5).Glyph.PhaseY);
        Assert.AreEqual(3, KeyOf(12, 0, 0, -12, 10.1, 20.874).Glyph.PhaseY, "20.874 is 83.496 quarters, which rounds to 83: the phase 3 of row 20.");
        Assert.AreEqual(0, KeyOf(12, 0, 0, -12, 10.1, 20.875).Glyph.PhaseY, "20.875 is 83.5 quarters, which rounds up to 84: the phase 0 of row 21.");
    }

    [TestMethod]
    public void TheKey_RoundsTheEmSizeToAThirtySecondOfAPixel_AtItsBoundary()
    {
        GlyphCacheKey twelve = KeyOf(12, 0, 0, -12, 5, 5);

        // 12 is 768 sixty-fourths. 12.0078 is 768.4992: still 768. 12.0079 is 768.5056: 769.
        Assert.AreEqual(768L, twelve.Glyph.EmSize);
        Assert.AreEqual(twelve, KeyOf(12.0078, 0, 0, -12.0078, 5, 5));
        GlyphCacheKey bigger = KeyOf(12.0079, 0, 0, -12.0079, 5, 5);
        Assert.AreNotEqual(twelve, bigger);
        Assert.AreEqual(769L, bigger.Glyph.EmSize);

        // The matrix is divided by the em size before it is rounded, so a uniform scale leaves the matrix at diag(1, -1).
        Assert.AreEqual(4096, bigger.Glyph.M11);
        Assert.AreEqual(-4096, bigger.Glyph.M22);
    }

    [TestMethod]
    public void TheKey_RoundsTheNormalizedMatrixToAFourThousandNinetySixth_AtItsBoundary()
    {
        GlyphCacheKey upright = KeyOf(12, 0, 0, -12, 5, 5);

        // A skew entry of 0.00012 of the em size is 0.4915 steps and rounds to 0; 0.00013 is 0.5325 steps and rounds to 1.
        Assert.AreEqual(upright, KeyOf(12, 0, 12 * 0.00012, -12, 5, 5));
        GlyphCacheKey leaning = KeyOf(12, 0, 12 * 0.00013, -12, 5, 5);
        Assert.AreNotEqual(upright, leaning);
        Assert.AreEqual(1, leaning.Glyph.M21);
        Assert.AreEqual(0, upright.Glyph.M21);

        // A turn of 90 degrees has the matrix with M12 = 1 and M21 = -1 (in steps, ±4096).
        GlyphCacheKey turned = KeyOf(0, 12, -12, 0, 5, 5);
        Assert.AreEqual(4096, turned.Glyph.M12);
        Assert.AreEqual(-4096, turned.Glyph.M21);
        Assert.AreEqual(0, turned.Glyph.M11);
    }

    [TestMethod]
    public void TheKey_DiffersByBoldWidth_Face_Glyph_AndAliasing()
    {
        GlyphCacheKey regular = KeyOf(12, 0, 0, -12, 5, 5);

        Assert.AreNotEqual(regular, KeyOf(12, 0, 0, -12, 5, 5, new SyntheticStyle(0.05f, 0f)));
        Assert.AreNotEqual(regular, KeyOf(12, 0, 0, -12, 5, 5, glyph: 6u));
        Assert.AreNotEqual(regular, KeyOf(12, 0, 0, -12, 5, 5, aliased: true));
        Assert.AreNotEqual(regular, KeyOf(12, 0, 0, -12, 5, 5, face: new BoxGlyphFontFace("Another family")));

        // An equal identity from another face object is the same face.
        Assert.AreEqual(regular, KeyOf(12, 0, 0, -12, 5, 5, face: new BoxGlyphFontFace()));
        Assert.AreEqual(regular.Hash, KeyOf(12, 0, 0, -12, 5, 5, face: new BoxGlyphFontFace()).Hash);
    }

    // ------------------------------------------------------------------ byte-identical surfaces

    [TestMethod]
    public void FiveHundredGlyphs_RenderIdentically_WithTheCacheOff_Cold_AndWarm()
    {
        var face = new CurvedFace();
        DisplayList page = FiveHundredGlyphs(face);

        byte[] without = Render(page, null);
        long lookupsWithout = face.Lookups;
        var cache = new GlyphMaskCache(RasterBackendOptions.DefaultGlyphCacheBytes);
        byte[] cold = Render(page, cache);
        long coldHits = cache.Hits;
        long coldMisses = cache.Misses;
        long lookupsCold = face.Lookups - lookupsWithout;
        byte[] warm = Render(page, cache);
        long lookupsWarm = face.Lookups - lookupsWithout - lookupsCold;

        Assert.IsGreaterThan(5000, Painted(without), "The page draws visible text.");
        CollectionAssert.AreEqual(without, cold, "A cold cache changes no byte.");
        CollectionAssert.AreEqual(without, warm, "A warm cache changes no byte.");

        // 500 lookups on the cold page; the repeats within the page hit. The warm page hits every one of them, takes no outline from the
        // face and adds no entry.
        Assert.AreEqual(500L, coldHits + coldMisses);
        Assert.IsGreaterThan(0L, coldHits, "Glyphs repeat within the page.");
        Assert.AreEqual(coldMisses, cache.Count, "Every miss stored an entry: no glyph of this page is cut.");
        Assert.AreEqual(coldHits + 500L, cache.Hits);
        Assert.AreEqual(coldMisses, cache.Misses);
        Assert.IsGreaterThan(0L, lookupsCold);
        Assert.AreEqual(0L, lookupsWarm, "A warm render fetches no outline: it does no flattening either.");
        Assert.AreEqual(0L, cache.Evictions);
    }

    [TestMethod]
    public void TheMixedPage_RendersIdentically_WithAndWithoutTheCache_IncludingCutGlyphsClipsStrokesAndGradients()
    {
        var face = new CurvedFace();
        DisplayList page = MixedPage(face);

        byte[] without = Render(page, null);
        var cache = new GlyphMaskCache(RasterBackendOptions.DefaultGlyphCacheBytes);
        byte[] cold = Render(page, cache);
        long entries = cache.Count;
        byte[] warm = Render(page, cache);

        CollectionAssert.AreEqual(without, cold);
        CollectionAssert.AreEqual(without, warm);
        Assert.IsGreaterThan(0L, entries);
        Assert.AreEqual(entries, cache.Count, "A warm render adds no entry.");

        // Glyphs that the surface or the clip box cuts are rasterized as without a cache and never stored, so they miss on every render; the
        // others hit. The page has 675 glyph draws and two renders: the hits are the repeats of the cold render and all but the cut glyphs of
        // the warm one.
        Assert.IsGreaterThan(900L, cache.Hits);
        Assert.IsLessThan(cache.Hits, cache.Misses);
    }

    [TestMethod]
    public void WithAntialiasOff_TheMasksAreSampledAtPixelCentres_AndTheTwoKindsDoNotShareEntries()
    {
        var face = new CurvedFace();
        DisplayList page = FiveHundredGlyphs(face);
        byte[] aliasedWithout = Render(page, null, antialias: false);
        byte[] smoothWithout = Render(page, null, antialias: true);
        Assert.IsFalse(aliasedWithout.AsSpan().SequenceEqual(smoothWithout), "The two renders differ, so the cache must keep their masks apart.");

        var cache = new GlyphMaskCache(RasterBackendOptions.DefaultGlyphCacheBytes);

        // Smooth first, then aliased from the same cache, then both again warm.
        CollectionAssert.AreEqual(smoothWithout, Render(page, cache, antialias: true));
        CollectionAssert.AreEqual(aliasedWithout, Render(page, cache, antialias: false));
        CollectionAssert.AreEqual(aliasedWithout, Render(page, cache, antialias: false));
        CollectionAssert.AreEqual(smoothWithout, Render(page, cache, antialias: true));
    }

    [TestMethod]
    public void AGlyphThatTheSurfaceCuts_IsDrawnAsWithoutACache_EvenWhenItsWholeMaskIsCached()
    {
        var face = new CurvedFace();
        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        PaintId ink = builder.AddPaint(new SolidPaint(s_ink));

        // The same glyphs at the same phase: whole in the middle of the page, then cut by the left edge, the top edge and the right edge.
        uint[] glyphs = [0, 1, 2, 3, 4, 5, 6, 7];
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 20f, 100f, 100f, 14f, glyphs)), ink);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 20f, -20f, 100f, 14f, glyphs)), ink);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 20f, 100f, 8f, 14f, glyphs)), ink);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 20f, Width - 40f, 200f, 14f, glyphs)), ink);
        DisplayList page = builder.Build();

        byte[] without = Render(page, null);
        var cache = new GlyphMaskCache(RasterBackendOptions.DefaultGlyphCacheBytes);
        CollectionAssert.AreEqual(without, Render(page, cache));
        CollectionAssert.AreEqual(without, Render(page, cache));
        Assert.IsGreaterThan(0L, cache.Hits);
    }

    [TestMethod]
    public void ACacheWithNoCapacity_ChangesNothing_AndCountsNothing()
    {
        var face = new CurvedFace();
        DisplayList page = FiveHundredGlyphs(face);
        var cache = new GlyphMaskCache(0);

        CollectionAssert.AreEqual(Render(page, null), Render(page, cache));

        Assert.IsFalse(cache.IsEnabled);
        Assert.AreEqual(0L, cache.Hits + cache.Misses + cache.Evictions + cache.Bytes);
        Assert.AreEqual(0, cache.Count);
        Assert.IsFalse(cache.Accepts(1));
    }

    // ------------------------------------------------------------------ the byte budget and the order of eviction

    private static GlyphMask MaskOf(int id, int coverageBytes)
    {
        var key = GlyphCacheKey.Create(SyntheticGlyphs.MaskKey(BoxGlyphFontFace.Default, (uint)id, SyntheticStyle.None, PlacementAt(12)), 7, false);
        return new GlyphMask(in key, 0, 0, coverageBytes, 1, new byte[coverageBytes]);
    }

    private static GlyphPlacement PlacementAt(double em)
    {
        Assert.IsTrue(GlyphPlacement.TryCreate(em, 0, 0, -em, 3, 3, out GlyphPlacement placement));
        return placement;
    }

    [TestMethod]
    public void TheCache_NeverExceedsItsCapacity_AndEvictsTheLeastRecentlyUsedFirst()
    {
        const long Capacity = 64 * 1024;
        var cache = new GlyphMaskCache(Capacity);
        const int Coverage = 8000;
        long cost = Coverage + GlyphMask.OverheadBytes;
        GlyphMask[] masks = [.. Enumerable.Range(0, 9).Select(i => MaskOf(i, Coverage))];

        // Eight entries of 8,160 bytes fit in 65,536 (65,280). Touch the first one, then add a ninth.
        for (int i = 0; i < 8; i++)
        {
            Assert.AreSame(masks[i], cache.Add(masks[i]));
        }

        Assert.AreEqual(8 * cost, cache.Bytes);
        Assert.IsTrue(cache.TryGet(masks[0].Key, out GlyphMask? touched));
        Assert.AreSame(masks[0], touched);
        Assert.AreSame(masks[8], cache.Add(masks[8]));

        // 65,280 + 8,160 > 65,536, so the trim evicts the oldest entries until the stored bytes plus the new entry are at most 7/8 of the
        // capacity, 57,344: the stored bytes must come down to 57,344 - 8,160 = 49,184. One eviction leaves 57,120, two leave 48,960: two go,
        // the entries 1 and 2 (the entry 0 was used after them), and the nine entries become seven.
        Assert.AreEqual(2L, cache.Evictions);
        Assert.AreEqual(7, cache.Count);
        Assert.AreEqual(7 * cost, cache.Bytes);
        Assert.IsLessThanOrEqualTo(Capacity, cache.Bytes);
        Assert.IsTrue(cache.TryGet(masks[0].Key, out _), "The entry that was used last survives.");
        Assert.IsFalse(cache.TryGet(masks[1].Key, out _), "The oldest unused entries are gone.");
        Assert.IsFalse(cache.TryGet(masks[2].Key, out _));
        for (int i = 3; i < 9; i++)
        {
            Assert.IsTrue(cache.TryGet(masks[i].Key, out _), $"Entry {i} was not evicted.");
        }
    }

    [TestMethod]
    public void AnEntryAboveAQuarterOfTheCapacity_IsNotKept_AndAnEqualKeyKeepsTheFirstEntry()
    {
        var cache = new GlyphMaskCache(64 * 1024);

        // 16,384 is a quarter: the coverage plus 160 bytes of overhead is above it for 16,225 bytes and at it for 16,224.
        Assert.IsFalse(cache.Accepts(16_225));
        Assert.IsTrue(cache.Accepts(16_224));
        GlyphMask large = MaskOf(1, 16_225);
        Assert.AreSame(large, cache.Add(large));
        Assert.AreEqual(0, cache.Count);
        Assert.IsFalse(cache.TryGet(large.Key, out _));

        GlyphMask first = MaskOf(2, 100);
        GlyphMask second = MaskOf(2, 100);
        Assert.AreSame(first, cache.Add(first));
        Assert.AreSame(first, cache.Add(second), "Two renders that rasterize the same glyph keep one entry.");
        Assert.AreEqual(1, cache.Count);
        Assert.AreEqual(first.Bytes, cache.Bytes);
    }

    [TestMethod]
    public void ARenderThatNeedsMoreMasksThanTheBudgetHolds_EvictsAndStillMatchesAnUncachedRender()
    {
        var face = new CurvedFace();

        // 300 glyphs at 300 different em sizes (steps of 0.05 pixel are 3.2 sixty-fourths, so no two keys coincide): about 100 KB of masks.
        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        PaintId ink = builder.AddPaint(new SolidPaint(s_ink));
        for (int k = 0; k < 300; k++)
        {
            float em = 14f + (k * 0.05f);
            builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, em, 6f + ((k % 15) * 26f), 22f + ((k / 15) * 14f), 20f, [(uint)(k % 24)])), ink);
        }

        DisplayList page = builder.Build();
        byte[] without = Render(page, null);
        var small = new GlyphMaskCache(64 * 1024);
        var big = new GlyphMaskCache(RasterBackendOptions.DefaultGlyphCacheBytes);

        CollectionAssert.AreEqual(without, Render(page, small));
        CollectionAssert.AreEqual(without, Render(page, small), "Evicted masks are rasterized again, with the same bytes.");
        CollectionAssert.AreEqual(without, Render(page, big));

        Assert.IsGreaterThan(0L, small.Evictions);
        Assert.IsLessThanOrEqualTo(64L * 1024, small.Bytes);
        Assert.IsLessThan(big.Count, small.Count);
        Assert.AreEqual(0L, big.Evictions);
        Assert.IsGreaterThan(64L * 1024, big.Bytes, "The page needs more than the small budget holds.");
    }

    // ------------------------------------------------------------------ concurrency

    [TestMethod]
    public void EightThreadsRenderingTheSamePageWithOneCache_ProduceIdenticalSurfaces()
    {
        var face = new CurvedFace();
        DisplayList page = MixedPage(face);
        byte[] expected = Render(page, null);

        // A budget of a third of what the page needs forces eviction while the threads race, and the default one does not.
        long needed = NeededBytes(page);
        foreach (long capacity in new long[] { Math.Max(needed / 3, 16 * 1024), RasterBackendOptions.DefaultGlyphCacheBytes })
        {
            var cache = new GlyphMaskCache(capacity);
            using var start = new Barrier(8);
            Task<byte[][]>[] workers = [.. Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            {
                start.SignalAndWait();
                byte[][] surfaces = new byte[3][];
                for (int pass = 0; pass < surfaces.Length; pass++)
                {
                    surfaces[pass] = Render(page, cache);
                }

                return surfaces;
            }))];
            Task.WaitAll(workers);

            foreach (Task<byte[][]> worker in workers)
            {
                foreach (byte[] surface in worker.Result)
                {
                    CollectionAssert.AreEqual(expected, surface);
                }
            }

            Assert.IsLessThanOrEqualTo(capacity, cache.Bytes);
            Assert.IsGreaterThan(0L, cache.Hits);
            Assert.AreEqual(capacity < needed, cache.Evictions > 0, "Only the small budget evicts.");
        }
    }

    // ------------------------------------------------------------------ counters on Meter("PowerSharp")

    private sealed class GlyphCounters : IDisposable
    {
        private readonly MeterListener _listener = new();
        private long _hits;
        private long _misses;
        private long _evictions;

        internal GlyphCounters()
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == PowerSharpTelemetry.SourceName
                    && instrument.Name is PowerSharpTelemetry.InstrumentNames.CacheHits or PowerSharpTelemetry.InstrumentNames.CacheMisses or GlyphMaskCache.EvictionsInstrumentName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>(OnMeasurement);
            _listener.Start();
        }

        internal long Hits => Interlocked.Read(ref _hits);

        internal long Misses => Interlocked.Read(ref _misses);

        internal long Evictions => Interlocked.Read(ref _evictions);

        public void Dispose()
        {
            _listener.Dispose();
        }

        private void OnMeasurement(Instrument instrument, long measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
        {
            bool glyph = false;
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (tag.Key == PowerSharpTelemetry.TagNames.CacheName && Equals(tag.Value, GlyphMaskCache.CacheName))
                {
                    glyph = true;
                }
            }

            if (!glyph)
            {
                return;
            }

            switch (instrument.Name)
            {
                case PowerSharpTelemetry.InstrumentNames.CacheHits:
                    _ = Interlocked.Add(ref _hits, measurement);
                    break;
                case PowerSharpTelemetry.InstrumentNames.CacheMisses:
                    _ = Interlocked.Add(ref _misses, measurement);
                    break;
                default:
                    _ = Interlocked.Add(ref _evictions, measurement);
                    break;
            }
        }
    }

    [TestMethod]
    public void TheCounters_OnTheMeter_AgreeWithTheCache_ForHitsMissesAndEvictions()
    {
        var face = new CurvedFace();
        DisplayList page = FiveHundredGlyphs(face);

        // The sizing render is made before the listener starts, so that only the cache under test is counted.
        long capacity = Math.Max(NeededBytes(page) / 3, 16 * 1024);
        using var counters = new GlyphCounters();
        var cache = new GlyphMaskCache(capacity);

        _ = Render(page, cache);
        _ = Render(page, cache);

        Assert.AreEqual(cache.Hits, counters.Hits);
        Assert.AreEqual(cache.Misses, counters.Misses);
        Assert.AreEqual(cache.Evictions, counters.Evictions);
        Assert.AreEqual(1000L, cache.Hits + cache.Misses, "Two renders of 500 glyphs look up 1,000 masks.");
        Assert.IsGreaterThan(0L, cache.Hits);
        Assert.IsGreaterThan(0L, cache.Misses);
        Assert.IsGreaterThan(0L, cache.Evictions);

        // A disabled cache adds nothing.
        long hits = counters.Hits;
        _ = Render(page, new GlyphMaskCache(0));
        Assert.AreEqual(hits, counters.Hits);
    }
}
