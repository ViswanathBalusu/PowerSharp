// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>The islands that the planner makes for a backend without sweep gradients and composite operators (T25.21.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-001")]
[Requirement("FR-DLS-079")]
public sealed class ColrIslandTests
{
    private const float Dpi = 144f;
    private const int PageSize = 100;

    // A sweep gradient under a triangular clip, and an isolated group with an Xor layer, as a colour glyph draws them.
    private static DisplayList Page()
    {
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        PathId clip = builder.AddPath(Polygon(new(5.3f, 5.7f), new(44.1f, 9.2f), new(20.6f, 41.9f)));
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 0.5f))]);
        PaintId sweep = builder.AddPaint(new SweepGradientPaint(new PointF(23f, 22f), 0f, 5f, stops));
        using (builder.Clip(clip))
        {
            builder.FillPath(builder.AddPath(Polygon(new(0f, 0f), new(50f, 0f), new(50f, 50f), new(0f, 50f))), sweep);
        }

        using (builder.Layer(new LayerParams(1f, isolated: true, bounds: new RectangleF(55f, 55f, 40f, 40f))))
        {
            builder.FillPath(builder.AddPath(Polygon(new(55f, 55f), new(85f, 57f), new(70f, 90f))), builder.AddPaint(new SolidPaint(new ColorF(0f, 1f, 0f, 1f))));
            using (builder.Layer(new LayerParams(1f, composite: CompositeOperator.Xor, bounds: new RectangleF(60f, 60f, 35f, 35f))))
            {
                builder.FillPath(builder.AddPath(Polygon(new(60f, 60f), new(95f, 61f), new(94f, 95f))), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 1f, 0.75f))));
            }
        }

        return builder.Build();
    }

    private static Path Polygon(params Vector2[] points)
    {
        PathBuilder path = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            path.LineTo(points[i]);
        }

        return path.Close().ToPath();
    }

    private static byte[] RenderFull(DisplayList page, int size)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(size, size);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, deviceTransform: Matrix3x2.CreateScale(Dpi / 72f));
        new CommandExecutor().RenderToSurface(page, context);
        byte[] pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            target.GetRow(y)[..(size * 4)].CopyTo(pixels.AsSpan(y * size * 4));
        }

        return pixels;
    }

    [TestMethod]
    public void TheIslandsEqualTheCroppedFullPage()
    {
        DisplayList page = Page();
        var recording = new RecordingBackend(RecordingBackend.AllCapabilities & ~(BackendCapabilities.SweepGradients | BackendCapabilities.CompositeOperators));
        BackendRunner.Render(recording, [page], new PlannerOptions { IslandDpi = Dpi }, CancellationToken.None);
        DisplayList rewritten = recording.Pages[0];

        var islands = new List<IslandImageResource>();
        for (int i = 0; i < rewritten.Resources.ImageCount; i++)
        {
            if (rewritten.Resources.Images[new ImageId(i)] is IslandImageResource island)
            {
                islands.Add(island);
            }
        }

        Assert.AreEqual(2, islands.Count);
        const int size = PageSize * 2;
        byte[] full = RenderFull(page, size);
        var backend = new ManagedRasterBackend();
        foreach (IslandImageResource resource in islands)
        {
            using RasterIsland island = resource.Render(backend);
            int left = (int)MathF.Round(island.Placement.X * 2f);
            int top = (int)MathF.Round(island.Placement.Y * 2f);
            bool painted = false;
            for (int y = 0; y < island.PixelSize.Height; y++)
            {
                ReadOnlySpan<byte> row = island.Image.Pixels.Slice(y * island.Image.Stride, island.PixelSize.Width * 4);
                CollectionAssert.AreEqual(full.AsSpan((((top + y) * size) + left) * 4, row.Length).ToArray(), row.ToArray(), $"{resource} row {y}");
                painted |= row.IndexOfAnyExcept((byte)0) >= 0;
            }

            Assert.IsTrue(painted);
        }
    }
}
