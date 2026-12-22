// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Tests.Raster.Output;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Backends;

// A native backend in the state that a test gives it, which counts every use.
internal sealed class FakeFactory(bool available, bool enabled) : IRasterBackendFactory
{
    internal int Uses { get; private set; }

    internal RasterBackendOptions? Given { get; private set; }

    public RasterBackendKind Kind => RasterBackendKind.Native;

    public bool IsAvailable => Count(available);

    public bool IsEnabledForCurrentPlatform => Count(enabled);

    public string? UnavailableReason => available ? null : "wrong\ninterface version";

    public IRasterEngine CreateEngine(RasterBackendOptions options)
    {
        Given = options;
        Uses++;
        return new FakeEngine();
    }

    private bool Count(bool value)
    {
        Uses++;
        return value;
    }
}

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-353")]
public sealed class RasterBackendSelectorTests
{
    private static (RasterBackendKind Kind, string? Message) Select(RasterBackendKind kind, FakeFactory? factory)
    {
        RasterBackendRegistry backends = factory is null ? RasterBackendRegistry.ManagedOnly : RasterBackendRegistry.ManagedOnly.WithNative(factory);
        var sink = new CollectingDiagnosticsSink();
        var options = new RasterOptions { Backend = kind, BackendOptions = new RasterBackendOptions { Backends = backends } };
        using IRasterEngine engine = RasterBackendSelector.Select(options, new DiagnosticsReporter(sink));
        Diagnostic? diagnostic = sink.Diagnostics.SingleOrDefault();
        Assert.IsTrue(diagnostic is null || diagnostic.Code.ToString() == "PS2601");
        return (engine.Kind, diagnostic?.Message);
    }

    [TestMethod]
    [DataRow(RasterBackendKind.Auto, true, true, true)]
    [DataRow(RasterBackendKind.Auto, true, false, false)]
    [DataRow(RasterBackendKind.Auto, false, true, false)]
    [DataRow(RasterBackendKind.Auto, false, false, false)]
    [DataRow(RasterBackendKind.Managed, true, true, false)]
    [DataRow(RasterBackendKind.Managed, false, false, false)]
    [DataRow(RasterBackendKind.Native, true, true, true)]
    [DataRow(RasterBackendKind.Native, true, false, true)]
    [DataRow(RasterBackendKind.Native, false, true, false)]
    [DataRow(RasterBackendKind.Native, false, false, false)]
    public void WithAFactory(RasterBackendKind kind, bool available, bool enabled, bool native)
    {
        var factory = new FakeFactory(available, enabled);
        (RasterBackendKind used, string? message) = Select(kind, factory);

        Assert.AreEqual(native ? RasterBackendKind.Native : RasterBackendKind.Managed, used);
        if (kind == RasterBackendKind.Native && !available)
        {
            Assert.Contains("Reason: wrong", message!);
            Assert.DoesNotContain("\n", message!);
        }
        else
        {
            Assert.IsNull(message);
        }

        if (kind == RasterBackendKind.Managed)
        {
            Assert.AreEqual(0, factory.Uses);
        }
    }

    [TestMethod]
    [DataRow(RasterBackendKind.Auto, false)]
    [DataRow(RasterBackendKind.Managed, false)]
    [DataRow(RasterBackendKind.Native, true)]
    public void WithoutAFactory(RasterBackendKind kind, bool reported)
    {
        (RasterBackendKind used, string? message) = Select(kind, null);
        Assert.AreEqual(RasterBackendKind.Managed, used);
        Assert.AreEqual(reported, message?.EndsWith("Reason: no native factory supplied", System.StringComparison.Ordinal) ?? false);
    }
}
