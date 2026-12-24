// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Gate;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Loading;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Native.Tests.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Fallback;

/// <summary>
/// What a caller gets when the core cannot draw, with real libraries (T26.17.04, TR-NAT-009): the page of the managed rasterizer and a diagnostic that says why.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-NAT-009")]
[Requirement("FR-NAT-093")]
[Requirement("FR-NAT-094")]
public sealed class FallbackTests
{
    private const string Blurred = "effects-outer-shadow";

    [TestMethod]
    public void MissingLibrary_ReportsPs2601WithEveryPathAndDrawsManaged()
    {
        string folder = Path.Combine(Path.GetTempPath(), "powersharp-no-native-" + Guid.NewGuid().ToString("N"));
        string library = Path.Combine(folder, "nowhere", "powersharp_render.library");

        // Without the last candidate, the bare name: the default probing of the runtime could find a library that a test build put beside it.
        string[] candidates = [.. ProbePlan.Create(library, folder, ProbePlatform.Current).Where(Path.IsPathRooted)];
        var host = new NativeCoreHost(_ => new NativeLibraryLoader().Load(candidates), static () => throw new AssertFailedException("There is nothing to negotiate with."), [], "any");
        var sink = new CollectingDiagnosticsSink();

        byte[] drawn = Draw(host, sink, out RasterBackendKind kind);

        Assert.AreEqual(RasterBackendKind.Managed, kind);
        CollectionAssert.AreEqual(DrawManaged(), drawn);
        Diagnostic status = host.Load(library).Status.Diagnostics.Single();
        Assert.AreEqual(DiagnosticCode.Parse("PS2601"), status.Code);
        Assert.IsTrue(candidates.Length >= 3, string.Join("; ", candidates));
        Assert.AreEqual(library, candidates[0]);
        foreach (string candidate in candidates)
        {
            StringAssert.Contains(status.Message, candidate);
        }

        Assert.AreEqual(DiagnosticCode.Parse("PS2601"), sink.Diagnostics.Single().Code);
    }

    [TestMethod]
    public void LibraryOfAnotherAbi_ReportsPs2602WithBothVersionsAndDrawsManaged()
    {
        nint function = NativeBuild.VariantOrInconclusive("abi2");
        var host = new NativeCoreHost(
            static _ => new NativeLoadResult(1, [], null),
            () => NativeCoreHost.Outcome(NativeApi.TryCreateFrom(function, out PsStatus status, out string? failure, out string? offered), status, failure, offered),
            [],
            "any");

        byte[] drawn = Draw(host, new CollectingDiagnosticsSink(), out RasterBackendKind kind);

        Assert.AreEqual(RasterBackendKind.Managed, kind);
        CollectionAssert.AreEqual(DrawManaged(), drawn);
        Diagnostic diagnostic = host.Load(null).Status.Diagnostics.Single();
        Assert.AreEqual(DiagnosticCode.Parse("PS2602"), diagnostic.Code);
        StringAssert.Contains(diagnostic.Message, "binding ABI 1.0");
        StringAssert.Contains(diagnostic.Message, "ABI 2.0");
    }

    [TestMethod]
    public void OptionsThatTheCoreRefuses_ReportPs2603AndDrawManaged()
    {
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        var sink = new CollectingDiagnosticsSink();

        // CreateFactory refuses 65 threads before the core sees them, so the backend is made without it.
        var backend = new NativeRasterBackend(new NativeRasterResources(api), RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer, MaxThreads: 65));
        byte[] drawn = EngineDrawing.Draw(Page(), backend, sink);

        CollectionAssert.AreEqual(DrawManaged(), drawn);
        Assert.IsEmpty(api.Renders);
        Assert.AreEqual(DiagnosticCode.Parse("PS2603"), sink.Diagnostics.Single().Code);
    }

    [TestMethod]
    public void LibraryWithoutTheBlur_ReportsPs2604AsInfoAndDrawsManaged()
    {
        var api = new RecordingNativeApi(NativeBuild.VariantApiOrInconclusive("unsupported"));
        var sink = new CollectingDiagnosticsSink();

        byte[] drawn = EngineDrawing.Draw(Page("effects-blur"), Backend(api), sink);

        CollectionAssert.AreEqual(DrawManaged("effects-blur"), drawn);
        Assert.AreEqual(PsStatus.Unsupported, api.Renders.Single().Status);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual(DiagnosticCode.Parse("PS2604"), diagnostic.Code);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
    }

    [TestMethod]
    [Requirement("FR-NAT-030")]
    [DataRow("composite-blend-modes")]
    [DataRow(Blurred)]
    [DataRow("composite-groups-isolation")]
    public void CancelledRender_ThrowsWithinTenMilliseconds(string scene)
    {
        INativeRenderApi api = NativeBuild.ApiOrInconclusive();
        DisplayList page = Page(scene);
        List<double> delays = [];

        // The best of several, because another process may hold the processor in any one of them.
        for (int attempt = 0; attempt < 12 && delays.DefaultIfEmpty(double.MaxValue).Min() > 10; attempt++)
        {
            if (CancelledAfter(api, page, 2 + attempt) is { } delay)
            {
                delays.Add(delay);
            }
        }

        Assert.IsNotEmpty(delays, "Every render ended before it was cancelled.");
        Assert.IsLessThanOrEqualTo(10.0, delays.Min(), $"milliseconds: {string.Join(' ', delays)}");
    }

    // The milliseconds from the cancellation to the exception; null when the page was finished before.
    private static double? CancelledAfter(INativeRenderApi api, DisplayList page, int milliseconds)
    {
        using var source = new CancellationTokenSource();
        long cancelled = 0;
        using var timer = new Timer(
            _ =>
            {
                Volatile.Write(ref cancelled, Stopwatch.GetTimestamp());
                source.Cancel();
            },
            null,
            milliseconds,
            Timeout.Infinite);
        try
        {
            _ = EngineDrawing.Draw(page, Backend(api), scale: 6f, cancellation: source.Token);
            return null;
        }
        catch (OperationCanceledException exception)
        {
            Assert.AreEqual(source.Token, exception.CancellationToken);
            return Stopwatch.GetElapsedTime(Volatile.Read(ref cancelled)).TotalMilliseconds;
        }
    }

    // As a render with RasterBackendKind.Native chooses its engine.
    private static byte[] Draw(NativeCoreHost host, CollectingDiagnosticsSink sink, out RasterBackendKind kind)
    {
        var factory = new NativeRasterBackendFactory(host, new NativeBackendOptions(NativeMode.Prefer));
        var options = new RasterOptions
        {
            Backend = RasterBackendKind.Native,
            BackendOptions = RasterBackendOptions.Default with { Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) },
        };
        IRasterEngine engine = RasterBackendSelector.Select(options, new DiagnosticsReporter(sink));
        kind = engine.Kind;
        return EngineDrawing.Draw(Page(), engine, sink);
    }

    private static byte[] DrawManaged(string scene = Blurred)
    {
        return EngineDrawing.Draw(Page(scene), new ManagedRasterEngine(RasterBackendOptions.Default));
    }

    private static NativeRasterBackend Backend(INativeRenderApi api)
    {
        return new NativeRasterBackend(new NativeRasterResources(api), RasterBackendOptions.Default, new NativeBackendOptions(NativeMode.Prefer));
    }

    private static DisplayList Page(string scene = Blurred)
    {
        return ConformanceScenes.Load(scene).List;
    }
}
