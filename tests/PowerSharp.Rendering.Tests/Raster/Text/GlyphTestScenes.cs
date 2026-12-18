// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Text;

/// <summary>
/// The surfaces, runs and hand-placed outlines that the glyph-run tests of T25.10.02 to T25.10.04 share. The expected pixels of those tests
/// come from ordinary <c>FillPath</c> and <c>StrokePath</c> commands of outlines that a test places itself, so they do not depend on the glyph
/// renderer.
/// </summary>
internal static class GlyphTestScenes
{
    /// <summary>The width and height of every test surface, in pixels: 192, so that a row is 768 bytes, a multiple of 64, and has no padding.</summary>
    internal const int SurfaceSize = 192;

    /// <summary>The em size of the runs, in points: a box glyph is then 20 pixels wide and 28 tall, 2 pixels right of its origin.</summary>
    internal const float EmSize = 40f;

    /// <summary>Builds a horizontal run of box glyphs with a uniform advance.</summary>
    internal static GlyphRun HorizontalRun(IFontFaceRef face, float emSize, float originX, float originY, float advance, params uint[] glyphs)
    {
        float[] advances = new float[glyphs.Length];
        Array.Fill(advances, advance);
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
            Clusters(glyphs.Length),
            new VerticalGlyphForm[glyphs.Length]);
    }

    /// <summary>Builds a vertical run of box glyphs with a uniform advance, an offset and a form per glyph.</summary>
    internal static GlyphRun VerticalRun(float originX, float originY, float advance, uint[] glyphs, VerticalGlyphForm[] forms, PointF[]? offsets = null)
    {
        float[] advances = new float[glyphs.Length];
        Array.Fill(advances, advance);
        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            EmSize,
            glyphs,
            GlyphPositions.Create(advances, offsets ?? new PointF[glyphs.Length]),
            new PointF(originX, originY),
            GlyphOrientation.Vertical,
            0,
            null,
            new string('x', glyphs.Length),
            Clusters(glyphs.Length),
            forms);
    }

    /// <summary>
    /// Places the em-unit outline of a box glyph by hand: a point (x, y) goes to (x·M11 + y·M21 + M31, x·M12 + y·M22 + M32), computed in
    /// double and rounded once to float.
    /// </summary>
    internal static Path Placed(uint glyph, double m11, double m12, double m21, double m22, double m31, double m32)
    {
        Path outline = BoxGlyphFontFace.Default.GetOutline(glyph);
        var builder = new PathBuilder();
        int point = 0;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    builder.MoveTo(Map(outline.Points[point++], m11, m12, m21, m22, m31, m32));
                    break;
                case PathVerb.LineTo:
                    builder.LineTo(Map(outline.Points[point++], m11, m12, m21, m22, m31, m32));
                    break;
                case PathVerb.Close:
                    builder.Close();
                    break;
                default:
                    throw new InvalidOperationException("The box-glyph outline has only lines.");
            }
        }

        return builder.ToPath();
    }

    /// <summary>Places an upright box glyph with its baseline origin at (x, y): a point (px, py) lands at (x + size·px, y − size·py).</summary>
    internal static Path PlacedUpright(uint glyph, double originX, double originY, double size = EmSize)
    {
        return Placed(glyph, size, 0d, 0d, -size, originX, originY);
    }

    /// <summary>Rounds a coordinate to the 1/4-pixel grid with the halves up, as spec 25 FR-RAS-093 and T25.10.01 define it.</summary>
    internal static double Quarter(double value)
    {
        return Math.Floor((value * 4d) + 0.5) / 4d;
    }

    /// <summary>The alpha of a pixel.</summary>
    internal static byte Alpha(byte[] pixels, int x, int y)
    {
        return pixels[(((y * SurfaceSize) + x) * 4) + 3];
    }

    /// <summary>The sum of the alpha of every pixel divided by 255: the covered area in pixels of a shape drawn with an opaque paint.</summary>
    internal static double Area(byte[] pixels)
    {
        long sum = 0;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            sum += pixels[i];
        }

        return sum / 255d;
    }

    /// <summary>The covered width of one row in pixels and the x of the centre of its coverage, with every pixel weighted at its centre.</summary>
    internal static (double Width, double Centre) Row(byte[] pixels, int y)
    {
        double sum = 0d;
        double moment = 0d;
        for (int x = 0; x < SurfaceSize; x++)
        {
            double alpha = Alpha(pixels, x, y) / 255d;
            sum += alpha;
            moment += alpha * (x + 0.5);
        }

        return (sum, sum == 0d ? double.NaN : moment / sum);
    }

    private static Vector2 Map(Vector2 point, double m11, double m12, double m21, double m22, double m31, double m32)
    {
        double x = point.X;
        double y = point.Y;
        return new Vector2((float)((x * m11) + (y * m21) + m31), (float)((x * m12) + (y * m22) + m32));
    }

    private static GlyphCluster[] Clusters(int count)
    {
        var clusters = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            clusters[i] = new GlyphCluster(i, 1);
        }

        return clusters;
    }
}

/// <summary>A surface of <see cref="GlyphTestScenes.SurfaceSize"/> pixels a side with the context that renders into it.</summary>
internal sealed class GlyphHarness : IDisposable
{
    internal GlyphHarness(Matrix3x2? device = null)
    {
        Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        Pool = new SurfacePool(Budget);
        Target = Pool.Rent(GlyphTestScenes.SurfaceSize, GlyphTestScenes.SurfaceSize);
        Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, deviceTransform: device);
        Assert.AreEqual(GlyphTestScenes.SurfaceSize * 4, Target.StrideBytes, "The pixel helpers read rows without padding.");
    }

    internal ResourceBudget Budget { get; }

    internal SurfacePool Pool { get; }

    internal Surface Target { get; }

    internal RenderContext Context { get; }

    internal byte[] Snapshot()
    {
        return Target.Bytes.ToArray();
    }

    internal int CountPainted()
    {
        int count = 0;
        for (int i = 3; i < Target.Bytes.Length; i += 4)
        {
            if (Target.Bytes[i] != 0)
            {
                count++;
            }
        }

        return count;
    }

    internal void Render(DisplayList page, CommandExecutor? executor = null)
    {
        (executor ?? new CommandExecutor()).RenderToSurface(page, Context);
    }

    public void Dispose()
    {
        Pool.Dispose();
        Budget.Dispose();
    }
}

/// <summary>
/// An executor that draws every glyph run with a given synthetic style, because a <see cref="GlyphRun"/> does not carry one yet, and keeps
/// the device-space glyph clip outline of the last run, built with the same style.
/// </summary>
internal sealed class StyledGlyphExecutor : CommandExecutor
{
    private readonly SyntheticStyle _style;

    internal StyledGlyphExecutor(SyntheticStyle style)
    {
        _style = style;
    }

    /// <summary>Gets the device-space outline that a <c>PushClipGlyphs</c> of the last run drawn would clip to.</summary>
    internal Path? ClipOutline { get; private set; }

    internal override void DrawGlyphRun(RenderContext context, DrawGlyphRunView command)
    {
        Assert.IsTrue(context.Page!.Resources.GlyphRuns.TryGet(command.GlyphRun, out object? resource));
        var run = (GlyphRun)resource!;
        context.Glyphs.Draw(context, command, run, _style);
        Assert.IsTrue(context.Glyphs.TryBuildDeviceOutline(context, run, _style, out Path outline));
        ClipOutline = outline;
    }
}

/// <summary>A box-glyph face that counts how often each glyph outline is asked for.</summary>
internal sealed class CountingBoxFace : IFontFaceRef
{
    private readonly BoxGlyphFontFace _inner = BoxGlyphFontFace.Default;

    internal Dictionary<uint, int> Lookups { get; } = [];

    public FontFaceIdentity Identity => _inner.Identity;

    public int UnitsPerEm => _inner.UnitsPerEm;

    public int GlyphCount => _inner.GlyphCount;

    public FontFaceMetrics Metrics => _inner.Metrics;

    public FontProgram Program => _inner.Program;

    public Path GetOutline(uint glyphId)
    {
        Lookups[glyphId] = Lookups.GetValueOrDefault(glyphId) + 1;
        return _inner.GetOutline(glyphId);
    }

    public float GetHorizontalAdvance(uint glyphId)
    {
        return _inner.GetHorizontalAdvance(glyphId);
    }

    public float GetVerticalAdvance(uint glyphId)
    {
        return _inner.GetVerticalAdvance(glyphId);
    }
}
