// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-282")]
[Requirement("FR-RAS-283")]
public sealed class BackgroundPolicyTests
{
    private const int Size = 8;

    // A blue page background colour, a green background artifact over the left half and a half red square at the top right.
    private static DisplayList Page(bool background = true)
    {
        var builder = new DisplayListBuilder(new SizeF(Size, Size), background: background ? new ColorF(0f, 0f, 1f, 1f) : null);
        using (builder.Artifact(ArtifactKind.Background))
        {
            builder.FillPath(builder.AddPath(Box(0, 0, 4, 8)), builder.AddPaint(new SolidPaint(new ColorF(0f, 1f, 0f, 1f))));
        }

        builder.FillPath(builder.AddPath(Box(4, 0, 8, 4)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 128f / 255f))));
        return builder.Build();
    }

    private static Path Box(float left, float top, float right, float bottom)
    {
        return new PathBuilder().MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom)).LineTo(new Vector2(left, bottom)).Close().ToPath();
    }

    // The bytes of the top left, top right and bottom right pixels.
    private static (string TopLeft, string TopRight, string BottomRight) Render(RasterOptions options, DisplayList page)
    {
        options.Validate();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(Size, Size);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        var policy = BackgroundPolicy.Resolve(options, page.Background);
        policy.Begin(target);
        context.SkipBackgroundArtifacts = policy.SkipBackgroundArtifacts;
        new CommandExecutor().RenderToSurface(page, context);
        if (policy.FlattenOnto is { } onto)
        {
            AlphaFlattener.Flatten(target, onto);
        }

        string At(int x, int y)
        {
            ReadOnlySpan<byte> p = target.GetRow(y).Slice(x * 4, 4);
            return string.Join(',', p[0], p[1], p[2], p[3]);
        }

        return (At(0, 0), At(7, 0), At(7, 7));
    }

    [TestMethod]
    public void Page_DrawsTheBackgroundAndTheArtifacts()
    {
        Assert.AreEqual(("0,255,0,255", "128,0,127,255", "0,0,255,255"), Render(new RasterOptions(), Page()));
    }

    [TestMethod]
    public void Page_WithoutBackground_IsWhiteOnlyWithoutAlpha()
    {
        Assert.AreEqual(("0,255,0,255", "128,0,0,128", "0,0,0,0"), Render(new RasterOptions(), Page(background: false)));
        Assert.AreEqual(("0,255,0,255", "255,127,127,255", "255,255,255,255"), Render(new RasterOptions { PixelFormat = RasterPixelFormat.Rgb24 }, Page(background: false)));
    }

    [TestMethod]
    public void Transparent_SkipsTheBackgroundAndItsArtifacts()
    {
        var options = new RasterOptions { Background = RasterBackground.Transparent };
        Assert.AreEqual(("0,0,0,0", "128,0,0,128", "0,0,0,0"), Render(options, Page()));
        Assert.AreEqual(("255,255,255,255", "255,127,127,255", "255,255,255,255"), Render(options with { Format = RasterFormat.Jpeg }, Page()));
    }

    [TestMethod]
    public void Color_FillsTheColourFirst()
    {
        var options = new RasterOptions { Background = RasterBackground.Color, BackgroundColor = new ColorF(0f, 0f, 0f, 128f / 255f) };

        // Half black: alpha 128. Half red over it: 128 + 0 and alpha 128 + 128 x 127 / 255 = 192.
        Assert.AreEqual(("0,255,0,255", "128,0,0,192", "0,0,0,128"), Render(options, Page()));

        // Flattened onto white.
        Assert.AreEqual(("0,255,0,255", "191,63,63,255", "127,127,127,255"), Render(options with { PixelFormat = RasterPixelFormat.Gray8 }, Page()));
    }

    [TestMethod]
    public void AnOpaqueColour_IsTheFlatteningColour()
    {
        var options = new RasterOptions { Background = RasterBackground.Transparent, BackgroundColor = new ColorF(0f, 0f, 0f, 1f), PixelFormat = RasterPixelFormat.Rgb24 };
        Assert.AreEqual(("0,0,0,255", "128,0,0,255", "0,0,0,255"), Render(options, Page()));
    }
}
