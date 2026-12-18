// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The JSON contract of the package information (T06.10.03, FR-PKG-460): the text that the <c>inspect</c> command of the CLI and the agent tools
/// print is fixed by golden strings, written out by hand from the contract (camelCase names in declaration order, enumerations as member names,
/// null members as <c>null</c>, no white space, the default encoder's escapes), for information that is built member by member and for the result
/// of inspecting a real package.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-460")]
public sealed class PackageInfoJsonTests
{
    private const string OfficeDocumentType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private static readonly string[] s_expectedOrder = ["zeta", "alpha"];

    private const string PresentationXml = "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>";

    [TestMethod]
    public void ToJson_InformationWithEveryMember_MatchesTheGoldenText()
    {
        var info = new PackageInfo
        {
            Format = DetectedFormat.Pptm,
            Container = ContainerKind.Zip,
            Confidence = DetectionConfidence.High,
            IsEncrypted = false,
            OpcFormat = PackageFormat.Zip,
            Conformance = ConformanceClass.Strict,
            MainPartContentType = "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml",
            Parts =
            [
                new PackagePartInfo("/ppt/presentation.xml", "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml", 120, 300, PackageCompressionMethod.Deflate),
                new PackagePartInfo("/ppt/media/image1.png", "image/png", 33, 33, PackageCompressionMethod.None),
            ],
            ExternalRelationships =
            [
                new PackageExternalRelationship(null, "rId9", HyperlinkType, "https://example.org/a?x=1&y=2"),
                new PackageExternalRelationship("/ppt/slides/slide1.xml", "rId2", HyperlinkType, "file:///C:/share/deck.pptx"),
            ],
            HasSignatures = true,
            UsesZip64 = true,
            WasRecovered = true,
            Diagnostics =
            [
                new Diagnostic
                {
                    Code = DiagnosticCode.Parse("PS0612"),
                    Severity = DiagnosticSeverity.Warning,
                    Category = DiagnosticCategory.UnexpectedContent,
                    Message = "Duplicate entry.",
                    Location = new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", ByteOffset: 12, Line: 3, Column: 7, XmlPath: "/p:sld", RecordPath: "a/b", SlideIndex: 0, PageIndex: 4),
                    ElementRef = "slide[0]",
                    Occurrences = 2,
                    Arguments = [new KeyValuePair<string, string>("name", "/PPT/X"), new KeyValuePair<string, string>("count", "2")],
                },
                new Diagnostic
                {
                    Code = DiagnosticCode.Parse("PS0615"),
                    Severity = DiagnosticSeverity.Info,
                    Category = DiagnosticCategory.SourceCorruption,
                    Message = "Rebuilt \"quoted\".",
                    Location = new DiagnosticLocation(PartName: "/x"),
                },
                new Diagnostic
                {
                    Code = DiagnosticCode.Parse("PS0511"),
                    Severity = DiagnosticSeverity.Error,
                    Category = DiagnosticCategory.Limits,
                    Message = "Over the limit.",
                },
            ],
        };

        const string Expected =
            "{\"format\":\"Pptm\",\"container\":\"Zip\",\"confidence\":\"High\",\"isEncrypted\":false,\"opcFormat\":\"Zip\",\"conformance\":\"Strict\","
            + "\"mainPartContentType\":\"application/vnd.ms-powerpoint.presentation.macroEnabled.main\\u002Bxml\","
            + "\"parts\":["
            + "{\"name\":\"/ppt/presentation.xml\",\"contentType\":\"application/vnd.ms-powerpoint.presentation.macroEnabled.main\\u002Bxml\",\"compressedSize\":120,\"uncompressedSize\":300,\"method\":\"Deflate\"},"
            + "{\"name\":\"/ppt/media/image1.png\",\"contentType\":\"image/png\",\"compressedSize\":33,\"uncompressedSize\":33,\"method\":\"None\"}],"
            + "\"uncompressedBytes\":333,"
            + "\"externalRelationships\":["
            + "{\"sourcePart\":null,\"id\":\"rId9\",\"type\":\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\",\"targetUri\":\"https://example.org/a?x=1\\u0026y=2\"},"
            + "{\"sourcePart\":\"/ppt/slides/slide1.xml\",\"id\":\"rId2\",\"type\":\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\",\"targetUri\":\"file:///C:/share/deck.pptx\"}],"
            + "\"hasSignatures\":true,\"usesZip64\":true,\"wasRecovered\":true,"
            + "\"diagnostics\":["
            + "{\"code\":\"PS0612\",\"severity\":\"Warning\",\"category\":\"UnexpectedContent\",\"message\":\"Duplicate entry.\","
            + "\"location\":{\"partName\":\"/ppt/slides/slide1.xml\",\"byteOffset\":12,\"line\":3,\"column\":7,\"xmlPath\":\"/p:sld\",\"recordPath\":\"a/b\",\"slideIndex\":0,\"pageIndex\":4},"
            + "\"elementRef\":\"slide[0]\",\"occurrences\":2,\"arguments\":{\"name\":\"/PPT/X\",\"count\":\"2\"}},"
            + "{\"code\":\"PS0615\",\"severity\":\"Info\",\"category\":\"SourceCorruption\",\"message\":\"Rebuilt \\u0022quoted\\u0022.\","
            + "\"location\":{\"partName\":\"/x\"},\"elementRef\":null,\"occurrences\":1,\"arguments\":{}},"
            + "{\"code\":\"PS0511\",\"severity\":\"Error\",\"category\":\"Limits\",\"message\":\"Over the limit.\","
            + "\"location\":null,\"elementRef\":null,\"occurrences\":1,\"arguments\":{}}]}";

        Assert.AreEqual(Expected, info.ToJson());
    }

    [TestMethod]
    public void ToJson_InputThatIsNoPackage_WritesNullForTheMembersItDoesNotHave()
    {
        var info = new PackageInfo { Format = DetectedFormat.Unknown, Container = ContainerKind.None };

        const string Expected =
            "{\"format\":\"Unknown\",\"container\":\"None\",\"confidence\":\"None\",\"isEncrypted\":false,\"opcFormat\":null,\"conformance\":null,"
            + "\"mainPartContentType\":null,\"parts\":[],\"uncompressedBytes\":0,\"externalRelationships\":[],\"hasSignatures\":false,"
            + "\"usesZip64\":false,\"wasRecovered\":false,\"diagnostics\":[]}";
        Assert.AreEqual(Expected, info.ToJson());
    }

    [TestMethod]
    public void ToJson_InspectedPackage_MatchesTheGoldenText()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml);
        presentation.AddRelationship(HyperlinkType, "https://example.org/x", OpcTargetMode.External, "rIdLink");
        builder.AddPart(presentation);

        PackageInfo info = PackageInspector.Inspect(new MemoryStream(builder.Build()));

        int size = Encoding.UTF8.GetByteCount(PresentationXml);
        string expected =
            "{\"format\":\"Pptx\",\"container\":\"Zip\",\"confidence\":\"Certain\",\"isEncrypted\":false,\"opcFormat\":\"Zip\",\"conformance\":\"Transitional\","
            + "\"mainPartContentType\":\"" + PresentationContentType.Replace("+", "\\u002B", StringComparison.Ordinal) + "\","
            + "\"parts\":[{\"name\":\"/ppt/presentation.xml\",\"contentType\":\"" + PresentationContentType.Replace("+", "\\u002B", StringComparison.Ordinal) + "\","
            + "\"compressedSize\":" + size + ",\"uncompressedSize\":" + size + ",\"method\":\"None\"}],"
            + "\"uncompressedBytes\":" + size + ","
            + "\"externalRelationships\":[{\"sourcePart\":\"/ppt/presentation.xml\",\"id\":\"rIdLink\",\"type\":\"" + HyperlinkType + "\",\"targetUri\":\"https://example.org/x\"}],"
            + "\"hasSignatures\":false,\"usesZip64\":false,\"wasRecovered\":false,\"diagnostics\":[]}";
        Assert.AreEqual(expected, info.ToJson());
    }

    [TestMethod]
    public void ToJson_InspectionThatReportedDiagnostics_WritesThemWithTheirCodes()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml));
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", "application/xml", "<a/>"));
        builder.AddPart(new BuilderPart("/ppt/slides/slide1.xml", "application/xml", "<a/>") { DuplicatePart = true });
        PackageInfo info = PackageInspector.Inspect(new MemoryStream(builder.Build()));
        Assert.IsNotEmpty(info.Diagnostics, "The package was built to make the inspection report something.");

        using var document = JsonDocument.Parse(info.ToJson());

        JsonElement diagnostics = document.RootElement.GetProperty("diagnostics");
        Assert.AreEqual(info.Diagnostics.Count, diagnostics.GetArrayLength());
        for (int i = 0; i < info.Diagnostics.Count; i++)
        {
            Assert.AreEqual(info.Diagnostics[i].Code.Value, diagnostics[i].GetProperty("code").GetString());
            Assert.AreEqual(info.Diagnostics[i].Message, diagnostics[i].GetProperty("message").GetString());
            Assert.AreEqual(info.Diagnostics[i].Severity.ToString(), diagnostics[i].GetProperty("severity").GetString());
        }
    }

    [TestMethod]
    public void ToJson_SameInformationTwice_GivesTheSameText()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(OfficeDocumentType, "ppt/presentation.xml");
        builder.AddPart(new BuilderPart("/ppt/presentation.xml", PresentationContentType, PresentationXml));
        byte[] bytes = builder.Build();

        string first = PackageInspector.Inspect(new MemoryStream(bytes)).ToJson();
        string second = PackageInspector.Inspect(new MemoryStream(bytes)).ToJson();

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void Context_ExposesTheTypeInformationForTheSchemaGenerator()
    {
        Assert.AreEqual(typeof(PackageInfo), PackageInfoJsonContext.Default.PackageInfo.Type);
    }

    [TestMethod]
    public void ToJson_ArgumentsAreAnImmutableArrayOfPairsWrittenInTemplateOrder()
    {
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0612"),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = "m",
            Arguments = ImmutableArray.Create(new KeyValuePair<string, string>("zeta", "1"), new KeyValuePair<string, string>("alpha", "2")),
        };
        var info = new PackageInfo { Format = DetectedFormat.Unknown, Container = ContainerKind.None, Diagnostics = [diagnostic] };

        using var document = JsonDocument.Parse(info.ToJson());

        string[] names = [.. document.RootElement.GetProperty("diagnostics")[0].GetProperty("arguments").EnumerateObject().Select(static p => p.Name)];
        CollectionAssert.AreEqual(s_expectedOrder, names);
    }
}
