// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the content types builder (<see cref="ContentTypesBuilder"/>, T21.02.04, FR-PPTX-065, FR-PKG-138, SR-PKG-002, SR-PKG-003). The expected
/// lists and documents are typed from the rule of FR-PPTX-065: a <c>Default</c> for <c>rels</c>, <c>xml</c> and each extension whose parts all
/// share one content type, an <c>Override</c> for every other part, both lists sorted ordinally ignoring case.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-065")]
[Requirement("FR-PKG-138")]
[Requirement("SR-PKG-002")]
[Requirement("SR-PKG-003")]
public sealed class ContentTypesBuilderTests
{
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Rels = "application/vnd.openxmlformats-package.relationships+xml";
    private const string Presentation = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string Slide = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string Layout = "application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml";
    private const string Ole = "application/vnd.openxmlformats-officedocument.oleObject";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly string[] s_sortedOverrideNames = ["/ppt/alpha.xml", "/ppt/Beta.xml", "/ppt/Zeta.xml"];
    private static readonly string[] s_sortedDefaultExtensions = ["png", "rels", "xml"];

    private static ContentTypesBuilder Build(params (string Name, string ContentType)[] parts)
    {
        var builder = new ContentTypesBuilder();
        foreach ((string name, string contentType) in parts)
        {
            builder.Add(PartName.Parse(name), contentType);
        }

        return builder;
    }

    private static string Write(ContentTypesBuilder builder)
    {
        using var output = new MemoryStream();
        builder.Write(output);
        Assert.IsTrue(output.CanWrite, "The builder must not close the stream.");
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

    private static (string, string)[] Pairs(IReadOnlyList<KeyValuePair<string, string>> list)
    {
        return [.. list.Select(static entry => (entry.Key, entry.Value))];
    }

    private static (string, string)[] Pairs(IReadOnlyList<KeyValuePair<PartName, string>> list)
    {
        return [.. list.Select(static entry => (entry.Key.Value, entry.Value))];
    }

    [TestMethod]
    public void Write_NoParts_HasOnlyTheRelsAndXmlDefaults()
    {
        Assert.AreEqual(Doc(Default("rels", Rels), Default("xml", "application/xml")), Write(new ContentTypesBuilder()));
    }

    [TestMethod]
    public void Write_TypicalDeck_GoldenOutput()
    {
        ContentTypesBuilder builder = Build(
            ("/ppt/slides/slide2.xml", Slide),
            ("/ppt/presentation.xml", Presentation),
            ("/ppt/slides/slide1.xml", Slide),
            ("/ppt/media/image1.png", "image/png"),
            ("/ppt/slideLayouts/slideLayout1.xml", Layout),
            ("/docProps/thumbnail.jpeg", "image/jpeg"),
            ("/ppt/embeddings/oleObject1.bin", Ole),
            ("/ppt/media/image2.png", "image/png"),
            ("/customXml/item1.xml", "application/xml"));

        string expected = Doc(
            Default("bin", Ole),
            Default("jpeg", "image/jpeg"),
            Default("png", "image/png"),
            Default("rels", Rels),
            Default("xml", "application/xml"),
            Override("/ppt/presentation.xml", Presentation),
            Override("/ppt/slideLayouts/slideLayout1.xml", Layout),
            Override("/ppt/slides/slide1.xml", Slide),
            Override("/ppt/slides/slide2.xml", Slide));
        Assert.AreEqual(expected, Write(builder));
    }

    [TestMethod]
    public void Write_ExtensionWhoseSinglePartHasATypeNoTableKnows_GetsADefault()
    {
        // FR-PPTX-065: every extension whose parts all share one content type, not only those of the conventional table.
        ContentTypesBuilder builder = Build(
            ("/ppt/extra/b.dat", "application/x-made-up"),
            ("/ppt/extra/a.dat", "application/x-made-up"),
            ("/ppt/other/c.zzz", "text/x-zzz"));

        (string, string)[] defaults = Pairs(builder.GetDefaults());

        CollectionAssert.AreEqual(
            new[] { ("dat", "application/x-made-up"), ("rels", Rels), ("xml", "application/xml"), ("zzz", "text/x-zzz") },
            defaults);
        Assert.AreEqual(0, builder.GetOverrides().Count);
    }

    [TestMethod]
    public void GetDefaults_ExtensionWithMixedTypes_HasNoDefaultAndOverridesEveryPart()
    {
        ContentTypesBuilder builder = Build(
            ("/ppt/media/image3.png", "image/x-special"),
            ("/ppt/media/image1.png", "image/png"),
            ("/ppt/media/image2.png", "image/png"),
            ("/ppt/media/a.jpg", "image/jpeg"));

        CollectionAssert.AreEqual(
            new[] { ("jpg", "image/jpeg"), ("rels", Rels), ("xml", "application/xml") },
            Pairs(builder.GetDefaults()));
        CollectionAssert.AreEqual(
            new[]
            {
                ("/ppt/media/image1.png", "image/png"),
                ("/ppt/media/image2.png", "image/png"),
                ("/ppt/media/image3.png", "image/x-special"),
            },
            Pairs(builder.GetOverrides()));
    }

    [TestMethod]
    public void GetDefaults_SharedTypesThatDifferOnlyInCase_AreOneTypeAndTheFirstPartInNameOrderSpellsIt()
    {
        ContentTypesBuilder builder = Build(
            ("/ppt/media/b.png", "image/PNG"),
            ("/ppt/media/a.png", "Image/png"));

        Assert.AreEqual(("png", "Image/png"), Pairs(builder.GetDefaults())[0]);
        Assert.AreEqual(0, builder.GetOverrides().Count);
    }

    [TestMethod]
    public void GetOverrides_XmlParts_OverrideEverythingButApplicationXml()
    {
        ContentTypesBuilder builder = Build(
            ("/ppt/slides/slide1.xml", Slide),
            ("/customXml/item1.xml", "Application/XML"),
            ("/customXml/itemProps1.xml", "application/vnd.openxmlformats-officedocument.customXmlProperties+xml"),
            ("/docProps/b.xml", "application/xml"));

        CollectionAssert.AreEqual(
            new[]
            {
                ("/customXml/itemProps1.xml", "application/vnd.openxmlformats-officedocument.customXmlProperties+xml"),
                ("/ppt/slides/slide1.xml", Slide),
            },
            Pairs(builder.GetOverrides()));
        Assert.AreEqual(("xml", "Application/XML"), Pairs(builder.GetDefaults()).Single(static entry => entry.Item1 == "xml"));
    }

    [TestMethod]
    public void GetDefaults_AllXmlPartsShareANonXmlType_StillDefaultsXmlToApplicationXml()
    {
        // The single slide must not turn the default of xml into the slide type: PowerPoint always writes application/xml for it.
        ContentTypesBuilder builder = Build(("/ppt/slides/slide1.xml", Slide), ("/ppt/slides/slide2.xml", Slide));

        Assert.AreEqual(("xml", "application/xml"), Pairs(builder.GetDefaults()).Single(static entry => entry.Item1 == "xml"));
        Assert.AreEqual(2, builder.GetOverrides().Count);
    }

    [TestMethod]
    public void GetOverrides_RelsPartsWithAnotherType_AreOverridden()
    {
        ContentTypesBuilder builder = Build(
            ("/_rels/.rels", Rels),
            ("/ppt/_rels/presentation.xml.rels", Rels),
            ("/ppt/_rels/odd.xml.rels", "application/x-not-rels"));

        CollectionAssert.AreEqual(new[] { ("/ppt/_rels/odd.xml.rels", "application/x-not-rels") }, Pairs(builder.GetOverrides()));
        Assert.AreEqual(("rels", Rels), Pairs(builder.GetDefaults()).Single(static entry => entry.Item1 == "rels"));
    }

    [TestMethod]
    public void GetOverrides_PartsWithoutAnExtension_AreOverridden()
    {
        ContentTypesBuilder builder = Build(
            ("/ppt/unknown/blob", "application/x-blob"),
            ("/ppt/unknown/blob2", "application/x-blob"),
            ("/ppt/dir.v1/blob3", "application/x-blob"));

        Assert.AreEqual(3, builder.GetOverrides().Count);
        Assert.AreEqual(2, builder.GetDefaults().Count);
    }

    [TestMethod]
    public void GetOverrides_AreSortedOrdinalIgnoringCase_AndExtensionsAreLowercase()
    {
        ContentTypesBuilder builder = Build(
            ("/ppt/Zeta.xml", Slide),
            ("/ppt/alpha.xml", Layout),
            ("/ppt/Beta.xml", Slide),
            ("/ppt/media/Image1.PNG", "image/png"));

        CollectionAssert.AreEqual(
            s_sortedOverrideNames,
            builder.GetOverrides().Select(static entry => entry.Key.Value).ToArray());
        CollectionAssert.AreEqual(s_sortedDefaultExtensions, builder.GetDefaults().Select(static entry => entry.Key).ToArray());
    }

    [TestMethod]
    public void Write_IsIndependentOfTheOrderOfAdd()
    {
        (string, string)[] parts =
        [
            ("/ppt/slides/slide1.xml", Slide),
            ("/ppt/media/image1.png", "image/png"),
            ("/ppt/media/image2.png", "image/gif"),
            ("/ppt/presentation.xml", Presentation),
            ("/ppt/x/y.dat", "application/x-made-up"),
            ("/ppt/blob", "application/x-blob"),
        ];
        string forward = Write(Build(parts));
        string backward = Write(Build([.. parts.Reverse()]));

        Assert.AreEqual(forward, backward);
        Assert.AreEqual(forward, Write(Build(parts)), "A repeated run must give the same bytes.");
    }

    [TestMethod]
    public void Count_CountsTheAddedParts()
    {
        Assert.AreEqual(0, new ContentTypesBuilder().Count);
        Assert.AreEqual(2, Build(("/a.xml", Slide), ("/b.xml", Slide)).Count);
    }

    [TestMethod]
    public void Add_Invalid_Throws()
    {
        var builder = new ContentTypesBuilder();
        builder.Add(PartName.Parse("/ppt/slides/slide1.xml"), Slide);

        Assert.ThrowsExactly<ArgumentException>(() => builder.Add(default, Slide));
        Assert.ThrowsExactly<ArgumentException>(() => builder.Add(PartName.Parse("/ppt/b.xml"), "not a media type"));
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Add(PartName.Parse("/ppt/b.xml"), null!));
        Assert.ThrowsExactly<ArgumentException>(() => builder.Add(PartName.Parse("/PPT/Slides/SLIDE1.xml"), Slide), "Names equal up to case name one part.");
        Assert.ThrowsExactly<ArgumentNullException>(() => builder.Write(null!));
        Assert.AreEqual(1, builder.Count);
    }
}
