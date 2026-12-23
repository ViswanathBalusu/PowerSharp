// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Backends;
using PowerSharp.Rendering.Tests.Raster.Output;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-353")]
public sealed class RasterBackendTelemetryTests
{
    [TestMethod]
    [Requirement("FR-ARC-085")]
    public void AManagedRender_HasASpanWithTheBackendAndTheSimdWidth()
    {
        List<Activity> spans = [];
        using var parent = new Activity("telemetry test");
        _ = parent.Start();
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == PowerSharpTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                // Tests run side by side: only the spans below the one of this test count.
                if (activity.ParentSpanId == parent.SpanId)
                {
                    lock (spans)
                    {
                        spans.Add(activity);
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        var options = new RasterOptions { BackendOptions = new RasterBackendOptions { ForcedSimdWidth = 0 } };

        using RenderedImage image = new ManagedRasterBackend(options.BackendOptions).Render(Page(), options);

        Activity span = spans.Single(static activity => activity.OperationName == PowerSharpTelemetry.SpanNames.RenderPage);
        Assert.AreEqual("managed", span.GetTagItem(PowerSharpTelemetry.TagNames.Backend));
        Assert.AreEqual(0, span.GetTagItem("powersharp.render.simd_width"));
        Assert.AreEqual(RasterBackendKind.Managed, image.Backend);
    }

    [TestMethod]
    [DataRow(RasterBackendKind.Native, false, "native no_factory")]
    [DataRow(RasterBackendKind.Native, true, "native unavailable")]
    [DataRow(RasterBackendKind.Auto, true, "auto unavailable")]
    [DataRow(RasterBackendKind.Auto, false, "")]
    [DataRow(RasterBackendKind.Managed, true, "")]
    public void AFallback_IsCounted(RasterBackendKind kind, bool supplied, string expected)
    {
        List<string> counted = [];
        int thread = Environment.CurrentManagedThreadId;
        using var listener = new MeterListener
        {
            InstrumentPublished = static (instrument, listener) =>
            {
                if (instrument.Name == PowerSharpTelemetry.InstrumentNames.NativeFallbacks)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            if (Environment.CurrentManagedThreadId == thread)
            {
                counted.Add(string.Join(' ', tags.ToArray().Select(static tag => tag.Value)));
            }
        });
        listener.Start();
        RasterBackendRegistry backends = supplied
            ? RasterBackendRegistry.ManagedOnly.WithNative(new FakeFactory(available: false, enabled: true))
            : RasterBackendRegistry.ManagedOnly;
        var options = new RasterOptions { Backend = kind, BackendOptions = new RasterBackendOptions { Backends = backends } };

        using IRasterEngine engine = RasterBackendSelector.Select(options, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        Assert.AreEqual(expected, string.Join(';', counted));
        Assert.AreEqual(RasterBackendKind.Managed, engine.Kind);
    }

    private static DisplayList Page()
    {
        return OutputPages.Page(20f, 10f, new ColorF(0f, 0f, 1f, 1f), (new RectangleF(0f, 0f, 10f, 10f), new ColorF(1f, 0f, 0f, 1f)));
    }
}
