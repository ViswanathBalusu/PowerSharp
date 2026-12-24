// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>The dashes of a path that is much longer than the picture (T25.15.05), drawn by the core.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-381")]
public sealed class LongDashedStrokeTests
{
    private const int Size = 50;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ManyDashesOutsideThePicture_StayUnderASmallBudget()
    {
        DisplayList page = LongLine();
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        var options = new NativeBackendOptions(NativeMode.Prefer, MemoryBudgetBytes: 64 << 20);
        var sink = new CollectingDiagnosticsSink();

        byte[] native = Draw(page, new NativeRasterBackend(new NativeRasterResources(api), RasterBackendOptions.Default, options), sink);
        byte[] managed = Draw(page, new ManagedRasterEngine(RasterBackendOptions.Default), sink);

        // With every dash outlined the core goes over its budget, which Draw reports as an exceeded limit.
        Assert.HasCount(1, api.Renders);
        Assert.AreEqual((PsStatus.Ok, null), api.Renders[0]);
        Assert.IsEmpty(sink.Diagnostics);

        // The gaps are open: along the diagonal there are drawn and empty pixels.
        int inked = Enumerable.Range(0, Size).Count(i => native[(((i * Size) + i) * 4) + 3] != 0);
        Assert.IsGreaterThan(20, inked);
        Assert.IsLessThan(Size, inked);
        CollectionAssert.AreEqual(managed, native);
    }

    // About 470,000 dashes with round caps, of which some 20 cross the page.
    private static DisplayList LongLine()
    {
        var builder = new DisplayListBuilder(new SizeF(Size, Size));
        builder.StrokePath(
            builder.AddPath(new PathBuilder().MoveTo(new Vector2(-600_000f, -600_000f)).LineTo(new Vector2(600_000f, 600_000f)).ToPath()),
            builder.AddStroke(new StrokeStyle(1f, StrokeCap.Round, StrokeJoin.Round, 10f, [0.6f, 3f], 0f, capsOnDashes: true)),
            builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        return builder.Build();
    }

    private static byte[] Draw(DisplayList page, IRasterEngine engine, IDiagnosticsSink sink)
    {
        using IRasterEngine owned = engine;
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);
        using IRasterSurface surface = engine.RentSurface(Size, Size, budget);
        engine.Draw(page, surface, new RasterDrawParameters { Budget = budget }, CancellationToken.None);
        byte[] pixels = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
        {
            surface.GetRow(y)[..(Size * 4)].CopyTo(pixels.AsSpan(y * Size * 4));
        }

        return pixels;
    }
}
