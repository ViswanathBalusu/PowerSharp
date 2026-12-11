// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The content-types stream writer (T06.02.05, FR-PKG-137, FR-PKG-138, FR-PKG-135, SR-PKG-002, SR-PKG-003). The expected documents are written out
/// from the table of spec 06 section 6.5 and the ordering rules of the requirements, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-135")]
[Requirement("FR-PKG-137")]
[Requirement("FR-PKG-138")]
[Requirement("SR-PKG-002")]
[Requirement("SR-PKG-003")]
public sealed class ContentTypesWriterTests
{
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Rels = "application/vnd.openxmlformats-package.relationships+xml";
    private const string Presentation = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string Slide = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string Ole = "application/vnd.openxmlformats-officedocument.oleObject";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly string[] s_sortedExtensions = ["bmp", "gif", "jpg", "png", "rels", "xml"];

    private static KeyValuePair<PartName, string> Entry(string name, string contentType)
    {
        return new KeyValuePair<PartName, string>(PartName.Parse(name), contentType);
    }

    private static string Write(params KeyValuePair<PartName, string>[] parts)
    {
        using var output = new MemoryStream();
        ContentTypesWriter.Write(parts, output);
        Assert.IsTrue(output.CanWrite, "The writer must not close the stream.");
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static string Doc(params string[] children)
    {
        return Declaration + "<Types xmlns=\"" + Ns + "\">" + string.Concat(children) + "</Types>";
    }

    private static string Default(string extension, string contentType)
    {
        return "<Default Extension=\"" + extension + "\" ContentType=\"" + contentType + "\" />";
    }

    private static string Override(string partName, string contentType)
    {
        return "<Override PartName=\"" + partName + "\" ContentType=\"" + contentType + "\" />";
    }

    [TestMethod]
    public void Write_NoParts_StillHasTheRelsAndXmlDefaults()
    {
        string actual = Write();

        Assert.AreEqual(Doc(Default("rels", Rels), Default("xml", "application/xml")), actual);
    }

    [TestMethod]
    public void Write_MixedExtensionPackage_GoldenOutput()
    {
        string actual = Write(
            Entry("/ppt/slides/slide1.xml", Slide),
            Entry("/ppt/media/image1.png", "image/png"),
            Entry("/_rels/.rels", Rels),
            Entry("/ppt/embeddings/oleObject1.bin", Ole),
            Entry("/ppt/presentation.xml", Presentation),
            Entry("/docProps/thumbnail.jpeg", "image/jpeg"),
            Entry("/customXml/item1.xml", "application/xml"),
            Entry("/ppt/slides/_rels/slide1.xml.rels", Rels),
            Entry("/ppt/media/media1.mp4", "video/mp4"),
            Entry("/ppt/media/image2.png", "image/png"));

        string expected = Doc(
            Default("bin", Ole),
            Default("jpeg", "image/jpeg"),
            Default("mp4", "video/mp4"),
            Default("png", "image/png"),
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/ppt/presentation.xml", Presentation),
            Override("/ppt/slides/slide1.xml", Slide));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_ExtensionWithAnUnconventionalPart_HasNoDefaultAndOverridesEveryPart()
    {
        string actual = Write(
            Entry("/ppt/media/image2.png", "image/x-special"),
            Entry("/ppt/media/image1.png", "image/png"),
            Entry("/ppt/media/image3.jpg", "image/jpeg"));

        string expected = Doc(
            Default("jpg", "image/jpeg"),
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/ppt/media/image1.png", "image/png"),
            Override("/ppt/media/image2.png", "image/x-special"));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_RelsAndXmlWithOtherTypes_KeepTheirDefaultAndOverrideThoseParts()
    {
        string actual = Write(
            Entry("/a/x.rels", "application/x-rels-variant"),
            Entry("/b/y.rels", Rels),
            Entry("/c/z.xml", "text/xml"));

        string expected = Doc(
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/a/x.rels", "application/x-rels-variant"),
            Override("/c/z.xml", "text/xml"));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_ExtensionsOfTheTableOnlyWhenTheTypeMatches_AndNotForUnknownExtensions()
    {
        // txt is not in the table: even with one part it is an override; wmf is conventional as image/x-wmf only.
        string actual = Write(
            Entry("/notes.txt", "text/plain"),
            Entry("/ppt/media/a.wmf", "image/x-wmf"),
            Entry("/ppt/media/b.emf", "image/emf"));

        string expected = Doc(
            Default("rels", Rels),
            Default("wmf", "image/x-wmf"),
            Default("xml", "application/xml"),
            Override("/notes.txt", "text/plain"),
            Override("/ppt/media/b.emf", "image/emf"));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_PartsWithoutAnExtension_AreOverrides()
    {
        string actual = Write(Entry("/ppt/data", "application/x-data"), Entry("/ppt/.hidden", "application/x-hidden"));

        // The part "/ppt/.hidden" has the extension "hidden" (the text after the last dot of its last segment).
        string expected = Doc(
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/ppt/.hidden", "application/x-hidden"),
            Override("/ppt/data", "application/x-data"));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_OverridesAreSortedByPartNameIgnoringAsciiCase_WhateverTheInputOrder()
    {
        PartName[] names = [PartName.Parse("/ppt/slides/slide10.xml"), PartName.Parse("/ppt/slides/slide2.xml"), PartName.Parse("/ppt/B.bin"), PartName.Parse("/ppt/a.bin"), PartName.Parse("/Ppt/c.bin")];

        // "/ppt/a.bin" sorts before "/ppt/B.bin" when case is ignored; "slide10" before "slide2" as the characters compare.
        string[] expectedOrder = ["/ppt/a.bin", "/ppt/B.bin", "/Ppt/c.bin", "/ppt/slides/slide10.xml", "/ppt/slides/slide2.xml"];

        string first = Write([.. names.Select(static n => new KeyValuePair<PartName, string>(n, "application/x-t"))]);
        string second = Write([.. names.Reverse().Select(static n => new KeyValuePair<PartName, string>(n, "application/x-t"))]);

        Assert.AreEqual(first, second);
        var document = XDocument.Parse(first);
        string[] overrides = [.. document.Root!.Elements().Where(static e => e.Name.LocalName == "Override").Select(static e => (string)e.Attribute("PartName")!)];
        CollectionAssert.AreEqual(expectedOrder, overrides);
    }

    [TestMethod]
    public void Write_AllDefaultsComeBeforeAllOverrides_AndExtensionsAreLowercaseSorted()
    {
        string actual = Write(
            Entry("/z/a.PNG", "image/png"),
            Entry("/a/b.Xml", "application/vnd.test+xml"),
            Entry("/a/c.JPG", "image/jpeg"),
            Entry("/a/d.gif", "image/gif"),
            Entry("/a/e.bmp", "image/bmp"));

        XElement root = XDocument.Parse(actual).Root!;
        string[] names = [.. root.Elements().Select(static e => e.Name.LocalName)];
        int lastDefault = Array.LastIndexOf(names, "Default");
        int firstOverride = Array.IndexOf(names, "Override");
        Assert.IsLessThan(firstOverride, lastDefault);
        string[] extensions = [.. root.Elements("{" + Ns + "}Default").Select(static e => (string)e.Attribute("Extension")!)];
        CollectionAssert.AreEqual(s_sortedExtensions, extensions);
        StringAssert.Contains(actual, "<Override PartName=\"/a/b.Xml\" ContentType=\"application/vnd.test+xml\" />");
    }

    [TestMethod]
    public void Write_ContentTypesAreWrittenAsGiven_ParametersAndCaseIncluded()
    {
        string actual = Write(
            Entry("/ppt/media/a.png", "Image/PNG"),
            Entry("/ppt/media/b.png", "image/png"),
            Entry("/ppt/readme.txt", "text/plain; charset=\"utf-8\""));

        // The Default takes the text of the first conventional part in part-name order; b.png is covered by it although it was written in lowercase.
        string expected = Doc(
            Default("png", "Image/PNG"),
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/ppt/readme.txt", "text/plain; charset=&quot;utf-8&quot;"));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_ConventionalTypeWithParameters_IsNotConventional()
    {
        string actual = Write(Entry("/ppt/media/a.png", "image/png; q=1"));

        string expected = Doc(
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/ppt/media/a.png", "image/png; q=1"));
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_OutputHasNoByteOrderMark_AndIsUtf8()
    {
        using var output = new MemoryStream();
        ContentTypesWriter.Write([Entry("/a.bin", "application/x-a")], output);

        byte[] bytes = output.ToArray();
        CollectionAssert.AreEqual(Encoding.ASCII.GetBytes("<?xml"), bytes[..5]);
    }

    [TestMethod]
    public void Write_NonAsciiPartName_IsWrittenCanonically()
    {
        string actual = Write(Entry("/docProps/café.dat", "application/x-cafe"));

        StringAssert.Contains(actual, "<Override PartName=\"/docProps/caf%C3%A9.dat\" ContentType=\"application/x-cafe\" />");
    }

    [TestMethod]
    public void Write_TheSameInputTwice_IsByteIdentical()
    {
        KeyValuePair<PartName, string>[] parts = [Entry("/ppt/presentation.xml", Presentation), Entry("/ppt/media/a.png", "image/png"), Entry("/_rels/.rels", Rels)];

        Assert.AreEqual(Write(parts), Write(parts));
    }

    // ----- invalid input -----

    [TestMethod]
    public void Write_TwoEntriesForTheSamePart_AreRefused()
    {
        KeyValuePair<PartName, string>[] parts = [Entry("/ppt/a.xml", "a/b"), Entry("/PPT/A.xml", "a/b")];

        using var output = new MemoryStream();
        Assert.Throws<ArgumentException>(() => ContentTypesWriter.Write(parts, output));
    }

    [TestMethod]
    public void Write_ANotMediaTypeContentType_IsRefused()
    {
        using var output = new MemoryStream();
        Assert.Throws<ArgumentException>(() => ContentTypesWriter.Write([Entry("/a.bin", "not a media type")], output));
        Assert.Throws<ArgumentException>(() => ContentTypesWriter.Write([Entry("/a.bin", string.Empty)], output));
        Assert.Throws<ArgumentNullException>(() => ContentTypesWriter.Write([new KeyValuePair<PartName, string>(PartName.Parse("/a.bin"), null!)], output));
    }

    [TestMethod]
    public void Write_TheDefaultPartName_IsRefused()
    {
        using var output = new MemoryStream();
        Assert.Throws<ArgumentException>(() => ContentTypesWriter.Write([new KeyValuePair<PartName, string>(default, "a/b")], output));
    }

    [TestMethod]
    public void Write_NullArguments_AreRefused()
    {
        using var output = new MemoryStream();
        Assert.Throws<ArgumentNullException>(() => ContentTypesWriter.Write((IEnumerable<KeyValuePair<PartName, string>>)null!, output));
        Assert.Throws<ArgumentNullException>(() => ContentTypesWriter.Write([], null!));
        Assert.Throws<ArgumentNullException>(() => ContentTypesWriter.Write((ContentTypeMap)null!, [], output));
    }

    // ----- the map overload and the round trip with the reader -----

    private static ContentTypeMap ReadMap(string xml, string[] parts)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        PartName[] names = [.. parts.Select(static p => PartName.Parse(p))];
        return ContentTypesReader.Read(() => new MemoryStream(Encoding.UTF8.GetBytes(xml)), names, null, allowRecovery: false, scope).Map;
    }

    [TestMethod]
    public void Write_FromAMapRead_RoundTripsEveryPartsContentType()
    {
        string[] parts = ["/_rels/.rels", "/ppt/presentation.xml", "/ppt/slides/slide1.xml", "/ppt/media/image1.png", "/ppt/media/image2.jpg", "/ppt/embeddings/ole1.bin", "/ppt/notes.txt"];
        string source = Doc(
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Default("png", "image/png"),
            Default("jpg", "image/png"),
            Default("bin", Ole),
            Override("/ppt/presentation.xml", Presentation),
            Override("/ppt/slides/slide1.xml", Slide),
            Override("/ppt/notes.txt", "text/plain"));
        ContentTypeMap map = ReadMap(source, parts);

        using var output = new MemoryStream();
        ContentTypesWriter.Write(map, parts.Select(static p => PartName.Parse(p)), output);
        ContentTypeMap again = ReadMap(Encoding.UTF8.GetString(output.ToArray()), parts);

        foreach (string part in parts)
        {
            var name = PartName.Parse(part);
            Assert.AreEqual(map.GetContentType(name), again.GetContentType(name), part);
        }

        // jpg was declared as image/png in the source: that is not the conventional type, so the writer must keep it as an override.
        Assert.AreEqual("image/png", again.GetContentType(PartName.Parse("/ppt/media/image2.jpg")));
        Assert.IsTrue(again.Overrides.ContainsKey(PartName.Parse("/ppt/media/image2.jpg")));
    }

    [TestMethod]
    public void Write_FromAMapWithAMissingType_IsRefused()
    {
        ContentTypeMap map = ReadMap(Doc(Default("xml", "application/xml")), ["/a.xml"]);

        using var output = new MemoryStream();
        Assert.Throws<ArgumentException>(() => ContentTypesWriter.Write(map, [PartName.Parse("/b.unknown")], output));
    }
}
