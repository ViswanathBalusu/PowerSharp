// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats;

#pragma warning disable CA1859 // The tests exercise the service contracts, not the concrete stubs.

/// <summary>Tests of the optional save-time layout services (T01.09.03, IR-ARC-008).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-008")]
public sealed class LayoutServicesTests
{
    /// <summary>The save-time service interfaces of spec 01 section 3.2 with the namespace the section assigns to each.</summary>
    private static readonly (Type Service, string Namespace)[] s_services =
    [
        (typeof(ITextFitService), "PowerSharp.Formats"),
        (typeof(ITableFitService), "PowerSharp.Formats"),
        (typeof(ISmartArtLayoutService), "PowerSharp.SmartArt"),
        (typeof(IChartSnapshotService), "PowerSharp.Formats"),
        (typeof(PowerSharp.Charts.IChartReadabilityScorer), "PowerSharp.Charts"),
        (typeof(IMathSnapshotService), "PowerSharp.Formats"),
        (typeof(IInkSnapshotService), "PowerSharp.Formats"),
        (typeof(IThumbnailService), "PowerSharp.Formats.Pptx"),
        (typeof(IFontEmbeddingService), "PowerSharp.Formats"),
        (typeof(IImageProcessingService), "PowerSharp.Pictures"),
        (typeof(IImageTranscoder), "PowerSharp.Pictures"),
    ];

    // ---- Writers query for a service ----

    [TestMethod]
    public void Writer_ServiceAbsent_RecordsStaleAndCallsNothing()
    {
        var writer = new LayoutAwareWriterStub();

        writer.Write(new Presentation(), new MemoryStream(), DocumentFormat.Pptx, new SaveOptions());

        AssertSingleEvent(writer, "stale");
    }

    [TestMethod]
    public void Writer_LayoutNone_RecordsStale()
    {
        var writer = new LayoutAwareWriterStub();

        writer.Write(new Presentation(), new MemoryStream(), DocumentFormat.Pptx, new SaveOptions { Layout = LayoutServices.None });

        AssertSingleEvent(writer, "stale");
    }

    [TestMethod]
    public void Writer_OnlyOtherServicesPresent_RecordsStale()
    {
        var writer = new LayoutAwareWriterStub();
        var options = new SaveOptions { Layout = new LayoutServices { Thumbnail = new FakeThumbnailService(), Images = new FakeImageService() } };

        writer.Write(new Presentation(), new MemoryStream(), DocumentFormat.Pptx, options);

        AssertSingleEvent(writer, "stale");
    }

    [TestMethod]
    public void Writer_ServicePresent_CallsItWithTheDefaultScope()
    {
        var writer = new LayoutAwareWriterStub();
        var fit = new FakeTextFitService();
        var presentation = new Presentation();

        writer.Write(presentation, new MemoryStream(), DocumentFormat.Pptx, new SaveOptions { Layout = new LayoutServices { TextFit = fit } });

        AssertSingleEvent(writer, "fitted:2");
        Assert.AreEqual(1, fit.ApplyCalls.Count);
        Assert.AreSame(presentation, fit.ApplyCalls[0].Presentation);
        Assert.AreEqual(AutofitRecompute.Dirty, fit.ApplyCalls[0].Scope);
    }

    [TestMethod]
    public void Writer_RecomputeAlways_PassesTheScopeToTheService()
    {
        var writer = new LayoutAwareWriterStub();
        var fit = new FakeTextFitService();
        var options = new SaveOptions { Layout = new LayoutServices { TextFit = fit, RecomputeAutofit = AutofitRecompute.Always } };

        writer.Write(new Presentation(), new MemoryStream(), DocumentFormat.Pptx, options);

        Assert.AreEqual(AutofitRecompute.Always, fit.ApplyCalls.Single().Scope);
    }

    [TestMethod]
    public void Writer_ServicePresent_DoesNotChangeThePresentationVersion()
    {
        var writer = new LayoutAwareWriterStub();
        var presentation = new Presentation();
        long before = presentation.Version;

        writer.Write(presentation, new MemoryStream(), DocumentFormat.Pptx, new SaveOptions { Layout = new LayoutServices { TextFit = new FakeTextFitService() } });

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public async Task Writer_ServicePresent_AsyncPathCallsTheServiceToo()
    {
        var writer = new LayoutAwareWriterStub();
        var fit = new FakeTextFitService();

        await writer.WriteAsync(new Presentation(), new MemoryStream(), DocumentFormat.Pptx, new SaveOptions { Layout = new LayoutServices { TextFit = fit } }, CancellationToken.None);

        Assert.AreEqual(1, fit.ApplyCalls.Count);
    }

    // ---- The record ----

    [TestMethod]
    public void LayoutServices_Reflection_HasOneNullableProperty_ForEveryServiceOfSpec01Section32()
    {
        PropertyInfo[] properties = typeof(LayoutServices).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var nullability = new NullabilityInfoContext();

        foreach ((Type service, _) in s_services)
        {
            PropertyInfo[] matches = properties.Where(property => property.PropertyType == service).ToArray();

            Assert.AreEqual(1, matches.Length, $"LayoutServices needs exactly one property of type {service.Name}.");
            Assert.AreEqual(NullabilityState.Nullable, nullability.Create(matches[0]).ReadState, matches[0].Name);
            Assert.IsNotNull(matches[0].SetMethod, matches[0].Name);
            Assert.IsTrue(matches[0].SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)), $"{matches[0].Name} must be init-only.");
        }
    }

    [TestMethod]
    public void LayoutServices_Reflection_HasNoServicePropertyBeyondTheListedInterfaces()
    {
        Type[] listed = s_services.Select(entry => entry.Service).ToArray();
        string[] unexpected = typeof(LayoutServices)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.PropertyType.IsInterface && !listed.Contains(property.PropertyType))
            .Select(property => property.Name)
            .ToArray();

        CollectionAssert.AreEqual(Array.Empty<string>(), unexpected);
    }

    [TestMethod]
    public void ServiceInterfaces_AreInTheNamespacesOfSpec01Section32_AndInTheCoreAssembly()
    {
        foreach ((Type service, string expectedNamespace) in s_services)
        {
            Assert.IsTrue(service.IsInterface, service.Name);
            Assert.IsTrue(service.IsPublic, service.Name);
            Assert.AreEqual(expectedNamespace, service.Namespace, service.Name);
            Assert.AreEqual(typeof(LayoutServices).Assembly, service.Assembly, service.Name);
        }
    }

    [TestMethod]
    public void ServiceInterfaces_AreAdvancedInEditors()
    {
        foreach ((Type service, _) in s_services)
        {
            System.ComponentModel.EditorBrowsableAttribute? attribute = service.GetCustomAttribute<System.ComponentModel.EditorBrowsableAttribute>();

            Assert.IsNotNull(attribute, service.Name);
            Assert.AreEqual(System.ComponentModel.EditorBrowsableState.Advanced, attribute.State, service.Name);
        }
    }

    [TestMethod]
    public void None_HasNoServiceAndDefaultsToTheDirtyScope()
    {
        LayoutServices none = LayoutServices.None;

        Assert.IsNull(none.TextFit);
        Assert.IsNull(none.SmartArt);
        Assert.IsNull(none.ChartSnapshot);
        Assert.IsNull(none.MathSnapshot);
        Assert.IsNull(none.InkSnapshot);
        Assert.IsNull(none.Thumbnail);
        Assert.IsNull(none.FontEmbedding);
        Assert.IsNull(none.Images);
        Assert.AreEqual(AutofitRecompute.Dirty, none.RecomputeAutofit);
        Assert.AreSame(none, LayoutServices.None);
        Assert.AreEqual(new LayoutServices(), none);
    }

    [TestMethod]
    public void With_OneService_CopiesAndLeavesTheOriginalUnchanged()
    {
        var fit = new FakeTextFitService();
        var images = new FakeImageService();
        LayoutServices original = new() { Images = images };

        LayoutServices copy = original with { TextFit = fit };

        Assert.AreSame(fit, copy.TextFit);
        Assert.AreSame(images, copy.Images);
        Assert.IsNull(original.TextFit);
        Assert.AreNotEqual(original, copy);
        Assert.AreEqual(copy, original with { TextFit = fit });
    }

    [TestMethod]
    public void RecomputeAutofit_UndefinedValue_IsRejectedWhenAssigned()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => _ = new LayoutServices { RecomputeAutofit = (AutofitRecompute)99 });

        Assert.AreEqual("RecomputeAutofit", thrown.ParamName);
    }

    [TestMethod]
    public void Validate_Defaults_AndFullSet_DoNotThrow()
    {
        LayoutServices.None.Validate();
        new LayoutServices
        {
            TextFit = new FakeTextFitService(),
            SmartArt = new FakeSmartArtService(),
            ChartSnapshot = new FakeChartService(),
            MathSnapshot = new FakeMathService(),
            InkSnapshot = new FakeInkService(),
            Thumbnail = new FakeThumbnailService(),
            FontEmbedding = new FakeFontService(),
            Images = new FakeImageService(),
            RecomputeAutofit = AutofitRecompute.Always,
        }.Validate();
    }

    // ---- SaveOptions.Layout ----

    [TestMethod]
    public void SaveOptions_Layout_DefaultsToNone_AndLayoutServicesAreOptional()
    {
        var options = new SaveOptions();

        Assert.AreSame(LayoutServices.None, options.Layout);
        Assert.IsNull(options.Layout.TextFit);
        Assert.IsNull(options.Layout.Images);
        options.Validate();
    }

    [TestMethod]
    public void SaveOptions_With_Layout_CopiesAndLeavesTheOriginalUnchanged()
    {
        var layout = new LayoutServices { TextFit = new FakeTextFitService() };
        var original = new SaveOptions();

        SaveOptions copy = original with { Layout = layout };

        Assert.AreSame(layout, copy.Layout);
        Assert.AreSame(LayoutServices.None, original.Layout);
        copy.Validate();
    }

    [TestMethod]
    public void SaveOptions_Validate_NullLayout_ThrowsArgumentExceptionNamingTheProperty()
    {
        var options = new SaveOptions { Layout = null! };

        ArgumentException thrown = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual("Layout", thrown.ParamName);
    }

    // ---- ITextFitService ----

    [TestMethod]
    public void ITextFitService_Measure_ReturnsTheMeasurementOfTheService()
    {
        ITextFitService service = new FakeTextFitService();

        TextFitMeasurement measurement = service.Measure(new TestNode("owner"), CancellationToken.None);

        Assert.IsTrue(measurement.Overflows);
        Assert.AreEqual(Ratio.FromPercent(80), measurement.FontScale);
        Assert.AreEqual(Ratio.FromPercent(10), measurement.LineSpacingReduction);
        Assert.AreEqual(new Length(914_400), measurement.RequiredHeight);
    }

    // ---- Stubs ----

    private static void AssertSingleEvent(LayoutAwareWriterStub writer, string expected)
    {
        Assert.AreEqual(1, writer.Events.Count);
        Assert.AreEqual(expected, writer.Events[0]);
    }

    private sealed class FakeTextFitService : ITextFitService
    {
        public List<(Presentation Presentation, AutofitRecompute Scope)> ApplyCalls { get; } = [];

        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            ApplyCalls.Add((presentation, scope));
            return new TextFitReport(BodiesExamined: 3, BodiesUpdated: 2);
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            return new TextFitMeasurement(true, Ratio.FromPercent(80), Ratio.FromPercent(10), new Length(914_400));
        }
    }

    private sealed class FakeSmartArtService : ISmartArtLayoutService
    {
        public SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct)
        {
            return new SmartArtLayoutResult(new SmartArtDrawing([]), [], []);
        }
    }

    private sealed class FakeChartService : IChartSnapshotService
    {
        public ReadOnlyMemory<byte> RenderPicture(PowerSharp.Charts.ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)
        {
            return default;
        }
    }

    private sealed class FakeMathService : IMathSnapshotService
    {
        public ReadOnlyMemory<byte> RenderPicture(Shape shape, int dotsPerInch, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeInkService : IInkSnapshotService
    {
        public InkSnapshot? RenderPicture(PowerSharp.Objects.InkShape ink, int dotsPerInch, CancellationToken cancellationToken)
        {
            return null;
        }
    }

    private sealed class FakeThumbnailService : IThumbnailService
    {
        public ValueTask<ReadOnlyMemory<byte>> RenderThumbnailAsync(Slide slide, ThumbnailRequest request, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeFontService : IFontEmbeddingService
    {
        public int Refresh(Presentation presentation, DiagnosticsReporter reporter, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class FakeImageService : IImageProcessingService
    {
        public ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>
    /// A writer stub that asks <see cref="SaveOptions.Layout"/> for the text-fit service: it records <c>stale</c>
    /// when the service is absent (the declared values are kept) and calls the service when it is present.
    /// </summary>
    private sealed class LayoutAwareWriterStub : IPresentationWriter
    {
        public List<string> Events { get; } = [];

        public IReadOnlyList<DocumentFormat> Formats { get; } = [DocumentFormat.Pptx];

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            ITextFitService? fit = options.Layout.TextFit;
            if (fit is null)
            {
                Events.Add("stale");
                return;
            }

            TextFitReport report = fit.Apply(presentation, options.Layout.RecomputeAutofit, CancellationToken.None);
            Events.Add($"fitted:{report.BodiesUpdated}");
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Write(presentation, stream, format, options);
            return ValueTask.CompletedTask;
        }
    }
}
