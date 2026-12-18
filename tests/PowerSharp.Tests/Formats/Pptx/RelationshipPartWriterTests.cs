// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the relationships part writer (<see cref="RelationshipPartWriter"/>, T21.02.03, FR-PPTX-070, FR-PPTX-071, SR-PPTX-003, SR-PKG-005): the
/// order of the entries, relative internal targets, external targets as read and the bytes of the part. Expected documents are typed by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-070")]
[Requirement("FR-PPTX-071")]
[Requirement("SR-PPTX-003")]
public sealed class RelationshipPartWriterTests
{
    private static void AssertSame(string[] expected, string[] actual)
    {
        CollectionAssert.AreEqual(expected, actual);
    }
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static Relationship Internal(string id, string type, string target, string resolved, string? fragment = null)
    {
        return new Relationship(id, Odr + type, target, TargetMode.Internal) { ResolvedTarget = PartName.Parse(resolved), Fragment = fragment };
    }

    private static string Element(string id, string type, string target, bool external = false)
    {
        return "<Relationship Id=\"" + id + "\" Type=\"" + Odr + type + "\" Target=\"" + target + "\"" + (external ? " TargetMode=\"External\"" : string.Empty) + " />";
    }

    private static string Doc(params string[] children)
    {
        return Declaration + "<Relationships xmlns=\"" + Ns + "\">" + string.Concat(children) + "</Relationships>";
    }

    private static string Write(IEnumerable<Relationship> relationships, string? source, out bool written)
    {
        using var output = new MemoryStream();
        written = RelationshipPartWriter.Write(relationships, source is null ? null : PartName.Parse(source), output);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    // ----- order (SR-PPTX-003) ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_SortsByNumericSuffixThenOrdinalIdentifier_NonNumericLast()
    {
        Relationship[] input =
        [
            Internal("rId10", "slide", "slides/slide10.xml", "/ppt/slides/slide10.xml"),
            Internal("rIdB", "slide", "slides/slideB.xml", "/ppt/slides/slideB.xml"),
            Internal("rId2", "slide", "slides/slide2.xml", "/ppt/slides/slide2.xml"),
            Internal("rId1", "slide", "slides/slide1.xml", "/ppt/slides/slide1.xml"),
            Internal("rId01", "slide", "slides/slide0.xml", "/ppt/slides/slide0.xml"),
            Internal("rIdA", "slide", "slides/slideA.xml", "/ppt/slides/slideA.xml"),
        ];

        string text = Write(input, "/ppt/presentation.xml", out bool written);

        Assert.IsTrue(written);
        Assert.AreEqual(
            Doc(
                Element("rId01", "slide", "slides/slide0.xml"),
                Element("rId1", "slide", "slides/slide1.xml"),
                Element("rId2", "slide", "slides/slide2.xml"),
                Element("rId10", "slide", "slides/slide10.xml"),
                Element("rIdA", "slide", "slides/slideA.xml"),
                Element("rIdB", "slide", "slides/slideB.xml")),
            text);
    }

    [TestMethod]
    public void Compare_ComparesSuffixesAsNumbersOfAnyLength()
    {
        // 20 digits against 21 digits, and 9 against 10: numeric, not alphabetical.
        Assert.IsTrue(RelationshipPartWriter.Compare("rId99999999999999999999", "rId100000000000000000000") < 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("rId9", "rId10") < 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("rId10", "rId9") > 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("rId0", "rId1") < 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("rId007", "rId8") < 0);
        Assert.AreEqual(0, RelationshipPartWriter.Compare("rId5", "rId5"));
    }

    [TestMethod]
    public void Compare_EqualNumbersFallBackToTheOrdinalText()
    {
        Assert.IsTrue(RelationshipPartWriter.Compare("rId01", "rId1") < 0, "'0' sorts before '1'.");
        Assert.IsTrue(RelationshipPartWriter.Compare("rId001", "rId01") < 0);
    }

    [TestMethod]
    public void Compare_IdentifiersWithoutANumericSuffix_FollowTheNumericOnesAndAreOrderedByText()
    {
        Assert.IsTrue(RelationshipPartWriter.Compare("rId99", "rIdA") < 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("rId", "rId1") > 0, "rId alone has no suffix.");
        Assert.IsTrue(RelationshipPartWriter.Compare("rId1x", "rId2") > 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("rIdA", "rIdB") < 0);
        Assert.IsTrue(RelationshipPartWriter.Compare("RID1", "rId1") > 0, "The prefix is case-sensitive: RID1 has no suffix.");
        Assert.IsTrue(RelationshipPartWriter.Compare("RID1", "abc") < 0, "Ordinal: uppercase before lowercase.");
    }

    [TestMethod]
    public void Sort_IsStableForIdenticalIdentifiers_AndDoesNotChangeTheInput()
    {
        Relationship first = Internal("rId1", "slide", "slides/slide1.xml", "/ppt/slides/slide1.xml");
        Relationship second = Internal("rId1", "image", "media/image1.png", "/ppt/media/image1.png");
        Relationship[] input = [second, first];

        System.Collections.Immutable.ImmutableArray<Relationship> sorted = RelationshipPartWriter.Sort(input);

        Assert.AreSame(second, sorted[0]);
        Assert.AreSame(first, sorted[1]);
        Assert.AreSame(second, input[0]);
    }

    // ----- targets (FR-PPTX-070, FR-PPTX-071) -------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_InternalTargetsAreRelativeToTheFolderOfTheSource()
    {
        // The loaded targets are absolute or dotted; every one is written relative to /ppt/slides/.
        Relationship[] input =
        [
            Internal("rId1", "slideLayout", "/ppt/slideLayouts/slideLayout1.xml", "/ppt/slideLayouts/slideLayout1.xml"),
            Internal("rId2", "image", "../media/./image1.png", "/ppt/media/image1.png"),
            Internal("rId3", "notesSlide", "../notesSlides/notesSlide1.xml", "/ppt/notesSlides/notesSlide1.xml"),
            Internal("rId4", "slide", "/ppt/slides/slide2.xml", "/ppt/slides/slide2.xml"),
            Internal("rId5", "chart", "/ppt/charts/chart1.xml", "/ppt/charts/chart1.xml"),
        ];

        string text = Write(input, "/ppt/slides/slide1.xml", out _);

        Assert.AreEqual(
            Doc(
                Element("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"),
                Element("rId2", "image", "../media/image1.png"),
                Element("rId3", "notesSlide", "../notesSlides/notesSlide1.xml"),
                Element("rId4", "slide", "slide2.xml"),
                Element("rId5", "chart", "../charts/chart1.xml")),
            text);
    }

    [TestMethod]
    public void Write_PresentationPartTargetsAreRelativeToPpt()
    {
        Relationship[] input =
        [
            Internal("rId1", "slideMaster", "/ppt/slideMasters/slideMaster1.xml", "/ppt/slideMasters/slideMaster1.xml"),
            Internal("rId2", "theme", "theme/theme1.xml", "/ppt/theme/theme1.xml"),
            Internal("rId3", "customXml", "../customXml/item1.xml", "/customXml/item1.xml"),
        ];

        string text = Write(input, "/ppt/presentation.xml", out _);

        Assert.AreEqual(
            Doc(
                Element("rId1", "slideMaster", "slideMasters/slideMaster1.xml"),
                Element("rId2", "theme", "theme/theme1.xml"),
                Element("rId3", "customXml", "../customXml/item1.xml")),
            text);
    }

    [TestMethod]
    public void Write_PackageRelationshipsHaveNoLeadingSlash()
    {
        Relationship[] input =
        [
            Internal("rId1", "officeDocument", "/ppt/presentation.xml", "/ppt/presentation.xml"),
            Internal("rId2", "extended-properties", "docProps/app.xml", "/docProps/app.xml"),
        ];

        string text = Write(input, null, out _);

        Assert.AreEqual(
            Doc(
                Element("rId1", "officeDocument", "ppt/presentation.xml"),
                Element("rId2", "extended-properties", "docProps/app.xml")),
            text);
    }

    [TestMethod]
    public void Write_ARenamedTarget_IsWrittenUnderItsNewName()
    {
        // The relationship still holds the old text; the resolved part is the new name.
        Relationship stale = Internal("rId1", "slide", "slides/slide3.xml", "/ppt/slides/slide1.xml");

        string text = Write([stale], "/ppt/presentation.xml", out _);

        Assert.AreEqual(Doc(Element("rId1", "slide", "slides/slide1.xml")), text);
    }

    [TestMethod]
    public void Write_AFragmentOfAnInternalTarget_IsKept()
    {
        Relationship withFragment = Internal("rId1", "slide", "slide2.xml#frag", "/ppt/slides/slide2.xml", "frag");

        string text = Write([withFragment], "/ppt/slides/slide1.xml", out _);

        Assert.AreEqual(Doc(Element("rId1", "slide", "slide2.xml#frag")), text);
    }

    [TestMethod]
    public void Write_ExternalTargets_KeepTheirStringAndGetTargetMode()
    {
        Relationship[] input =
        [
            new("rId2", Odr + "hyperlink", "mailto:someone@example.com?subject=a b", TargetMode.External),
            new("rId1", Odr + "hyperlink", "https://example.com/a?b=1&c=2#top", TargetMode.External),
            new("rId3", Odr + "oleObject", "file:///C:/data/Book1.xlsx", TargetMode.External),
            new("rId4", Odr + "hyperlink", "../not/resolved.html", TargetMode.External),
        ];

        string text = Write(input, "/ppt/slides/slide1.xml", out _);

        Assert.AreEqual(
            Doc(
                Element("rId1", "hyperlink", "https://example.com/a?b=1&amp;c=2#top", external: true),
                Element("rId2", "hyperlink", "mailto:someone@example.com?subject=a b", external: true),
                Element("rId3", "oleObject", "file:///C:/data/Book1.xlsx", external: true),
                Element("rId4", "hyperlink", "../not/resolved.html", external: true)),
            text);
    }

    [TestMethod]
    public void Write_AnInternalTargetThatDidNotResolve_KeepsItsText()
    {
        var dangling = new Relationship("rId1", Odr + "slide", "../../../outside.xml", TargetMode.Internal);

        string text = Write([dangling], "/ppt/slides/slide1.xml", out _);

        Assert.AreEqual(Doc(Element("rId1", "slide", "../../../outside.xml")), text);
    }

    // ----- bytes ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_NoRelationships_WritesNothing()
    {
        using var output = new MemoryStream();

        bool written = RelationshipPartWriter.Write([], PartName.Parse("/ppt/slides/slide1.xml"), output);

        Assert.IsFalse(written);
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_ProducesUtf8WithoutBomAndTheSameBytesEveryTime_AndLeavesTheStreamOpen()
    {
        Relationship[] input =
        [
            Internal("rId2", "slide", "slides/slide2.xml", "/ppt/slides/slide2.xml"),
            Internal("rId1", "slide", "slides/slide1.xml", "/ppt/slides/slide1.xml"),
        ];

        byte[] Bytes()
        {
            using var output = new MemoryStream();
            RelationshipPartWriter.Write(input, PartName.Parse("/ppt/presentation.xml"), output);
            Assert.IsTrue(output.CanWrite);
            return output.ToArray();
        }

        byte[] first = Bytes();
        byte[] second = Bytes();

        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual((byte)'<', first[0], "No byte order mark.");
        string text = Encoding.UTF8.GetString(first);
        Assert.IsTrue(text.StartsWith(Declaration, StringComparison.Ordinal));
        Assert.AreEqual(Declaration.Length - 1, text.IndexOf('\n', StringComparison.Ordinal), "The only line break is the one after the declaration: no indentation.");
        Assert.AreEqual(text.IndexOf('\n', StringComparison.Ordinal), text.LastIndexOf('\n'));
    }

    [TestMethod]
    public void Write_AnAttributeValueWithSpecialCharacters_IsEscaped()
    {
        var link = new Relationship("rId1", Odr + "hyperlink", "https://example.com/?a=\"1\"&b=<2>", TargetMode.External);

        string text = Write([link], "/ppt/slides/slide1.xml", out _);

        Assert.AreEqual(Doc(Element("rId1", "hyperlink", "https://example.com/?a=&quot;1&quot;&amp;b=&lt;2&gt;", external: true)), text);
    }

    [TestMethod]
    public void Write_ThenRead_GivesTheSameIdentifiersTypesAndTargets()
    {
        Relationship[] input =
        [
            Internal("rId3", "image", "../media/image1.png", "/ppt/media/image1.png"),
            new("rId1", Odr + "hyperlink", "https://example.com/", TargetMode.External),
            Internal("rId2", "slideLayout", "../slideLayouts/slideLayout1.xml", "/ppt/slideLayouts/slideLayout1.xml"),
        ];

        string text = Write(input, "/ppt/slides/slide1.xml", out _);

        var document = System.Xml.Linq.XDocument.Parse(text);
        System.Xml.Linq.XElement[] elements = document.Root!.Elements().ToArray();
        AssertSame(["rId1", "rId2", "rId3"], elements.Select(static e => (string)e.Attribute("Id")!).ToArray());
        AssertSame(["Id", "Type", "Target", "TargetMode"], elements[0].Attributes().Select(static a => a.Name.LocalName).ToArray());
        AssertSame(["Id", "Type", "Target"], elements[1].Attributes().Select(static a => a.Name.LocalName).ToArray());
    }

    // ----- names ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void GetItemName_NamesTheRelationshipsPartOfAPartAndOfThePackage()
    {
        Assert.AreEqual("_rels/.rels", RelationshipPartWriter.GetItemName(null));
        Assert.AreEqual("ppt/_rels/presentation.xml.rels", RelationshipPartWriter.GetItemName(PartName.Parse("/ppt/presentation.xml")));
        Assert.AreEqual("ppt/slides/_rels/slide1.xml.rels", RelationshipPartWriter.GetItemName(PartName.Parse("/ppt/slides/slide1.xml")));
        Assert.AreEqual("/ppt/slides/_rels/slide1.xml.rels", RelationshipPartWriter.GetPartName(PartName.Parse("/ppt/slides/slide1.xml")).Value);
        Assert.AreEqual("/_rels/.rels", RelationshipPartWriter.GetPartName(null).Value);
    }

    [TestMethod]
    public void GetItemName_ForTheDefaultPartName_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => RelationshipPartWriter.GetItemName(default(PartName)));
    }

    [TestMethod]
    public void Write_NullArguments_Throw()
    {
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipPartWriter.Write(null!, null, output));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipPartWriter.Write([], null, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipPartWriter.Write([null!], null, output));
    }
}
