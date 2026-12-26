// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Tests.Raster.Parity;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>
/// Raster islands that the core draws itself, byte for byte those of the managed island renderer (T26.10.01, FR-NAT-067, FR-RAS-260, FR-RAS-261). An island that falls back fails.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-NAT-067")]
public sealed class IslandParityTests
{
    private static readonly int[] s_resolutions = [150, 300];

    /// <summary>The scenes with effects, blend modes, sweep gradients and composite operators.</summary>
    public static IEnumerable<object[]> Scenes =>
        from info in ConformanceScenes.All
        where info.Category is "effects" or "composite" || info.Name.StartsWith("paint-sweep-", StringComparison.Ordinal)
        from dpi in s_resolutions
        select new object[] { info.Name, dpi };

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Islands_OfAScene_AreThoseOfTheManagedRenderer(string name, int dpi)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        DisplayList page = scene.List;
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        using var managed = new RasterParityBackend("managed", scene);
        using var native = new RasterParityBackend("native", scene, new RecordingFactory(api));
        List<string> failures = [];
        int islands = 0;
        foreach ((int first, int count) in Units(page).Prepend((0, page.CommandCount)))
        {
            RectangleF bounds = count == page.CommandCount
                ? new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height)
                : page.GetCommandBounds(first);
            if (bounds.Width <= 0f || bounds.Height <= 0f)
            {
                continue;
            }

            foreach (IslandBackground background in new[] { IslandBackground.Transparent, IslandBackground.Backdrop })
            {
                var request = IslandRequest.ForCommandRange(page, first, count, bounds, dpi, background);
                islands++;
                RgbaImage actual = native.Render(request);
                if (api.Renders.Count != islands || api.Renders[^1].Status != PsStatus.Ok)
                {
                    Assert.Fail($"commands {first}, {count} {background}: not drawn by the core: {api.Renders.LastOrDefault()}");
                }

                if (ParityAssert.Difference(managed.Render(request), actual, Info(name)) is { } difference)
                {
                    failures.Add($"commands {first}, {count} {background}: {difference}");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));

        static ConformanceTolerance Info(string name)
        {
            return ConformanceScenes.All.First(scene => scene.Name == name).Tolerance;
        }
    }

    /// <summary>Two islands that share an edge within a pixel cover the page without a gap: together they are the island over both. A slanted edge is cut at the sides of each island and rounded there, so its
    /// pixels may be a step off, as in the managed renderer.</summary>
    [TestMethod]
    [Requirement("FR-RAS-263")]
    [DataRow(false)]
    [DataRow(true)]
    public void Islands_SideBySide_MeetWithoutASeam(bool hasBackdrop)
    {
        var builder = new DisplayListBuilder(new SizeF(60f, 40f));
        PaintId red = builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f)));
        PaintId blue = builder.AddPaint(new SolidPaint(new ColorF(0f, 0f, 1f, 0.5f)));
        builder.FillPath(builder.AddPath(Triangle(1f)), red, FillRule.NonZero);
        int layer = builder.CommandCount;
        builder.PushLayer(new LayerParams(0.75f, BlendMode.Multiply, isolated: true));
        builder.FillPath(builder.AddPath(Triangle(7.3f)), blue, FillRule.NonZero);
        builder.PopLayer();
        DisplayList page = builder.Build();
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        using var native = new RasterParityBackend("native", null, new RecordingFactory(api));

        // 30 points are 62.5 pixels at 150 DPI, so both islands have the pixel at the edge.
        RgbaImage whole = Render(0f, 60f);
        RgbaImage left = Render(0f, 30f);
        RgbaImage right = Render(30f, 30f);

        Assert.AreEqual((125, 63, 63), (whole.Width, left.Width, right.Width));
        for (int y = 0; y < whole.Height; y++)
        {
            AssertNear(Row(whole, y)[..(63 * 4)], Row(left, y), $"left, row {y}");
            AssertNear(Row(whole, y)[(62 * 4)..], Row(right, y), $"right, row {y}");
        }

        Assert.IsTrue(api.Renders.All(static render => render.Status == PsStatus.Ok));

        RgbaImage Render(float x, float width)
        {
            IslandBackground background = hasBackdrop ? IslandBackground.Backdrop : IslandBackground.Transparent;
            return native.Render(IslandRequest.ForCommandRange(page, layer, 3, new RectangleF(x, 0f, width, 40f), 150f, background));
        }

        static void AssertNear(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, string what)
        {
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.IsLessThanOrEqualTo(1, Math.Abs(expected[i] - actual[i]), $"{what}, byte {i}: {expected[i]} and {actual[i]}");
            }
        }

        static ReadOnlySpan<byte> Row(RgbaImage image, int y)
        {
            return image.Pixels.AsSpan(y * image.Width * 4, image.Width * 4);
        }
    }

    /// <summary>The samples of a wide blur are counted from the page in both renderers, wherever the island, the layer and its mask begin.</summary>
    [TestMethod]
    [DataRow("blur")]
    [DataRow("soft edge")]
    [DataRow("glow")]
    [DataRow("inner shadow")]
    [DataRow("outer shadow")]
    [DataRow("mask")]
    public void WideBlurs_InIslandsAtAnyPixel_AreThoseOfTheManagedRenderer(string kind)
    {
        var builder = new DisplayListBuilder(new SizeF(200f, 150f));
        WideBlur(builder, kind);
        DisplayList page = builder.Build();
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        using var managed = new RasterParityBackend("managed", null);
        using var native = new RasterParityBackend("native", null, new RecordingFactory(api));
        for (int i = 0; i < 4; i++)
        {
            var bounds = RectangleF.FromEdges((100.5f + i) * 0.24f, (47.5f + (3 * i)) * 0.24f, 175f, 125f);
            var request = IslandRequest.ForCommandRange(page, 0, page.CommandCount, bounds, 300f, IslandBackground.Transparent);

            CollectionAssert.AreEqual(managed.Render(request).Pixels, native.Render(request).Pixels, $"Island {i}.");
        }

        Assert.HasCount(4, api.Renders);
        Assert.IsTrue(api.Renders.All(static render => render.Status == PsStatus.Ok));
    }

    // A layer with an effect whose blur at 300 dpi is wide enough for reduced samples, at a place that is on no even pixel.
    private static void WideBlur(DisplayListBuilder builder, string kind)
    {
        var bounds = new RectangleF(61.1f, 41.3f, 50f, 40f);
        var shade = new ColorF(0.1f, 0.3f, 0.9f, 0.8f);
        SoftMask? mask = null;
        Effect? effect = kind switch
        {
            "blur" => new BlurEffect(6f, growBounds: true),
            "soft edge" => new SoftEdgeEffect(9f),
            "glow" => new GlowEffect(shade, 14f),
            "inner shadow" => new InnerShadowEffect(shade, 6f, 3f, 0.7f),
            "outer shadow" => new OuterShadowEffect(shade, 6f, 3f, 0.7f),
            _ => null,
        };
        if (effect is null)
        {
            DisplayListBuilder list = builder.BeginSubList();
            list.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new BlurEffect(6f, growBounds: true)), bounds: new RectangleF(70f, 50f, 30f, 20f)));
            Fill(list, 70f, 50f, 100f, 70f, shade);
            list.PopLayer();
            mask = SoftMask.CreateAlpha(list.EndSubList());
        }

        builder.PushLayer(new LayerParams(1f, isolated: true, mask: mask, effects: effect is null ? null : EffectStack.Create(effect), bounds: bounds));
        Fill(builder, 63.7f, 44.9f, 107.3f, 78.1f, new ColorF(0.8f, 0.2f, 0.1f, 1f));
        builder.PopLayer();
    }

    private static void Fill(DisplayListBuilder builder, float left, float top, float right, float bottom, ColorF color)
    {
        var path = new PathBuilder().MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(left, bottom)).Close().ToPath();
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)), FillRule.NonZero);
    }

    private static Path Triangle(float from)
    {
        return new PathBuilder().MoveTo(new Vector2(from, from)).LineTo(new Vector2(58f, from + 9f)).LineTo(new Vector2(from + 20f, 38f)).Close().ToPath();
    }

    // Each layer with its commands, and each fill with a sweep gradient: what the fallback planner asks for.
    private static List<(int First, int Count)> Units(DisplayList page)
    {
        List<(int First, int Count)> units = [];
        var open = new Stack<int>();
        ReadOnlySpan<Command> commands = page.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            switch (commands[i].Opcode)
            {
                case Opcode.PushLayer:
                    open.Push(i);
                    break;
                case Opcode.PopLayer:
                    int first = open.Pop();
                    units.Add((first, i + 1 - first));
                    break;
                case Opcode.FillPath when page.Resources[commands[i].AsFillPath().Paint] is SweepGradientPaint:
                    units.Add((i, 1));
                    break;
                default:
                    break;
            }
        }

        return units;
    }
}
