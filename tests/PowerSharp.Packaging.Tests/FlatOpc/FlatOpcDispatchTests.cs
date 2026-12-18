// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcPart = PowerSharp.Packaging.Opc.OpcPart;

namespace PowerSharp.Packaging.Tests.FlatOpc;

/// <summary>
/// The dispatch of <see cref="OpcPackage.Open(Stream, PackageReadOptions, OperationScope)"/> and
/// <see cref="OpcPackage.Open(PackageSource, PackageReadOptions, OperationScope)"/> to the container of the input (T06.05.03; FR-PKG-381,
/// FR-PKG-407): a flat OPC document that the format detector recognizes is read by the flat reader and keeps <see cref="PackageFormat.FlatOpc"/>,
/// an archive is read as before, and any other input fails as it did. The documents are made by the independent <see cref="FlatOpcBuilder"/> and
/// <see cref="OpcBuilder"/>; every expected name, type and byte is written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-381")]
[Requirement("FR-PKG-407")]
public sealed class FlatOpcDispatchTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string SlideType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";
    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>";

    // The slide as the flat reader stores it: a declaration, a line break, and the element with its namespace declaration.
    private const string FlatSlideText = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld /></p:sld>";

    private const string PartNames = "/ppt/presentation.xml|/ppt/slides/slide1.xml";

    // ---- Flat OPC input goes to the flat reader ---------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_FromAStream_ReadsAFlatDocumentAndKeepsTheFlatFormat()
    {
        using var run = new Run();
        using var input = new MemoryStream(Flat().Build(), writable: false);

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.FlatOpc);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_FromAPackageSource_ReadsAFlatDocumentAndTheSourceMayBeDisposedAfterwards()
    {
        using var run = new Run();
        using var store = new BlobStore();
        OpcPackage package;
        using (var source = PackageSource.Open(new MemoryStream(Flat().Build(), writable: false), SourceAccess.CopyToTemp, store))
        {
            package = OpcPackage.Open(source, PackageReadOptions.Default, run.Scope);
        }

        using (package)
        {
            AssertDeck(package, PackageFormat.FlatOpc);
            Assert.AreEqual(FlatSlideText, Encoding.UTF8.GetString(ReadAll(Part(package, "/ppt/slides/slide1.xml"))));
        }

        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_AFlatDocumentIsTheSamePackageModelAsTheArchiveOfTheSameDeck()
    {
        using var run = new Run();
        using var flatInput = new MemoryStream(Flat().Build(), writable: false);
        using var zipInput = new MemoryStream(Zip().Build(), writable: false);

        using var flat = OpcPackage.Open(flatInput, PackageReadOptions.Default, run.Scope);
        using var zip = OpcPackage.Open(zipInput, PackageReadOptions.Default, run.Scope);

        Assert.AreEqual(PackageFormat.FlatOpc, flat.Format);
        Assert.AreEqual(PackageFormat.Zip, zip.Format);
        Assert.AreEqual(string.Join("|", zip.Parts.Select(static p => p.Name.Value)), string.Join("|", flat.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(string.Join("|", zip.Parts.Select(static p => p.ContentType)), string.Join("|", flat.Parts.Select(static p => p.ContentType)));
        Assert.AreEqual(zip.Relationships.Count, flat.Relationships.Count);
        Assert.AreEqual(zip.Relationships[0].Target, flat.Relationships[0].Target);
        Assert.AreEqual(
            zip.GetPart(PartName.Parse("/ppt/presentation.xml"))!.Relationships[0].Target,
            flat.GetPart(PartName.Parse("/ppt/presentation.xml"))!.Relationships[0].Target);
    }

    [TestMethod]
    public void Open_AFlatDocumentWithoutTheApplicationInstruction_IsStillFlat()
    {
        using var run = new Run();
        FlatOpcBuilder builder = Flat();
        builder.ApplicationProgId = null;
        using var input = new MemoryStream(builder.Build(), writable: false);

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.FlatOpc);
    }

    [TestMethod]
    public void Open_AWordFlatDocument_IsAnOpcPackageToo()
    {
        using var run = new Run();
        FlatOpcBuilder builder = Flat();
        builder.ApplicationProgId = "Word.Document";
        using var input = new MemoryStream(builder.Build(), writable: false);

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.FlatOpc);
    }

    [TestMethod]
    public void Open_AFlatDocumentInUtf16WithAByteOrderMark_IsDetectedAfterTheEncodingAndRead()
    {
        using var run = new Run();
        string text = Encoding.UTF8.GetString(Flat().Build());
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];
        using var input = new MemoryStream(utf16, writable: false);

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.FlatOpc);
    }

    [TestMethod]
    public void Open_AFlatDocumentWithAByteOrderMarkInUtf8_IsRead()
    {
        using var run = new Run();
        byte[] utf8 = [.. Encoding.UTF8.GetPreamble(), .. Flat().Build()];
        using var input = new MemoryStream(utf8, writable: false);

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.FlatOpc);
    }

    [TestMethod]
    public void Open_FromAStreamThatIsNotAtItsStart_ReadsTheDocumentFromThePosition()
    {
        using var run = new Run();
        byte[] document = Flat().Build();
        byte[] withPrefix = [.. new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x00 }, .. document];
        using var input = new MemoryStream(withPrefix, writable: false) { Position = 7 };

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.FlatOpc);
    }

    [TestMethod]
    public void Open_TheLimitOfTheFlatDocumentApplies()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxFlatOpcBytes = 200 };
        using var run = new Run(limits);
        using var input = new MemoryStream(Flat().Build(), writable: false);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));

        Assert.AreEqual("MaxFlatOpcBytes", exception.LimitId.Name);
    }

    // ---- Archives keep their path ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_AnArchive_IsStillReadAsZip()
    {
        using var run = new Run();
        using var input = new MemoryStream(Zip().Build(), writable: false);

        using var package = OpcPackage.Open(input, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.Zip);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count, string.Join(", ", run.Codes));
    }

    [TestMethod]
    public void Open_AnArchiveFromAPackageSource_IsStillReadAsZip()
    {
        using var run = new Run();
        using var store = new BlobStore();
        using var source = PackageSource.Open(new MemoryStream(Zip().Build(), writable: false), SourceAccess.LoadIntoMemory, store);

        using var package = OpcPackage.Open(source, PackageReadOptions.Default, run.Scope);

        AssertDeck(package, PackageFormat.Zip);
    }

    // ---- Other XML and other bytes ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_AnXmlDocumentThatIsNotFlatOpc_FailsAsAnArchiveThatCannotBeRead()
    {
        using var run = new Run();
        byte[] html = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><body>not a package</body></html>");
        using var input = new MemoryStream(html, writable: false);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    [TestMethod]
    public void Open_AFlatOpenDocumentPresentation_IsNotAnOpcPackage()
    {
        using var run = new Run();
        byte[] fodp = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
            + "office:mimetype=\"application/vnd.oasis.opendocument.presentation\"><office:body/></office:document>");
        using var input = new MemoryStream(fodp, writable: false);

        _ = Assert.Throws<CorruptDocumentException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));
    }

    [TestMethod]
    public void Open_AnEmptyInput_FailsAsBefore()
    {
        using var run = new Run();
        using var input = new MemoryStream([], writable: false);

        _ = Assert.Throws<CorruptDocumentException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));
    }

    [TestMethod]
    public void Open_AFlatDocumentThatIsNotWellFormed_FailsWithTheReaderError()
    {
        using var run = new Run();
        byte[] broken = [.. Flat().Build().AsSpan(0, 120)];
        using var input = new MemoryStream(broken, writable: false);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    // ---- Arguments --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Open_ANonSeekableStream_StillFailsWithAnArgumentException()
    {
        using var run = new Run();
        using Stream input = TestStreams.NonSeekable(new MemoryStream(Flat().Build(), writable: false));

        _ = Assert.Throws<ArgumentException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));
    }

    [TestMethod]
    public void Open_ADisposedScope_ThrowsBeforeDetecting()
    {
        var run = new Run();
        using var input = new MemoryStream(Flat().Build(), writable: false);
        run.Dispose();

        _ = Assert.Throws<ObjectDisposedException>(() => OpcPackage.Open(input, PackageReadOptions.Default, run.Scope));
    }

    // ---- Helpers --------------------------------------------------------------------------------------------------------------------------------


    private static void AssertDeck(OpcPackage package, PackageFormat format)
    {
        Assert.AreEqual(format, package.Format);
        Assert.AreEqual(PartNames, string.Join("|", package.Parts.Select(static p => p.Name.Value)));
        Assert.AreEqual(PresentationContentType + "|" + SlideContentType, string.Join("|", package.Parts.Select(static p => p.ContentType)));
        Assert.AreEqual(1, package.Relationships.Count);
        Assert.AreEqual(OfficeDocumentType, package.Relationships[0].Type);
        Assert.AreEqual("ppt/presentation.xml", package.Relationships[0].Target);
        RelationshipCollection presentation = Part(package, "/ppt/presentation.xml").Relationships;
        Assert.AreEqual(1, presentation.Count);
        Assert.AreEqual(SlideType, presentation[0].Type);
        Assert.AreEqual("slides/slide1.xml", presentation[0].Target);
        string slide = Encoding.UTF8.GetString(ReadAll(Part(package, "/ppt/slides/slide1.xml")));
        Assert.Contains("<p:cSld", slide);
    }

    private static FlatOpcBuilder Flat()
    {
        var builder = new FlatOpcBuilder();
        Fill(builder);
        return builder;
    }

    private static OpcBuilder Zip()
    {
        var builder = new OpcBuilder();
        Fill(builder);
        return builder;
    }

    private static void Fill<TBuilder>(OpcPackageBuilder<TBuilder> builder)
        where TBuilder : OpcPackageBuilder<TBuilder>
    {
        _ = builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        _ = presentation.AddRelationship(SlideType, "slides/slide1.xml");
        _ = builder.AddPart(presentation);
        _ = builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, SlideXml);
    }

    private static OpcPart Part(OpcPackage package, string name)
    {
        return package.GetPart(PartName.Parse(name)) ?? throw new AssertFailedException("The package has no part " + name + ".");
    }

    private static byte[] ReadAll(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }
}
