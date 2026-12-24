// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats;

/// <summary>The text-fit step of the save entry points (T12.10.04, FR-LYT-265, spec 12 section 6.13.4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-265")]
public sealed class SaveTextFitTests
{
    private const string StaleCode = "PS1110";

    private sealed class Fit(List<string> log) : ITextFitService
    {
        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            log.Add("fit:" + scope);
            return new TextFitReport(0, 0);
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class Signer(List<string> log) : ISignatureSigner
    {
        public void Sign(Stream package, IReadOnlyList<SignatureRequest> requests, PowerSharp.Packaging.Zip.ZipWriteOptions options, Stream output, OperationScope scope)
        {
            log.Add("sign");
            package.CopyTo(output);
        }
    }

    private static Presentation WithAutofitText()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.Zero, Length.Zero, Length.FromPoints(100), Length.FromPoints(30)), "text");
        shape.TextBody!.Properties.Autofit = new Autofit.Normal();
        return presentation;
    }

    private static SaveOptions Options(CollectingDiagnosticsSink sink, ITextFitService? fit = null)
    {
        return new SaveOptions { Layout = new LayoutServices { TextFit = fit }, Diagnostics = new DiagnosticsOptions { Sink = sink } };
    }

    [TestMethod]
    public async Task EveryEntryPoint_CallsTheServiceBeforeTheWriter()
    {
        var log = new List<string>();
        var writer = new FakePresentationWriter(DocumentFormat.Odp);
        var table = new FormatTable([], [writer]);
        var options = new SaveOptions { Layout = new LayoutServices { TextFit = new Fit(log), RecomputeAutofit = AutofitRecompute.Always } };
        using var presentation = Presentation.Create();
        DirectoryInfo folder = Directory.CreateTempSubdirectory();

        presentation.Save(new MemoryStream(), DocumentFormat.Odp, options, table);
        await presentation.SaveAsync(new MemoryStream(), DocumentFormat.Odp, options, table, CancellationToken.None);
        presentation.Save(Path.Combine(folder.FullName, "deck.odp"), options, table);
        folder.Delete(recursive: true);

        Assert.AreEqual("fit:Always|fit:Always|fit:Always", string.Join("|", log));
        Assert.AreEqual(3, writer.Calls.Count);
    }

    [TestMethod]
    public void ARefusedSave_DoesNotFit()
    {
        var log = new List<string>();
        using var presentation = Presentation.Create();
        using var password = SecretValue.FromChars("fit-test");
        presentation.Security.SetPassword(password);

        Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => presentation.Save(new MemoryStream(), DocumentFormat.PptxFlatXml, new SaveOptions { Layout = new LayoutServices { TextFit = new Fit(log) } }));

        Assert.IsEmpty(log);
    }

    [TestMethod]
    public void TheFit_IsDoneBeforeTheSignature()
    {
        var log = new List<string>();
        using var presentation = Presentation.Create();
        presentation.Security.Signatures.Signer = new Signer(log);
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));

        presentation.Save(new MemoryStream(), DocumentFormat.Pptx, new SaveOptions { Layout = new LayoutServices { TextFit = new Fit(log) } });

        Assert.AreEqual("fit:Dirty|sign", string.Join("|", log));
    }

    [TestMethod]
    public void StaleAutofitWithoutAService_ReportsPs1110Once()
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation presentation = WithAutofitText();

        presentation.Save(new MemoryStream(), DocumentFormat.Pptx, Options(sink));

        Assert.AreEqual(1, sink.Diagnostics.Count(diagnostic => diagnostic.Code.ToString() == StaleCode));
    }

    [TestMethod]
    public void AnUneditedDeck_ReportsNothingAndWritesTheSameBytes()
    {
        using var first = new MemoryStream();
        using (Presentation made = WithAutofitText())
        {
            made.Save(first, DocumentFormat.Pptx);
        }

        var sink = new CollectingDiagnosticsSink();
        using var loaded = Presentation.Load(new MemoryStream(first.ToArray()));
        using var again = new MemoryStream();

        loaded.Save(again, DocumentFormat.Pptx, Options(sink));

        CollectionAssert.AreEqual(first.ToArray(), again.ToArray());
        Assert.IsFalse(sink.Diagnostics.Any(diagnostic => diagnostic.Code.ToString() == StaleCode));
    }
}
