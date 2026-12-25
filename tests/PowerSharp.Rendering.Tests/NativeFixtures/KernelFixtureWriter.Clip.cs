// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>Nested clips (T26.05.05); <c>native/crates/ps-raster/tests/clip.rs</c> reads the inputs from the file.</content>
internal static partial class KernelFixtureWriter
{
    private const int ClipSurface = 16;

    private const int RandomClipScenes = 40;

    /// <summary><c>clip.txt</c>.</summary>
    public static string Clips()
    {
        var text = new StringBuilder(64 * 1024);
        List<(Matrix3x2 Transform, ClipStep[] Steps)> scenes = ClipScenes();
        int listed = scenes.Count;
        var sequence = new Sequence(31);
        for (int i = 0; i < RandomClipScenes; i++)
        {
            scenes.Add(RandomClipScene(sequence));
        }

        for (int scene = 0; scene < scenes.Count; scene++)
        {
            (Matrix3x2 transform, ClipStep[] steps) = scenes[scene];
            text.Append(CultureInfo.InvariantCulture, $"scene.{scene} {Hex(transform)}\n");
            for (int depth = 1; depth <= steps.Length; depth++)
            {
                byte[] coverage = ClipCoverage(transform, steps.AsSpan(0, depth));
                string output = scene < listed
                    ? string.Join(' ', coverage.Chunk(ClipSurface).Select(Convert.ToHexStringLower))
                    : coverage.Aggregate(FnvOffset, static (hash, value) => (hash ^ value) * 0x100000001B3).ToString("x16", CultureInfo.InvariantCulture);
                text.Append(CultureInfo.InvariantCulture, $"clip.{scene}.{depth} {Describe(steps[depth - 1])} => {output}\n");
            }
        }

        return text.ToString();
    }

    private static List<(Matrix3x2 Transform, ClipStep[] Steps)> ClipScenes()
    {
        var blob = new PathBuilder()
            .MoveTo(new Vector2(8, 1.3f))
            .CubicTo(new Vector2(14, 1), new Vector2(16.5f, 9), new Vector2(9, 14.6f))
            .QuadTo(new Vector2(-1, 12), new Vector2(2.2f, 5))
            .Close()
            .ToPath();
        Path star = Polygon(8, 0.5f, 12.5f, 15.2f, 0.6f, 6.1f, 15.4f, 6.1f, 3.5f, 15.2f);
        Path diamond = Polygon(8, 2.25f, 13.75f, 8, 8, 13.75f, 2.25f, 8);
        Path pixels = Polygon(3, 2, 13, 2, 13, 12, 3, 12);
        Path fractions = Polygon(3.25f, 2.5f, 13.1f, 2.5f, 13.1f, 12.75f, 3.25f, 12.75f);
        Path line = Polygon(2, 2, 14, 13, 2, 2);
        var small = new Matrix3x2(0.8f, 0.3f, -0.3f, 0.8f, 3.1f, -1.2f);
        GlyphRun run = CurvedRun(14.3f, 1.7f, 11.2f, 6.1f, 0, 1);
        return
        [
            (Matrix3x2.Identity, [new(pixels), new(Polygon(5, 0, 5, 9, 16, 9, 16, 0)), new(blob)]),
            (Matrix3x2.Identity, [new(blob), new(pixels), new(star, FillRule.EvenOdd), new(diamond)]),
            (Matrix3x2.Identity, [new(star), new(diamond, FillRule.NonZero, false), new(fractions)]),
            (Matrix3x2.Identity, [new(diamond, FillRule.EvenOdd, false), new(star, FillRule.EvenOdd, false)]),
            (small, [new(blob), new(fractions, FillRule.NonZero, false), new(star)]),
            (new Matrix3x2(0, 0.5f, -0.5f, 0, 14, 1), [new(Polygon(2, 4, 24, 4, 24, 26, 2, 26)), new(Polygon(2, 4, 25, 4, 25, 25, 2, 25))]),
            (Matrix3x2.Identity, [new(fractions), new(line), new(pixels)]),
            (Matrix3x2.Identity, [new(blob), new(Polygon(20, 20, 30, 21, 25, 30)), new(pixels)]),
            (Matrix3x2.Identity, [new(run)]),
            (small, [new(blob), new(run), new(pixels)]),
            (Matrix3x2.Identity, [new(run), new(CurvedRun(9, 3.3f, 13.9f, 7, 1, 0), FillRule.NonZero), new(diamond)]),
            (Matrix3x2.Identity, [new(CurvedRun(9, 40, 40, 7, 1)), new(blob)]),
        ];
    }

    private static (Matrix3x2 Transform, ClipStep[] Steps) RandomClipScene(Sequence r)
    {
        var transform = new Matrix3x2(
            (float)r.Between(-1.5, 1.5),
            (float)r.Between(-0.8, 0.8),
            (float)r.Between(-0.8, 0.8),
            (float)r.Between(-1.5, 1.5),
            (float)r.Between(4, 12),
            (float)r.Between(4, 12));
        var steps = new ClipStep[2 + r.Below(2)];
        for (int i = 0; i < steps.Length; i++)
        {
            FillRule rule = r.Below(2) == 0 ? FillRule.NonZero : FillRule.EvenOdd;
            bool antialias = r.Below(4) != 0;
            if (r.Below(4) == 0)
            {
                steps[i] = new(CurvedRun((float)r.Between(4, 20), (float)r.Between(-9, 2), (float)r.Between(0, 8), (float)r.Between(3, 9), 1, 0));
                continue;
            }

            Vector2 Point()
            {
                return new Vector2((float)r.Between(-12, 12), (float)r.Between(-12, 12));
            }

            PathBuilder path = new PathBuilder().MoveTo(Point());
            ulong segments = 2 + r.Below(3);
            for (ulong segment = 0; segment < segments; segment++)
            {
                path = r.Below(3) switch
                {
                    0 => path.LineTo(Point()),
                    1 => path.QuadTo(Point(), Point()),
                    _ => path.CubicTo(Point(), Point(), Point()),
                };
            }

            steps[i] = new(path.Close().ToPath(), rule, antialias);
        }

        return (transform, steps);
    }

    /// <summary>The coverage that the open clips leave: the alpha of an opaque fill of the whole surface.</summary>
    private static byte[] ClipCoverage(Matrix3x2 transform, ReadOnlySpan<ClipStep> steps)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(ClipSurface, ClipSurface);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, deviceTransform: transform);
        var builder = new DisplayListBuilder(new SizeF(ClipSurface, ClipSurface));
        foreach (ClipStep step in steps)
        {
            if (step.Run is { } run)
            {
                builder.PushClipGlyphs(builder.AddGlyphRun(run));
            }
            else
            {
                builder.PushClip(builder.AddPath(step.Path!), step.Rule, step.Antialias);
            }
        }

        builder.FillPath(builder.AddPath(Polygon(-1e4f, -1e4f, 1e4f, -1e4f, 1e4f, 1e4f, -1e4f, 1e4f)), builder.AddPaint(new SolidPaint(new ColorF(1f, 1f, 1f, 1f))), FillRule.NonZero);
        foreach (ClipStep _ in steps)
        {
            builder.PopClip();
        }

        new CommandExecutor().RenderToSurface(builder.Build(), context);
        byte[] coverage = new byte[ClipSurface * ClipSurface];
        for (int y = 0; y < ClipSurface; y++)
        {
            Span<byte> row = target.GetRow(y);
            for (int x = 0; x < ClipSurface; x++)
            {
                coverage[(y * ClipSurface) + x] = row[(4 * x) + 3];
            }
        }

        return coverage;
    }

    private static string Describe(ClipStep step)
    {
        if (step.Run is not { } run)
        {
            return $"{(step.Rule == FillRule.NonZero ? "nonzero" : "evenodd")} {(step.Antialias ? "area" : "centre")} {Describe(step.Path!)}";
        }

        Matrix3x2[] transforms = GlyphRunGeometry.GetGlyphTransforms(run);
        return "glyphs " + string.Join(" / ", transforms.Select((transform, i) => $"{Hex(transform)} {Describe(run.Face.GetOutline(run.GetGlyphId(i)))}"));
    }

    /// <summary>The verbs as M, L, Q, C and Z, each before its points.</summary>
    private static string Describe(Path path)
    {
        var text = new StringBuilder();
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            (string letter, int count) = verb switch
            {
                PathVerb.MoveTo => ("M", 1),
                PathVerb.LineTo => ("L", 1),
                PathVerb.QuadTo => ("Q", 2),
                PathVerb.CubicTo => ("C", 3),
                _ => ("Z", 0),
            };
            text.Append(text.Length == 0 ? "" : " ").Append(letter);
            for (int i = 0; i < count; i++)
            {
                Vector2 point = path.Points[next++];
                text.Append(' ').Append(Hex([point.X, point.Y]));
            }
        }

        return text.ToString();
    }

    private static Path Polygon(params float[] points)
    {
        PathBuilder path = new PathBuilder().MoveTo(new Vector2(points[0], points[1]));
        for (int i = 2; i < points.Length; i += 2)
        {
            path = path.LineTo(new Vector2(points[i], points[i + 1]));
        }

        return path.Close().ToPath();
    }

    private static GlyphRun CurvedRun(float emSize, float x, float y, float advance, params uint[] glyphs)
    {
        return GlyphRun.Create(
            new CurvedFace(),
            emSize,
            glyphs,
            GlyphPositions.FromAdvances([.. glyphs.Select(_ => advance)]),
            new PointF(x, y),
            GlyphOrientation.Horizontal,
            0,
            null,
            new string('x', glyphs.Length),
            [.. glyphs.Select(static (_, i) => new GlyphCluster(i, 1))],
            new VerticalGlyphForm[glyphs.Length]);
    }

    /// <summary>One clip: a path or a glyph run.</summary>
    private sealed record ClipStep(Path? Path, GlyphRun? Run, FillRule Rule, bool Antialias)
    {
        public ClipStep(Path path, FillRule rule = FillRule.NonZero, bool antialias = true)
            : this(path, null, rule, antialias)
        {
        }

        public ClipStep(GlyphRun run, FillRule rule = FillRule.NonZero)
            : this(null, run, rule, true)
        {
        }
    }

    /// <summary>A ring of quadratic curves with a counter, and a drop of cubic curves.</summary>
    private sealed class CurvedFace : IFontFaceRef
    {
        private static readonly BoxGlyphFontFace s_metrics = new("PowerSharp Kernel Fixture Face");

        private static readonly Path[] s_outlines =
        [
            new PathBuilder()
                .MoveTo(new Vector2(0.6f, 0.35f)).QuadTo(new Vector2(0.6f, 0.7f), new Vector2(0.3f, 0.7f)).QuadTo(new Vector2(0.05f, 0.7f), new Vector2(0.05f, 0.35f))
                .QuadTo(new Vector2(0.05f, 0), new Vector2(0.3f, 0)).QuadTo(new Vector2(0.6f, 0), new Vector2(0.6f, 0.35f)).Close()
                .MoveTo(new Vector2(0.45f, 0.35f)).QuadTo(new Vector2(0.45f, 0.15f), new Vector2(0.3f, 0.15f)).QuadTo(new Vector2(0.2f, 0.15f), new Vector2(0.2f, 0.35f))
                .QuadTo(new Vector2(0.2f, 0.55f), new Vector2(0.3f, 0.55f)).QuadTo(new Vector2(0.45f, 0.55f), new Vector2(0.45f, 0.35f)).Close()
                .ToPath(),
            new PathBuilder()
                .MoveTo(new Vector2(0.3f, 0.75f)).CubicTo(new Vector2(0.45f, 0.4f), new Vector2(0.75f, -0.1f), new Vector2(0.3f, -0.05f))
                .CubicTo(new Vector2(-0.15f, -0.1f), new Vector2(0.15f, 0.4f), new Vector2(0.3f, 0.75f)).Close()
                .ToPath(),
        ];

        public FontFaceIdentity Identity => s_metrics.Identity;

        public int UnitsPerEm => 1000;

        public int GlyphCount => s_outlines.Length;

        public FontFaceMetrics Metrics => s_metrics.Metrics;

        public FontProgram Program => s_metrics.Program;

        public Path GetOutline(uint glyphId)
        {
            return s_outlines[glyphId];
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.6f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }
}
