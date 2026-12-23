// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;
using File = System.IO.File;
using FilePath = System.IO.Path;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>
/// Pages that the core refuses, and pages that it is not asked for, get the pixels of the managed rasterizer (T26.09.06, T26.19.03, FR-NAT-072, RR-NAT-007).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-NAT-072")]
[Requirement("RR-NAT-007")]
public sealed class UnsupportedFeatureTests
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate PsStatus GetApi(ushort major, ushort minor, out nint table);

    [TestMethod]
    public void Draw_CoreRefusesAFeature_GivesTheManagedPageWithAnInfo()
    {
        using var fake = new FakeNativeApi { RenderStatus = PsStatus.Unsupported, LastError = "render_page: sweep gradient is not implemented", Paints = true };
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = ConformanceScenes.Load("paint-sweep-transform").List;

        byte[] native = Draw(page, fake, sink);

        CollectionAssert.AreEqual(DrawManaged(page), native);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(DiagnosticCode.Parse("PS2604"), diagnostic.Code);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        StringAssert.Contains(diagnostic.Message, "sweep gradient");
    }

    [TestMethod]
    [Requirement("FR-NAT-055")]
    [Requirement("FR-NAT-062")]
    [DataRow("paint-sweep-transform")]
    [DataRow("composite-operator-xor")]
    [DataRow("effects-stack")]
    public void Draw_PageOfTheLastStories_IsDrawnByTheCore(string scene)
    {
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = ConformanceScenes.Load(scene).List;

        byte[] native = Draw(page, api, sink);

        Assert.AreEqual(PsStatus.Ok, api.Renders.Single().Status, api.Renders[0].Error);
        Assert.IsEmpty(sink.Diagnostics);
        CollectionAssert.AreEqual(DrawManaged(page), native);
    }

    /// <summary>A library built with <c>--features test-disable-sweep,test-disable-operators --target-dir target/unsupported</c> hands such pages back.</summary>
    [TestMethod]
    [DataRow("paint-sweep-transform", "the paint SweepGradient is not implemented")]
    [DataRow("composite-operator-xor", "operator")]
    public void Draw_LibraryWithoutTheFeature_GivesTheManagedPageWithAnInfo(string scene, string feature)
    {
        NativeApi library = LibraryWithoutFeatures();
        var api = new RecordingNativeApi(library);
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = ConformanceScenes.Load(scene).List;

        byte[] native = Draw(page, api, sink);

        Assert.AreEqual(PsStatus.Unsupported, api.Renders.Single().Status);
        CollectionAssert.AreEqual(DrawManaged(page), native);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(DiagnosticCode.Parse("PS2604"), diagnostic.Code);
        StringAssert.Contains(diagnostic.Message, feature);
    }

    [TestMethod]
    [Requirement("FR-RAS-239")]
    [DataRow(false)]
    [DataRow(true)]
    public void Draw_EffectAboveTheLimitInPoints_NeverAsksTheCoreAndReportsTheEffect(bool isInSubList)
    {
        using var fake = new FakeNativeApi { Paints = true };
        var sink = new CollectingDiagnosticsSink();
        RasterBackendOptions options = new() { Limits = new RasterLimits { MaxEffectRadiusPoints = 5f } };
        DisplayList page = isInSubList ? InSubList(5.5f) : Blurred(5.5f);

        byte[] native = Draw(page, fake, sink, options);

        Assert.AreEqual(0, fake.Renders);
        CollectionAssert.AreEqual(DrawManaged(page, options), native);
        Assert.AreEqual(DiagnosticCode.Parse("PS2502"), sink.Diagnostics.Single().Code);
        Assert.IsFalse(ManagedOnlyFeatures.IsNeeded(isInSubList ? InSubList(5f) : Blurred(5f), options.Limits, true));
    }

    [TestMethod]
    [Requirement("FR-RAS-239")]
    public void Draw_CoreCutARadius_GivesTheManagedPage()
    {
        using var fake = new FakeNativeApi { Paints = true, DegradedFlags = 1 };
        DisplayList page = Blurred(3f);

        CollectionAssert.AreEqual(DrawManaged(page), Draw(page, fake, new CollectingDiagnosticsSink()));

        Assert.AreEqual(1, fake.Renders);
    }

    [TestMethod]
    public void IsNeeded_AnotherLongestSide_OnlyForPagesWithTiles()
    {
        RasterLimits limits = new() { MaxRenderDimension = 100 };

        Assert.IsTrue(ManagedOnlyFeatures.IsNeeded(ConformanceScenes.Load("image-vector").List, limits, true));
        Assert.IsTrue(ManagedOnlyFeatures.IsNeeded(ConformanceScenes.All.Select(static info => ConformanceScenes.Load(info.Name).List).First(static page => page.Resources.Paints.AsSpan().ToArray().Any(static paint => paint is PatternPaint)), limits, true));
        Assert.IsFalse(ManagedOnlyFeatures.IsNeeded(ConformanceScenes.Load("paint-sweep-transform").List, limits, true));
        Assert.IsFalse(ManagedOnlyFeatures.IsNeeded(ConformanceScenes.Load("image-vector").List, new RasterLimits(), true));
    }

    /// <summary>The pixels that the core asks for are those of the managed rasterizer also when only the page has what the effect needs.</summary>
    [TestMethod]
    [Requirement("FR-NAT-029")]
    public void Draw_VectorImageWithAFillOverlay_IsDrawnByTheCore()
    {
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        DisplayList page = Overlaid();

        byte[] native = Draw(page, api, new CollectingDiagnosticsSink());

        Assert.AreEqual(PsStatus.Ok, api.Renders.Single().Status, api.Renders[0].Error);
        CollectionAssert.AreEqual(DrawManaged(page), native);
        Assert.IsTrue(native.AsSpan().IndexOfAnyExcept((byte)0) >= 0);
    }

    private static NativeApi LibraryWithoutFeatures()
    {
        string regular = NativeBuild.PathOrInconclusive(FilePath.GetFileName(ProbePlan.Create(null, AppContext.BaseDirectory, ProbePlatform.Current)[0]));
        string path = FilePath.Combine(FilePath.GetDirectoryName(regular)!, "..", "unsupported", "release", FilePath.GetFileName(regular));
        if (!File.Exists(path))
        {
            Assert.Inconclusive("Not built: " + FilePath.GetFullPath(path));
        }

        // Beside the library of the other tests: the binding loads one library per process.
        nint function = NativeLibrary.GetExport(NativeLibrary.Load(FilePath.GetFullPath(path)), "ps_get_api");
        Assert.AreEqual(PsStatus.Ok, Marshal.GetDelegateForFunctionPointer<GetApi>(function)(NativeApi.AbiMajorVersion, NativeApi.MinAbiMinorVersion, out nint table));
        return NativeApi.FromTable(table)!;
    }

    private static byte[] DrawManaged(DisplayList page, RasterBackendOptions? options = null)
    {
        using var engine = new ManagedRasterEngine(options ?? RasterBackendOptions.Default);
        return Draw(page, engine, DiagnosticsSinks.Null);
    }

    private static byte[] Draw(DisplayList page, INativeRenderApi api, IDiagnosticsSink sink, RasterBackendOptions? options = null)
    {
        using var backend = new NativeRasterBackend(new NativeRasterResources(api), options ?? RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer));
        return Draw(page, backend, sink);
    }

    private static byte[] Draw(DisplayList page, IRasterEngine engine, IDiagnosticsSink sink)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(sink), CancellationToken.None);
        int width = (int)page.PageSize.Width;
        int height = (int)page.PageSize.Height;
        using IRasterSurface surface = engine.RentSurface(width, height, budget);
        engine.Draw(page, surface, new RasterDrawParameters { Budget = budget }, CancellationToken.None);
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            surface.GetRow(y).CopyTo(pixels.AsSpan(y * width * 4));
        }

        return pixels;
    }

    private static PathId Box(DisplayListBuilder builder, float from, float to)
    {
        return builder.AddPath(new PathBuilder().MoveTo(new Vector2(from, from)).LineTo(new Vector2(to, from)).LineTo(new Vector2(to, to)).LineTo(new Vector2(from, to)).Close().ToPath());
    }

    private static void AddBlurred(DisplayListBuilder builder, float radius)
    {
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new BlurEffect(radius, true))));
        builder.FillPath(Box(builder, 20f, 40f), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))), FillRule.NonZero);
        builder.PopLayer();
    }

    private static DisplayList Blurred(float radius)
    {
        var builder = new DisplayListBuilder(new SizeF(60f, 60f));
        AddBlurred(builder, radius);
        return builder.Build();
    }

    private static DisplayList InSubList(float radius)
    {
        var builder = new DisplayListBuilder(new SizeF(60f, 60f));
        DisplayListBuilder content = builder.BeginSubList();
        AddBlurred(content, radius);
        builder.DrawList(content.EndSubList());
        return builder.Build();
    }

    private static DisplayList Overlaid()
    {
        var builder = new DisplayListBuilder(new SizeF(60f, 60f));
        PaintId overlay = builder.AddPaint(new SolidPaint(new ColorF(0f, 0.5f, 0f, 0.75f)));
        DisplayListBuilder content = builder.BeginSubList();
        content.FillPath(Box(content, 5f, 21.3f), content.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))), FillRule.NonZero);
        var effects = ImageEffectChain.Create(new FillOverlayImageEffect(overlay, BlendMode.Multiply));
        ImageId image = builder.AddImage(ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, content.EndSubList(), new SizeF(30f, 30f), effects: effects));
        builder.DrawImage(image, Matrix3x2.CreateScale(50f), new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, 1f);
        return builder.Build();
    }
}
