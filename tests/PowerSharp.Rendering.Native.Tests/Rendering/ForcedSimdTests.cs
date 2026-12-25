// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

/// <summary>The kernels that <c>PS_NATIVE_FORCE_SIMD</c> names (T26.11.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize] // The switch and the variable hold for the process.
[Requirement("FR-NAT-152")]
public sealed class ForcedSimdTests
{
    [TestMethod]
    [DataRow("scalar")]
    [DataRow("neon")]
    [DataRow("nonsense")]
    public void Rent_WithoutTheSwitch_IgnoresTheVariable(string level)
    {
        using var scope = new SimdScope(level, isAllowed: false);

        Assert.AreEqual(0U, RentedOverride());
    }

    [TestMethod]
    [DataRow(null, 0U)]
    [DataRow("", 0U)]
    [DataRow("scalar", 1U)]
    [DataRow("sse41", 2U)]
    [DataRow("avx2", 3U)]
    [DataRow("avx512", 4U)]
    [DataRow("neon", 5U)]
    [DataRow("NEON", ForcedSimd.Unknown)]
    public void Rent_WithTheSwitch_PassesTheVariable(string? level, uint expected)
    {
        using var scope = new SimdScope(level);

        Assert.AreEqual(expected, RentedOverride());
    }

    [TestMethod]
    [Requirement("FR-NAT-093")]
    [DataRow(false)]
    [DataRow(true)]
    public void Draw_LevelThatTheLibraryLacks_FallsBackWithPs2603(bool isUnknown)
    {
        using var scope = new SimdScope(isUnknown ? "nonsense" : SimdScope.Foreign);
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = ConformanceScenes.Load("effects-stack").List;

        byte[] drawn = EngineDrawing.Draw(page, new NativeRasterBackend(new NativeRasterResources(api), RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer)), sink);

        Assert.IsEmpty(api.Renders);
        Assert.AreEqual(DiagnosticCode.Parse("PS2603"), sink.Diagnostics.Single().Code);
        CollectionAssert.AreEqual(EngineDrawing.Draw(page, new ManagedRasterEngine(RasterBackendOptions.Default)), drawn);
    }

    [TestMethod]
    [Requirement("FR-NAT-151")]
    [DataRow(0UL, "scalar")]
    [DataRow(0b0001UL, "scalar")]
    [DataRow(0b0011UL, "scalar,sse41")]
    [DataRow(0b1111UL, "scalar,sse41,avx2")]
    [DataRow(1UL << 16, "scalar,neon")]
    public void Available_BitsOfTheCore_NamesEveryPathToCompare(ulong features, string expected)
    {
        Assert.AreEqual(expected, string.Join(',', SimdScope.Available(features)));
    }

    [TestMethod]
    [Requirement("FR-NAT-152")]
    [DataRow("scalar")]
    [DataRow("sse41")]
    [DataRow("avx2")]
    [DataRow("neon")]
    public void Render_LevelOfTheProcessor_IsAccepted(string level)
    {
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        if (!SimdScope.Available(NativeRenderCore.Status.CpuFeatures).Contains(level))
        {
            Assert.Inconclusive($"This processor has no {level}.");
        }

        using var scope = new SimdScope(level);
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = ConformanceScenes.Load("effects-stack").List;

        _ = EngineDrawing.Draw(page, new NativeRasterBackend(new NativeRasterResources(api), RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer)), sink);

        Assert.IsNotEmpty(api.Renders);
        Assert.IsEmpty(sink.Diagnostics);
    }

    private static uint RentedOverride()
    {
        var store = new OptionsStore();
        using var pool = new ContextPool(store, static _ => default);
        _ = pool.Rent(1f, out NativeContext? context);
        pool.Return(context!);
        return store.Options.SimdOverride;
    }

    private sealed class OptionsStore : INativeContextStore
    {
        public PsContextOptions Options { get; private set; }

        public PsStatus CreateContext(PsContextOptions options, out nint context)
        {
            Options = options;
            context = 1;
            return PsStatus.Ok;
        }

        public void DestroyContext(nint context)
        {
        }
    }
}
