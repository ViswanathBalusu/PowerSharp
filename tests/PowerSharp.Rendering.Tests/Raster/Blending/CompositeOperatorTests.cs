// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Layers.Reference;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Blending;
using PowerSharp.Rendering.Tests.Raster.Reference;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Blending;

/// <summary>The Porter–Duff operators of <c>PopLayer</c> (T25.21.02) against the reference compositor of S03.14.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-208")]
[Requirement("FR-DLS-047")]
public sealed class CompositeOperatorTests
{
    // The pairs of the S03.14 compositor tests, as premultiplied bytes.
    private static readonly byte[][] s_colors =
    [
        [0, 0, 0, 0],
        [191, 96, 0, 191],
        [0, 32, 64, 64],
        [255, 128, 0, 255],
        [64, 128, 191, 255],
    ];

    private static PremultipliedColorD Color(byte[] c)
    {
        return new PremultipliedColorD(c[0] / 255.0, c[1] / 255.0, c[2] / 255.0, c[3] / 255.0);
    }

    private static void AssertNear(PremultipliedColorD expected, ReadOnlySpan<byte> actual, string what)
    {
        Assert.AreEqual(expected.R * 255.0, actual[0], 1.0, "R " + what);
        Assert.AreEqual(expected.G * 255.0, actual[1], 1.0, "G " + what);
        Assert.AreEqual(expected.B * 255.0, actual[2], 1.0, "B " + what);
        Assert.AreEqual(expected.A * 255.0, actual[3], 1.0, "A " + what);
    }

    [TestMethod]
    public void EveryOperator_OnTheFixedPairs_MatchesTheReference()
    {
        Span<byte> result = stackalloc byte[4];
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            foreach (byte[] source in s_colors)
            {
                foreach (byte[] backdrop in s_colors)
                {
                    CompositeOperators.Combine(op, source, backdrop, result);
                    AssertNear(Compositor.Composite(Color(source), Color(backdrop), BlendMode.Normal, op), result, $"{op} {source[3]} on {backdrop[3]}");
                }
            }
        }
    }

    private static Path Square(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, Path path, byte[] premultiplied)
    {
        float a = premultiplied[3];
        var color = new ColorF(premultiplied[0] / a, premultiplied[1] / a, premultiplied[2] / a, a / 255f);
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)));
    }

    // A backdrop over the left 24 columns; a layer with bounds (0, 0, 32, 16) whose content covers columns 8 to 32.
    private static byte[] Draw(CompositeOperator op, BlendMode blend, byte[] source, byte[] backdrop, bool isolatedParent = true)
    {
        var builder = new DisplayListBuilder(new SizeF(40f, 24f));
        builder.PushLayer(new LayerParams(1f, isolated: isolatedParent, bounds: new RectangleF(0f, 0f, 40f, 24f)));
        Fill(builder, Square(0f, 0f, 24f, 24f), backdrop);
        builder.PushLayer(new LayerParams(1f, blend, true, bounds: new RectangleF(0f, 0f, 32f, 16f), composite: op));
        Fill(builder, Square(8f, 0f, 32f, 16f), source);
        builder.PopLayer();
        builder.PopLayer();
        return RasterScene.Render(builder.Build(), 40, 24);
    }

    private static ReadOnlySpan<byte> At(byte[] pixels, int x, int y)
    {
        return pixels.AsSpan(((y * 40) + x) * 4, 4);
    }

    [TestMethod]
    public void UnboundedOperators_ActOnTheWholeLayerBounds_AndNowhereElse()
    {
        byte[] source = s_colors[1];
        byte[] backdrop = s_colors[2];
        var clear = new PremultipliedColorD(0, 0, 0, 0);
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            byte[] pixels = Draw(op, BlendMode.Normal, source, backdrop);

            // Backdrop only inside the bounds, both, source only, and the backdrop outside the bounds.
            AssertNear(Compositor.Composite(clear, Color(backdrop), BlendMode.Normal, op), At(pixels, 4, 8), $"{op}, backdrop only");
            AssertNear(Compositor.Composite(Color(source), Color(backdrop), BlendMode.Normal, op), At(pixels, 16, 8), $"{op}, both");
            AssertNear(Compositor.Composite(Color(source), clear, BlendMode.Normal, op), At(pixels, 28, 8), $"{op}, source only");
            AssertNear(Color(backdrop), At(pixels, 4, 20), $"{op}, outside the bounds");
        }
    }

    [TestMethod]
    public void ABlendModeApplies_BeforeTheOperator()
    {
        byte[] pixels = Draw(CompositeOperator.SourceIn, BlendMode.Multiply, s_colors[3], s_colors[4]);

        AssertNear(Compositor.Composite(Color(s_colors[3]), Color(s_colors[4]), BlendMode.Multiply, CompositeOperator.SourceIn), At(pixels, 16, 8), "Multiply then SourceIn");
    }

    [TestMethod]
    public void PlusLighter_Clamps()
    {
        byte[] pixels = Draw(CompositeOperator.PlusLighter, BlendMode.Normal, s_colors[3], s_colors[4]);

        CollectionAssert.AreEqual(new byte[] { 255, 255, 191, 255 }, At(pixels, 16, 8).ToArray());
    }

    [TestMethod]
    public void InANonIsolatedGroup_TheOperatorSeesTheGroupAlone()
    {
        // The page below the group is blue; the operator clears the group content and leaves the page.
        var builder = new DisplayListBuilder(new SizeF(40f, 24f));
        Fill(builder, Square(0f, 0f, 40f, 24f), [0, 0, 255, 255]);
        builder.PushLayer(new LayerParams(0.999f, bounds: new RectangleF(0f, 0f, 40f, 24f)));
        Fill(builder, Square(0f, 0f, 24f, 24f), [255, 0, 0, 255]);
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(0f, 0f, 32f, 16f), composite: CompositeOperator.Clear));
        builder.PopLayer();
        builder.PopLayer();

        byte[] pixels = RasterScene.Render(builder.Build(), 40, 24);

        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, At(pixels, 4, 8).ToArray());
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, At(pixels, 4, 20).ToArray());
    }
}
