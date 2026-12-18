// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the content types of an XPS package (T28.01.02, FR-XPS-013, SR-XPS-001): the golden stream, the media type that every kind of
/// part resolves to, and the determinism of the output.
/// </summary>
/// <remarks>
/// The expected text is written by hand from the media types of SR-XPS-001 and the ordering rules of the packaging layer (defaults sorted by
/// extension, overrides sorted by part name ignoring ASCII case). The resolution test reads the stream back with <see cref="XDocument"/> and
/// applies the rule of ECMA-376-2 clause 10.1.2.2 (an override wins over the default of the extension).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsContentTypesTests
{
    private const string TypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static byte[] Written(int pageCount, bool coreProperties, XpsImageFormat? thumbnail)
    {
        using var stream = new MemoryStream();
        XpsContentTypes.Write(pageCount, coreProperties, thumbnail, stream);
        return stream.ToArray();
    }

    private static string WrittenText(int pageCount, bool coreProperties, XpsImageFormat? thumbnail)
    {
        return new UTF8Encoding(false).GetString(Written(pageCount, coreProperties, thumbnail));
    }

    // The media type of a part as a consumer finds it: the Override of the part, else the Default of its extension.
    private static string? Resolve(XDocument types, string partName)
    {
        XNamespace ns = TypesNamespace;
        XElement? match = types.Root!.Elements(ns + "Override")
            .FirstOrDefault(e => string.Equals((string)e.Attribute("PartName")!, partName, StringComparison.OrdinalIgnoreCase));
        if (match is not null)
        {
            return (string)match.Attribute("ContentType")!;
        }

        string extension = partName[(partName.LastIndexOf('.') + 1)..];
        match = types.Root.Elements(ns + "Default")
            .FirstOrDefault(e => string.Equals((string)e.Attribute("Extension")!, extension, StringComparison.OrdinalIgnoreCase));
        return (string?)match?.Attribute("ContentType");
    }

    [TestMethod]
    [Requirement("FR-XPS-013")]
    [Requirement("SR-XPS-001")]
    public void Write_ThreePagesWithCoreProperties_GoldenXml()
    {
        const string Expected = Declaration
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"dict\" ContentType=\"application/vnd.ms-package.xps-resourcedictionary+xml\" />"
            + "<Default Extension=\"jpg\" ContentType=\"image/jpeg\" />"
            + "<Default Extension=\"odttf\" ContentType=\"application/vnd.ms-package.obfuscated-opentype\" />"
            + "<Default Extension=\"png\" ContentType=\"image/png\" />"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\" />"
            + "<Default Extension=\"struct\" ContentType=\"application/vnd.ms-package.xps-documentstructure+xml\" />"
            + "<Default Extension=\"ttf\" ContentType=\"application/vnd.ms-opentype\" />"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\" />"
            + "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\" />"
            + "<Override PartName=\"/Documents/1/FixedDocument.fdoc\" ContentType=\"application/vnd.ms-package.xps-fixeddocument+xml\" />"
            + "<Override PartName=\"/Documents/1/Pages/1.fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\" />"
            + "<Override PartName=\"/Documents/1/Pages/2.fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\" />"
            + "<Override PartName=\"/Documents/1/Pages/3.fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\" />"
            + "<Override PartName=\"/FixedDocumentSequence.fdseq\" ContentType=\"application/vnd.ms-package.xps-fixeddocumentsequence+xml\" />"
            + "</Types>";

        Assert.AreEqual(Expected, WrittenText(3, coreProperties: true, XpsImageFormat.Png));
    }

    [TestMethod]
    [Requirement("FR-XPS-013")]
    public void Write_OnePageJpegThumbnailNoCoreProperties_GoldenXml()
    {
        const string Expected = Declaration
            + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"dict\" ContentType=\"application/vnd.ms-package.xps-resourcedictionary+xml\" />"
            + "<Default Extension=\"jpeg\" ContentType=\"image/jpeg\" />"
            + "<Default Extension=\"jpg\" ContentType=\"image/jpeg\" />"
            + "<Default Extension=\"odttf\" ContentType=\"application/vnd.ms-package.obfuscated-opentype\" />"
            + "<Default Extension=\"png\" ContentType=\"image/png\" />"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\" />"
            + "<Default Extension=\"struct\" ContentType=\"application/vnd.ms-package.xps-documentstructure+xml\" />"
            + "<Default Extension=\"ttf\" ContentType=\"application/vnd.ms-opentype\" />"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\" />"
            + "<Override PartName=\"/Documents/1/FixedDocument.fdoc\" ContentType=\"application/vnd.ms-package.xps-fixeddocument+xml\" />"
            + "<Override PartName=\"/Documents/1/Pages/1.fpage\" ContentType=\"application/vnd.ms-package.xps-fixedpage+xml\" />"
            + "<Override PartName=\"/FixedDocumentSequence.fdseq\" ContentType=\"application/vnd.ms-package.xps-fixeddocumentsequence+xml\" />"
            + "</Types>";

        Assert.AreEqual(Expected, WrittenText(1, coreProperties: false, XpsImageFormat.Jpeg));
    }

    [TestMethod]
    [Requirement("SR-XPS-001")]
    public void Constants_AreTheMediaTypesOfTheSpec()
    {
        Assert.AreEqual("application/vnd.ms-package.xps-fixeddocumentsequence+xml", XpsContentTypes.FixedDocumentSequence);
        Assert.AreEqual("application/vnd.ms-package.xps-fixeddocument+xml", XpsContentTypes.FixedDocument);
        Assert.AreEqual("application/vnd.ms-package.xps-fixedpage+xml", XpsContentTypes.FixedPage);
        Assert.AreEqual("application/vnd.ms-package.xps-resourcedictionary+xml", XpsContentTypes.ResourceDictionary);
        Assert.AreEqual("application/vnd.ms-package.xps-documentstructure+xml", XpsContentTypes.DocumentStructure);
        Assert.AreEqual("application/vnd.ms-opentype", XpsContentTypes.Font);
        Assert.AreEqual("application/vnd.ms-package.obfuscated-opentype", XpsContentTypes.ObfuscatedFont);
        Assert.AreEqual("image/png", XpsContentTypes.Png);
        Assert.AreEqual("image/jpeg", XpsContentTypes.Jpeg);
        Assert.AreEqual("application/vnd.openxmlformats-package.core-properties+xml", XpsContentTypes.CoreProperties);
        Assert.AreEqual("application/vnd.openxmlformats-package.relationships+xml", XpsContentTypes.Relationships);
        Assert.AreEqual("image/png", XpsContentTypes.Image(XpsImageFormat.Png));
        Assert.AreEqual("image/jpeg", XpsContentTypes.Image(XpsImageFormat.Jpeg));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsContentTypes.Image((XpsImageFormat)9));
    }

    [TestMethod]
    [Requirement("SR-XPS-001")]
    [Requirement("FR-XPS-013")]
    public void Write_EveryPartOfAPackage_ResolvesToItsMediaType()
    {
        var names = new XpsPartNames();
        var types = XDocument.Parse(WrittenText(12, coreProperties: true, XpsImageFormat.Jpeg));

        (string Part, string MediaType)[] expected =
        [
            (XpsPartNames.FixedDocumentSequence, "application/vnd.ms-package.xps-fixeddocumentsequence+xml"),
            (XpsPartNames.FixedDocument, "application/vnd.ms-package.xps-fixeddocument+xml"),
            (XpsPartNames.Page(1), "application/vnd.ms-package.xps-fixedpage+xml"),
            (XpsPartNames.Page(12), "application/vnd.ms-package.xps-fixedpage+xml"),
            (names.ResourceDictionary("shared"), "application/vnd.ms-package.xps-resourcedictionary+xml"),
            (XpsPartNames.DocumentStructure, "application/vnd.ms-package.xps-documentstructure+xml"),
            ("/Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf", "application/vnd.ms-package.obfuscated-opentype"),
            ("/Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.ttf", "application/vnd.ms-opentype"),
            (names.Image(XpsPartNames.ContentDigest("a"u8), XpsImageFormat.Png), "image/png"),
            (names.Image(XpsPartNames.ContentDigest("b"u8), XpsImageFormat.Jpeg), "image/jpeg"),
            (XpsPartNames.Thumbnail(XpsImageFormat.Jpeg), "image/jpeg"),
            (XpsPartNames.CoreProperties, "application/vnd.openxmlformats-package.core-properties+xml"),
            (XpsPartNames.PackageRelationships, "application/vnd.openxmlformats-package.relationships+xml"),
            (XpsPartNames.RelationshipsOf(XpsPartNames.Page(3)), "application/vnd.openxmlformats-package.relationships+xml"),
        ];

        foreach ((string part, string mediaType) in expected)
        {
            Assert.AreEqual(mediaType, Resolve(types, part), part);
        }

        // The PNG thumbnail uses the png default.
        types = XDocument.Parse(WrittenText(1, coreProperties: false, XpsImageFormat.Png));
        Assert.AreEqual("image/png", Resolve(types, XpsPartNames.Thumbnail(XpsImageFormat.Png)));
    }

    [TestMethod]
    [Requirement("FR-XPS-013")]
    public void Write_ManyPages_OverridesFollowPartNameOrderIgnoringCase()
    {
        var types = XDocument.Parse(WrittenText(12, coreProperties: true, thumbnail: null));
        XNamespace ns = TypesNamespace;

        string[] parts = [.. types.Root!.Elements(ns + "Override").Select(e => (string)e.Attribute("PartName")!)];

        Assert.AreEqual(12 + 3, parts.Length, "One override per page, plus the sequence, the document and the core properties.");
        CollectionAssert.AreEqual(parts.OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray(), parts);
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 12).Select(n => "/Documents/1/Pages/" + n + ".fpage").OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray(),
            parts.Where(p => p.EndsWith(".fpage", StringComparison.Ordinal)).ToArray());
        Assert.AreEqual(parts.Length, parts.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [TestMethod]
    [Requirement("FR-XPS-013")]
    public void Write_NoThumbnail_HasNoJpegDefault()
    {
        var types = XDocument.Parse(WrittenText(1, coreProperties: true, thumbnail: null));
        XNamespace ns = TypesNamespace;

        string[] extensions = [.. types.Root!.Elements(ns + "Default").Select(e => (string)e.Attribute("Extension")!)];

        string[] expected = ["dict", "jpg", "odttf", "png", "rels", "struct", "ttf", "xml"];
        CollectionAssert.AreEqual(expected, extensions);
    }

    [TestMethod]
    [Requirement("FR-XPS-013")]
    public void Write_SameInput_GivesTheSameBytes()
    {
        CollectionAssert.AreEqual(Written(5, true, XpsImageFormat.Png), Written(5, true, XpsImageFormat.Png));
        CollectionAssert.AreEqual(Written(5, false, null), Written(5, false, null));
        CollectionAssert.AreNotEqual(Written(5, true, null), Written(6, true, null));
    }

    [TestMethod]
    [Requirement("FR-XPS-013")]
    public void Write_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Written(0, true, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Written(-1, true, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Written(1, true, (XpsImageFormat)5));
        Assert.ThrowsExactly<ArgumentNullException>(() => XpsContentTypes.Write(1, true, null, null!));
    }
}
