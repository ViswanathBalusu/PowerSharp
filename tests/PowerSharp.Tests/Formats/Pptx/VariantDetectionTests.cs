// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using FlatOpcBuilder = PowerSharp.Testing.Builders.FlatOpcBuilder;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the detection of the PPTX variant and of the source format (spec 21 FR-PPTX-001, FR-PPTX-004, T21.05.01): the content type of the main part chooses the
/// <see cref="DocumentFormat"/> of the six variants, a flat OPC document is <see cref="DocumentFormat.PptxFlatXml"/>, an extension that disagrees with the content type
/// loses and is reported as PS2118 (info), and a package of another kind of document throws <see cref="UnsupportedFormatException"/>. The packages are built in memory with
/// the independent builders; the content types and the expected formats are written out by hand from section 5.1 of the spec.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-001")]
[Requirement("FR-PPTX-004")]
public sealed class VariantDetectionTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Main = "/ppt/presentation.xml";
    private const string PmlNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string MainXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:presentation xmlns:p=\"" + PmlNamespace + "\"/>";
    private const string WordDocument = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";

    // Section 5.1 of the spec, written out in full and not built from the code under test.
    private static readonly (string ContentType, DocumentFormat Format)[] s_variants =
    [
        ("application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", DocumentFormat.Pptx),
        ("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", DocumentFormat.Pptm),
        ("application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml", DocumentFormat.Ppsx),
        ("application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml", DocumentFormat.Ppsm),
        ("application/vnd.openxmlformats-officedocument.presentationml.template.main+xml", DocumentFormat.Potx),
        ("application/vnd.ms-powerpoint.template.macroEnabled.main+xml", DocumentFormat.Potm),
    ];

    // ---- the six variants -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Detect_EachOfTheSixVariants_ChoosesItsFormatWithoutDiagnostics()
    {
        foreach ((string contentType, DocumentFormat expected) in s_variants)
        {
            using var run = Run.Of(Zip(contentType));

            (DocumentFormat source, _) = run.Detect(DocumentFormat.Unknown);

            Assert.AreEqual(expected, source, contentType);
            run.Sink.AssertNone();
            Assert.AreEqual(0, run.Repairs.Count, contentType);
        }
    }

    [TestMethod]
    public void Detect_ExtensionThatMatchesTheContentType_ReportsNothing()
    {
        foreach ((string contentType, DocumentFormat expected) in s_variants)
        {
            using var run = Run.Of(Zip(contentType));

            (DocumentFormat source, _) = run.Detect(expected);

            Assert.AreEqual(expected, source, contentType);
            run.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Detect_ContentTypeSpelling_IgnoresCaseParametersAndSpaces()
    {
        string[] spellings =
        [
            "APPLICATION/VND.MS-POWERPOINT.TEMPLATE.MACROENABLED.MAIN+XML",
            "application/vnd.ms-powerpoint.template.macroEnabled.main+xml; charset=utf-8",
            "application/vnd.ms-powerpoint.template.macroEnabled.main+xml ;q=1",
        ];
        foreach (string spelling in spellings)
        {
            using var run = Run.Of(Zip(spelling));

            (DocumentFormat source, _) = run.Detect(DocumentFormat.Unknown);

            Assert.AreEqual(DocumentFormat.Potm, source, spelling);
        }
    }

    // ---- renamed files: the content type wins and PS2118 is reported --------------------------------------------------------------------

    [TestMethod]
    public void Detect_RenamedFile_ContentTypeWinsAndReportsVariantMismatchOnTheMainPart()
    {
        // Every variant, with the extension of every other variant: 30 renamed files.
        foreach ((string contentType, DocumentFormat contentFormat) in s_variants)
        {
            foreach ((_, DocumentFormat named) in s_variants)
            {
                if (named == contentFormat)
                {
                    continue;
                }

                using var run = Run.Of(Zip(contentType));

                (DocumentFormat source, _) = run.Detect(named);

                string label = contentFormat + " named as " + named;
                Assert.AreEqual(contentFormat, source, label);
                Diagnostic diagnostic = run.Sink.Only("PS2118");
                Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity, label);
                Assert.AreEqual(Main, diagnostic.Location?.PartName, label);
                LoadRepair repair = Assert.ContainsSingle(run.Repairs.Snapshot());
                Assert.AreEqual("PS2118", repair.Code.ToString(), label);
                Assert.AreEqual("VariantMismatch", repair.Name, label);
                Assert.IsFalse(repair.StrictFails, "PS2118 does not fail under Strict: " + label);
            }
        }
    }

    [TestMethod]
    public void Detect_ZipPackageNamedAsFlatXml_ContentTypeWinsAndReportsVariantMismatch()
    {
        using var run = Run.Of(Zip(s_variants[2].ContentType));

        (DocumentFormat source, _) = run.Detect(DocumentFormat.PptxFlatXml);

        Assert.AreEqual(DocumentFormat.Ppsx, source);
        run.Sink.Only("PS2118");
    }

    [TestMethod]
    public void Detect_RequestedFormatOfAnotherFamilyOrNone_ReportsNothingAndTheContentDecides()
    {
        foreach (DocumentFormat requested in new[] { DocumentFormat.Unknown, DocumentFormat.Ppt, DocumentFormat.Odp })
        {
            using var run = Run.Of(Zip(s_variants[3].ContentType));

            (DocumentFormat source, _) = run.Detect(requested);

            Assert.AreEqual(DocumentFormat.Ppsm, source, requested.ToString());
            run.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Detect_SameRenamedFileTwice_ReportsOnePerPart()
    {
        using var run = Run.Of(Zip(s_variants[0].ContentType));
        using OpcPackage package = run.Open();
        OpcPart main = PptxReader.FindMainPart(package, run.Scope.Diagnostics);
        PptxVariant? variant = PptxReader.CheckMainContentType(main, run.Scope.Diagnostics);

        PptxReader.ResolveSourceFormat(package.Format, variant, main.Name.Value, DocumentFormat.Potx, run.Repairs);
        PptxReader.ResolveSourceFormat(package.Format, variant, main.Name.Value, DocumentFormat.Potx, run.Repairs);

        run.Sink.Only("PS2118");
        Assert.AreEqual(2, Assert.ContainsSingle(run.Repairs.Snapshot()).Occurrences);
    }

    // ---- a main content type that names no variant --------------------------------------------------------------------------------------

    [TestMethod]
    public void Detect_GenericMainContentType_KeepsTheRequestedVariantWithoutPs2118()
    {
        // Dispatch by relationship type repairs the content type later (PS2101, PS2102); nothing disagrees with the extension here.
        foreach ((_, DocumentFormat requested) in s_variants)
        {
            using var run = Run.Of(Zip("application/xml"));

            (DocumentFormat source, PptxVariant? variant) = run.Detect(requested);

            Assert.IsNull(variant, requested.ToString());
            Assert.AreEqual(requested, source, requested.ToString());
            run.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Detect_GenericMainContentTypeAndNoRequestedVariant_IsPptx()
    {
        foreach (DocumentFormat requested in new[] { DocumentFormat.Unknown, DocumentFormat.Ppt })
        {
            using var run = Run.Of(Zip("application/octet-stream"));

            (DocumentFormat source, _) = run.Detect(requested);

            Assert.AreEqual(DocumentFormat.Pptx, source, requested.ToString());
            run.Sink.AssertNone();
        }
    }

    // ---- flat OPC ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Detect_FlatOpcOfAnyVariant_IsPptxFlatXml()
    {
        foreach ((string contentType, _) in s_variants)
        {
            using var run = Run.Of(Flat(contentType));

            (DocumentFormat source, PptxVariant? variant) = run.Detect(DocumentFormat.PptxFlatXml);

            Assert.AreEqual(PackageFormat.FlatOpc, run.PackageFormat, contentType);
            Assert.AreEqual(DocumentFormat.PptxFlatXml, source, contentType);
            Assert.AreEqual(contentType, variant?.MainContentType, "The variant of the main part is still told: " + contentType);
            run.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Detect_FlatOpcNamedAsAVariant_ContentWinsAndReportsVariantMismatch()
    {
        using var run = Run.Of(Flat(s_variants[0].ContentType));

        (DocumentFormat source, _) = run.Detect(DocumentFormat.Pptx);

        Assert.AreEqual(DocumentFormat.PptxFlatXml, source);
        Assert.AreEqual(Main, run.Sink.Only("PS2118").Location?.PartName);
    }

    // ---- another kind of document -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Detect_WordProcessingPackage_ThrowsUnsupportedFormatAndChoosesNoFormat()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "word/document.xml");
        builder.AddPart("/word/document.xml", WordDocument, "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"/>");
        foreach (DocumentFormat requested in new[] { DocumentFormat.Unknown, DocumentFormat.Pptx, DocumentFormat.Potm })
        {
            using var run = Run.Of(builder.Build());

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Detect(requested), requested.ToString());

            Assert.Contains(WordDocument, exception.Message, requested.ToString());
            Assert.AreEqual(0, run.Repairs.Count, "No PS2118 for a package that is not a presentation.");
        }
    }

    [TestMethod]
    public void Detect_WorkbookAndDiagramPackages_ThrowUnsupportedFormat()
    {
        string[] others =
        [
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
            "application/vnd.ms-visio.drawing.main+xml",
        ];
        foreach (string contentType in others)
        {
            using var run = Run.Of(Zip(contentType));

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Detect(DocumentFormat.Pptx), contentType);

            Assert.Contains(contentType, exception.Message, contentType);
        }
    }

    // ---- arguments -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ResolveSourceFormat_NullArguments_Throw()
    {
        using var run = Run.Of(Zip(s_variants[0].ContentType));

        Assert.ThrowsExactly<ArgumentNullException>(() => PptxReader.ResolveSourceFormat(PackageFormat.Zip, null, null!, DocumentFormat.Pptx, run.Repairs));
        Assert.ThrowsExactly<ArgumentNullException>(() => PptxReader.ResolveSourceFormat(PackageFormat.Zip, null, Main, DocumentFormat.Pptx, null!));
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    private static byte[] Zip(string mainContentType)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Main, mainContentType, MainXml);
        return builder.Build();
    }

    private static byte[] Flat(string mainContentType)
    {
        var builder = new FlatOpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(Main, mainContentType, MainXml);
        return builder.Build();
    }

    /// <summary>One package in memory with a recording sink and the repair log of a load.</summary>
    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        private Run(byte[] bytes)
        {
            _source = new MemoryStream(bytes);
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Repairs = new RepairLog(Scope.Diagnostics);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public RepairLog Repairs { get; }

        public PackageFormat PackageFormat { get; private set; }

        public static Run Of(byte[] bytes)
        {
            return new Run(bytes);
        }

        public OpcPackage Open()
        {
            return PptxReader.OpenPackage(_source, PackageReadOptions.Default, Scope);
        }

        // The front of the reader in pipeline order: open, find the main part, check its content type, choose the source format.
        public (DocumentFormat Source, PptxVariant? Variant) Detect(DocumentFormat requested)
        {
            using OpcPackage package = Open();
            PackageFormat = package.Format;
            OpcPart main = PptxReader.FindMainPart(package, Scope.Diagnostics);
            PptxVariant? variant = PptxReader.CheckMainContentType(main, Scope.Diagnostics);
            return (PptxReader.ResolveSourceFormat(package.Format, variant, main.Name.Value, requested, Repairs), variant);
        }

        public void Dispose()
        {
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
