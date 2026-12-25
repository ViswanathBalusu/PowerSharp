// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Building;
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
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Effects;

/// <summary>The blur of one channel that shadows use: its samples are those of the four-channel blur, and a shadow over a large page keeps to its memory.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-230")]
[Requirement("FR-RAS-234")]
public sealed class AlphaBlurTests
{
    private static ResourceBudget Budget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    private static Surface16 Noise(SurfacePool pool, int width, int height)
    {
        Surface16 surface = pool.Rent16(width, height);
        uint state = 12_345;
        for (int y = 0; y < height; y++)
        {
            Span<ushort> row = surface.GetRow(y);
            for (int x = 0; x < width; x++)
            {
                state = (state * 1_664_525u) + 1_013_904_223u;
                row[(4 * x) + 3] = (state >> 30) switch { 0 => (ushort)0, 1 => ushort.MaxValue, _ => (ushort)(state >> 12) };
            }
        }

        return surface;
    }

    [TestMethod]
    [DataRow(0.4, 0, DisplayName = "narrow exact kernel")]
    [DataRow(1.7, 0, DisplayName = "exact kernel")]
    [DataRow(8.5, 0, DisplayName = "three boxes")]
    [DataRow(27.3, 0, DisplayName = "boxes wider than the content")]
    [DataRow(8.5, 65_535, DisplayName = "boxes with an opaque outside")]
    public void Blur_GivesTheAlphaOfTheFourChannelBlur(double sigma, int outside)
    {
        using ResourceBudget budget = Budget();
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(1, 1);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        var content = new LayerRect(-3, 5, 34, 28);
        using Surface16 source = Noise(pool, content.Width, content.Height);

        // The grown rectangle, the content itself, a part inside, a part that hangs over two sides, and one far away.
        LayerRect[] outputs =
        [
            GaussianBlur.Grow(content, 40), content, new LayerRect(4, 9, 11, 12), new LayerRect(20, -20, 60, 14), new LayerRect(300, 300, 309, 305),
        ];
        foreach (LayerRect output in outputs)
        {
            using Surface16 expected = pool.Rent16(output.Width, output.Height);
            using var actual = AlphaPlane.Rent(context, output.Width, output.Height);
            if (outside == 0)
            {
                GaussianBlur.Blur16(context, source, content, expected, output, sigma);
            }
            else
            {
                BoxBlurApproximation.Blur16(context, source, content, expected, output, sigma, (ushort)outside);
            }

            AlphaBlur.Blur(context, new AlphaRows(source), content, actual, output, sigma, (ushort)outside);

            for (int y = 0; y < output.Height; y++)
            {
                ReadOnlySpan<ushort> want = expected.GetRow(y);
                ReadOnlySpan<ushort> got = actual.GetRow(y);
                for (int x = 0; x < output.Width; x++)
                {
                    Assert.AreEqual(want[(4 * x) + 3], got[x], $"σ = {sigma}, output {output}, pixel ({x}, {y}).");
                }
            }
        }
    }

    // The layer of a few small shapes all over a page is as large as the page: 4 bytes per pixel, as the page itself. Beside it a shadow takes two planes of 2 bytes per pixel and some
    // rows, where surfaces of four channels took 44 bytes per pixel. The pool rounds each up to 4 MiB here.
    [TestMethod]
    [Requirement("FR-RAS-262")]
    [DataRow(12f, DisplayName = "exact kernel")]
    [DataRow(24f, DisplayName = "three boxes")]
    public void AShadowOverThePage_TakesFewBytesPerPixel(float radius)
    {
        const int Side = 1_000;
        using var budget = new ResourceBudget(
            ResourceLimits.Server with { MemoryBudgetBytes = 20L << 20 },
            new DiagnosticsReporter(new CollectingDiagnosticsSink()),
            CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(Side, Side);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        var builder = new DisplayListBuilder(new SizeF(Side, Side));
        PaintId blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 1f)));
        using (builder.Layer(new LayerParams(1f, effects: EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), radius, 6f, 0.7f)))))
        {
            foreach (float at in (float[])[30f, 950f])
            {
                PathId square = builder.AddPath(new PathBuilder().MoveTo(new(at, at)).LineTo(new(at + 20f, at)).LineTo(new(at + 20f, at + 20f)).LineTo(new(at, at + 20f)).Close().ToPath());
                builder.FillPath(square, blue);
            }
        }

        new CommandExecutor().RenderToSurface(builder.Build(), context);

        Assert.AreEqual((byte)255, target.GetRow(40)[(4 * 40) + 2], "The square is drawn.");
        Assert.AreNotEqual((byte)0, target.GetRow(53)[(4 * 53) + 3], "The shadow is drawn.");
    }
}
