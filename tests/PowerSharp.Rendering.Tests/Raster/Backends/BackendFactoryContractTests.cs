// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-353")]
[Requirement("FR-ARC-080")]
public sealed class BackendFactoryContractTests
{
    private static readonly JsonSerializerOptions s_json = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    [TestMethod]
    public void TheFactory_GetsTheOptionsThatCarriedIt()
    {
        var factory = new FakeFactory(available: true, enabled: true);
        var backend = new RasterBackendOptions { Backends = RasterBackendRegistry.ManagedOnly.WithNative(factory) };
        using IRasterEngine engine = RasterBackendSelector.Select(new RasterOptions { BackendOptions = backend }, new DiagnosticsReporter(DiagnosticsSinks.Null));
        Assert.AreEqual(RasterBackendKind.Native, engine.Kind);
        Assert.AreSame(backend, factory.Given);
    }

    [TestMethod]
    public void TheRegistry_IsAValue()
    {
        var factory = new FakeFactory(true, true);
        Assert.AreSame(factory, RasterBackendRegistry.ManagedOnly.WithNative(factory).Native);
        Assert.IsNull(RasterBackendRegistry.ManagedOnly.Native);
        Assert.AreSame(RasterBackendRegistry.ManagedOnly, RasterBackendOptions.Default.Backends);
    }

    [TestMethod]
    public void TheJsonForm_HasNoBackendOptions()
    {
        string text = JsonSerializer.Serialize(new RasterOptions { BackendOptions = RasterBackendOptions.Default }, s_json);
        Assert.Contains("\"Backend\"", text);
        Assert.DoesNotContain("BackendOptions", text);
        Assert.DoesNotContain("IsFormatSet", text);
    }

    [TestMethod]
    public void TheLibrary_DoesNotReferenceTheNativePackage()
    {
        Assert.IsFalse(typeof(RasterOptions).Assembly.GetReferencedAssemblies().Any(static name => name.Name == "PowerSharp.Rendering.Native"));
    }
}
