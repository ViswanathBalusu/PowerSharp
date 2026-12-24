// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Gate;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NativeRenderCoreTests
{
    private const ulong Sse2 = 1;
    private const ulong Avx2 = 4;

    private static readonly NativeNegotiation s_ok = new(PsStatus.Ok, Version: "0.1.0+abi.1.0", AbiMajor: 1, CpuFeatures: Sse2 | Avx2);

    [TestMethod]
    [Requirement("FR-NAT-098")]
    [DataRow(NativeMode.Disabled, true, true, false, 0)]
    [DataRow(NativeMode.Prefer, true, false, true, 1)]
    [DataRow(NativeMode.Prefer, false, true, false, 1)]
    [DataRow(NativeMode.Auto, true, false, false, 1)]
    [DataRow(NativeMode.Auto, true, true, true, 1)]
    [DataRow(NativeMode.Auto, false, true, false, 1)]
    public void Uses_ModeLoadAndGate(NativeMode mode, bool present, bool gated, bool used, int loads)
    {
        var loader = new FakeLoader(present);
        NativeCoreHost host = Host(loader, s_ok, gated ? [new GateEntry("win-x64", Avx2)] : []);

        Assert.AreEqual(used, host.Uses(new NativeBackendOptions(mode)));
        Assert.AreEqual(loads, loader.Calls);
    }

    // RasterOptions.Backend goes first: Managed never asks the factory, Native uses the core whenever it loads, and Auto leaves the choice to the mode.
    [TestMethod]
    [Requirement("FR-NAT-098")]
    [DataRow(RasterBackendKind.Managed, NativeMode.Auto, true, true, false, 0)]
    [DataRow(RasterBackendKind.Managed, NativeMode.Prefer, true, true, false, 0)]
    [DataRow(RasterBackendKind.Managed, NativeMode.Disabled, true, true, false, 0)]
    [DataRow(RasterBackendKind.Native, NativeMode.Auto, true, false, true, 1)]
    [DataRow(RasterBackendKind.Native, NativeMode.Prefer, true, false, true, 1)]
    [DataRow(RasterBackendKind.Native, NativeMode.Disabled, true, true, false, 0)]
    [DataRow(RasterBackendKind.Native, NativeMode.Prefer, false, true, false, 1)]
    [DataRow(RasterBackendKind.Auto, NativeMode.Auto, true, false, false, 1)]
    [DataRow(RasterBackendKind.Auto, NativeMode.Auto, true, true, true, 1)]
    [DataRow(RasterBackendKind.Auto, NativeMode.Prefer, true, false, true, 1)]
    [DataRow(RasterBackendKind.Auto, NativeMode.Prefer, false, false, false, 1)]
    [DataRow(RasterBackendKind.Auto, NativeMode.Disabled, true, true, false, 0)]
    public void Select_BackendAndMode_ChooseTheEngine(RasterBackendKind kind, NativeMode mode, bool present, bool gated, bool isNative, int loads)
    {
        var loader = new FakeLoader(present);
        using var api = new FakeNativeApi();
        NativeCoreHost host = Host(loader, s_ok with { Api = api }, gated ? [new GateEntry("win-x64", Avx2)] : []);
        var options = new RasterOptions
        {
            Backend = kind,
            BackendOptions = RasterBackendOptions.Default with
            {
                Backends = RasterBackendRegistry.ManagedOnly.WithNative(new NativeRasterBackendFactory(host, new NativeBackendOptions(mode))),
            },
        };

        for (int render = 0; render < 2; render++)
        {
            using IRasterEngine engine = RasterBackendSelector.Select(options, new DiagnosticsReporter(DiagnosticsSinks.Null));
            Assert.AreEqual(isNative ? RasterBackendKind.Native : RasterBackendKind.Managed, engine.Kind);
        }

        Assert.AreEqual(loads, loader.Calls);
    }

    [TestMethod]
    [Requirement("FR-NAT-099")]
    public void Load_Success_ReportsVersionFeaturesAndPs2605WhileTheGateIsClosed()
    {
        NativeCoreStatus status = Host(new FakeLoader(true), s_ok, []).Load("x").Status;

        Assert.IsTrue(status.Loaded);
        Assert.AreEqual("0.1.0+abi.1.0", status.Version);
        Assert.AreEqual(1, status.AbiMajor);
        Assert.AreEqual(0, status.AbiMinor);
        Assert.AreEqual(Sse2 | Avx2, status.CpuFeatures);
        Assert.IsFalse(status.EnabledByGate);
        Assert.AreEqual(DiagnosticCode.Parse("PS2605"), status.Diagnostics.Single().Code);
    }

    [TestMethod]
    [Requirement("FR-NAT-093")]
    [DataRow(false, 0, "PS2601")]
    [DataRow(true, -2, "PS2602")]
    [DataRow(true, -10, "PS2601")]
    public void Load_Failure_ReportsTheCodeAndIsNotAvailable(bool present, int negotiation, string code)
    {
        var outcome = new NativeNegotiation((PsStatus)negotiation, "no entry point");

        NativeCoreStatus status = Host(new FakeLoader(present), outcome, []).Load(null).Status;

        Assert.IsFalse(status.Loaded);
        Assert.IsNull(status.Version);
        Assert.AreEqual(DiagnosticCode.Parse(code), status.Diagnostics.Single().Code);
    }

    [TestMethod]
    [Requirement("FR-NAT-099")]
    public void Load_EightThreads_LoadsOnce()
    {
        var loader = new FakeLoader(true);
        NativeCoreHost host = Host(loader, s_ok, []);
        var results = new NativeCore[8];

        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i => results[i] = host.Load(null));

        Assert.AreEqual(1, loader.Calls);
        Assert.IsTrue(results.All(result => ReferenceEquals(result, results[0])));
    }

    [TestMethod]
    [Requirement("FR-NAT-098")]
    [DataRow(0, null)]
    [DataRow(65, null)]
    [DataRow(null, 0L)]
    [DataRow(null, -1L)]
    public void Validate_OutOfRange_Throws(int? threads, long? budget)
    {
        var options = new NativeBackendOptions(MaxThreads: threads, MemoryBudgetBytes: budget);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(options.Validate);
    }

    [TestMethod]
    [Requirement("FR-NAT-098")]
    public void Validate_BoundsAndDefaults_Pass()
    {
        new NativeBackendOptions().Validate();
        new NativeBackendOptions(MaxThreads: 1, MemoryBudgetBytes: 1).Validate();
        new NativeBackendOptions(MaxThreads: 64).Validate();
    }

    [TestMethod]
    [Requirement("FR-NAT-099")]
    public void Status_InThisProcess_IsStableAndNeverThrows()
    {
        NativeCoreStatus status = NativeRenderCore.Status;

        Assert.AreSame(status, NativeRenderCore.Status);
        Assert.AreEqual(status.Loaded, NativeRenderCore.IsAvailable);
        Assert.IsFalse(status.EnabledByGate, "the gate table is empty until S26.15");
    }

    private static NativeCoreHost Host(FakeLoader loader, NativeNegotiation negotiation, IReadOnlyList<GateEntry> gate)
    {
        return new NativeCoreHost(loader.Load, () => negotiation, gate, "win-x64");
    }

    private sealed class FakeLoader(bool present)
    {
        private int _calls;

        public int Calls => _calls;

        public NativeLoadResult Load(string? libraryPath)
        {
            Interlocked.Increment(ref _calls);
            Diagnostic? diagnostic = present
                ? null
                : new Diagnostic
                {
                    Code = DiagnosticCode.Parse("PS2601"),
                    Severity = DiagnosticSeverity.Info,
                    Category = DiagnosticCategory.UnexpectedContent,
                    Message = "missing",
                };
            return new NativeLoadResult(present ? 1 : 0, [], diagnostic);
        }
    }
}
