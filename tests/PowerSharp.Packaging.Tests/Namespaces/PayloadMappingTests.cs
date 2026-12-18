// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Namespaces;

/// <summary>
/// Mapping the namespaces of preserved payloads to the class that is written (T06.08.03, FR-PKG-307): the declarations of the text of a payload are
/// rewritten between the Strict and the Transitional spelling, in both directions, and nothing else is touched. The URIs are written out here from
/// the target namespaces of the ISO/IEC 29500-1:2016 Strict schemas and of the ECMA-376-1:2016 Transitional schemas; the expected texts are written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-307")]
public sealed class PayloadMappingTests
{
    private const string TransitionalP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string StrictP = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string TransitionalA = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string StrictA = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string TransitionalR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictR = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string TransitionalC = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string StrictC = "http://purl.oclc.org/ooxml/drawingml/chart";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    // Transitional and Strict target namespaces, one row per row of the table of spec 06 section 6.9, from the schemas.
    private static readonly string[][] s_schemaTargets =
    [
        [TransitionalP, StrictP],
        [TransitionalA, StrictA],
        [TransitionalC, StrictC],
        ["http://schemas.openxmlformats.org/drawingml/2006/chartDrawing", "http://purl.oclc.org/ooxml/drawingml/chartDrawing"],
        ["http://schemas.openxmlformats.org/drawingml/2006/diagram", "http://purl.oclc.org/ooxml/drawingml/diagram"],
        ["http://schemas.openxmlformats.org/drawingml/2006/picture", "http://purl.oclc.org/ooxml/drawingml/picture"],
        ["http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas", "http://purl.oclc.org/ooxml/drawingml/lockedCanvas"],
        [TransitionalR, StrictR],
        ["http://schemas.openxmlformats.org/officeDocument/2006/math", "http://purl.oclc.org/ooxml/officeDocument/math"],
        ["http://schemas.openxmlformats.org/officeDocument/2006/extended-properties", "http://purl.oclc.org/ooxml/officeDocument/extendedProperties"],
        ["http://schemas.openxmlformats.org/officeDocument/2006/custom-properties", "http://purl.oclc.org/ooxml/officeDocument/customProperties"],
        ["http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes", "http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes"],
        ["http://schemas.openxmlformats.org/officeDocument/2006/customXml", "http://purl.oclc.org/ooxml/officeDocument/customXml"],
        ["http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes", "http://purl.oclc.org/ooxml/officeDocument/sharedTypes"],
        ["http://schemas.openxmlformats.org/spreadsheetml/2006/main", "http://purl.oclc.org/ooxml/spreadsheetml/main"],
    ];

    private static string NamespaceOfRoot(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment });
        _ = reader.MoveToContent();
        return reader.NamespaceURI;
    }

    [TestMethod]
    public void MapXml_RewritesEveryDeclarationOfTheTable_ToStrict()
    {
        foreach (string[] row in s_schemaTargets)
        {
            string transitional = "<x:e xmlns:x=\"" + row[0] + "\" a=\"1\"><x:f/></x:e>";
            string expected = "<x:e xmlns:x=\"" + row[1] + "\" a=\"1\"><x:f/></x:e>";
            Assert.AreEqual(expected, PayloadNamespaceMapper.MapXml(transitional, ConformanceClass.Strict), row[0]);
            Assert.AreEqual(row[1], NamespaceOfRoot(PayloadNamespaceMapper.MapXml(transitional, ConformanceClass.Strict)), row[0]);
        }
    }

    [TestMethod]
    public void MapXml_RewritesEveryDeclarationOfTheTable_ToTransitional()
    {
        foreach (string[] row in s_schemaTargets)
        {
            string strict = "<x:e xmlns:x=\"" + row[1] + "\"><x:f/></x:e>";
            string expected = "<x:e xmlns:x=\"" + row[0] + "\"><x:f/></x:e>";
            Assert.AreEqual(expected, PayloadNamespaceMapper.MapXml(strict, ConformanceClass.Transitional), row[1]);
            Assert.AreEqual(row[0], NamespaceOfRoot(PayloadNamespaceMapper.MapXml(strict, ConformanceClass.Transitional)), row[1]);
        }
    }

    [TestMethod]
    public void MapXml_RewritesDefaultAndPrefixedDeclarationsAtAnyDepth_AndOnlyThose()
    {
        const string Input =
            "<p14:foo xmlns:p14=\"" + P14 + "\" xmlns=\"" + TransitionalP + "\" xmlns:a=\"" + TransitionalA + "\" xmlns:r=\"" + TransitionalR + "\">"
            + "<a:t r:id=\"rId2\">" + TransitionalA + "</a:t>"
            + "<inner xmlns:c=\"" + TransitionalC + "\"><c:chart/></inner>"
            + "</p14:foo>";
        const string Expected =
            "<p14:foo xmlns:p14=\"" + P14 + "\" xmlns=\"" + StrictP + "\" xmlns:a=\"" + StrictA + "\" xmlns:r=\"" + StrictR + "\">"
            + "<a:t r:id=\"rId2\">" + TransitionalA + "</a:t>"
            + "<inner xmlns:c=\"" + StrictC + "\"><c:chart/></inner>"
            + "</p14:foo>";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_LeavesAttributeValuesAndTextAlone_EvenWhenTheyAreUris()
    {
        const string Input =
            "<a:graphicData xmlns:a=\"" + TransitionalA + "\" uri=\"" + TransitionalC + "\" type=\"" + TransitionalR + "/image\">"
            + TransitionalA + "<![CDATA[ xmlns:a=\"" + TransitionalA + "\" ]]></a:graphicData>";
        const string Expected =
            "<a:graphicData xmlns:a=\"" + StrictA + "\" uri=\"" + TransitionalC + "\" type=\"" + TransitionalR + "/image\">"
            + TransitionalA + "<![CDATA[ xmlns:a=\"" + TransitionalA + "\" ]]></a:graphicData>";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_LeavesAttributesThatMerelyContainOrResembleXmlnsAlone()
    {
        const string Input = "<e xmlns:a=\"" + TransitionalA + "\" a:xmlns=\"" + TransitionalP + "\" xmlnsx=\"" + TransitionalP + "\" xmlns-a=\"" + TransitionalP + "\"/>";
        const string Expected = "<e xmlns:a=\"" + StrictA + "\" a:xmlns=\"" + TransitionalP + "\" xmlnsx=\"" + TransitionalP + "\" xmlns-a=\"" + TransitionalP + "\"/>";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_SkipsCommentsProcessingInstructionsAndCdata()
    {
        const string Input =
            "<?xml version=\"1.0\"?><!-- <e xmlns:a=\"" + TransitionalA + "\"> --><?target <e xmlns:a=\"" + TransitionalA + "\"> ?>"
            + "<e xmlns:a=\"" + TransitionalA + "\"><![CDATA[<e xmlns:a=\"" + TransitionalA + "\">]]><!--> --><f xmlns:p=\"" + TransitionalP + "\"/></e>";
        const string Expected =
            "<?xml version=\"1.0\"?><!-- <e xmlns:a=\"" + TransitionalA + "\"> --><?target <e xmlns:a=\"" + TransitionalA + "\"> ?>"
            + "<e xmlns:a=\"" + StrictA + "\"><![CDATA[<e xmlns:a=\"" + TransitionalA + "\">]]><!--> --><f xmlns:p=\"" + StrictP + "\"/></e>";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_HandlesQuotesWhiteSpaceAndMarkupCharactersInsideTags()
    {
        const string Input = "<e\r\n  title='a > b \"quoted\"'  xmlns:a\t=\r\n'" + TransitionalA + "'\n note=\"x/>y\" xmlns:p = \"" + TransitionalP + "\" />";
        const string Expected = "<e\r\n  title='a > b \"quoted\"'  xmlns:a\t=\r\n'" + StrictA + "'\n note=\"x/>y\" xmlns:p = \"" + StrictP + "\" />";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_ResolvesReferencesInADeclarationValue_AndWritesThePlainUri()
    {
        // 'h' as a hexadecimal reference, ':' as a decimal one, and a '&amp;' elsewhere in the same tag.
        const string Input = "<e xmlns:a=\"&#x68;ttp&#58;//schemas.openxmlformats.org/drawingml/2006/main\" xmlns:q=\"http://example.com/?a=1&amp;b=2\"/>";
        const string Expected = "<e xmlns:a=\"" + StrictA + "\" xmlns:q=\"http://example.com/?a=1&amp;b=2\"/>";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_LeavesAValueWithAReferenceThatIsNotAnXmlReferenceAlone()
    {
        string[] texts =
        [
            "<e xmlns:a=\"" + TransitionalA + "&nbsp;\"/>",
            "<e xmlns:a=\"" + TransitionalA + "&#xD800;\"/>",
            "<e xmlns:a=\"" + TransitionalA + "&#110000000;\"/>",
            "<e xmlns:a=\"" + TransitionalA + "&#;\"/>",
            "<e xmlns:a=\"" + TransitionalA + "&amp\"/>",
            "<e xmlns:a=\"&;" + TransitionalA + "\"/>",
        ];
        foreach (string text in texts)
        {
            Assert.AreSame(text, PayloadNamespaceMapper.MapXml(text, ConformanceClass.Strict), text);
        }
    }

    [TestMethod]
    public void MapXml_MapsTheStartTagOfAProcessContentWrapper_ThatHasNoEndTag()
    {
        const string Input = "<p:wrap xmlns:p=\"" + TransitionalP + "\" a=\"1\">";
        Assert.AreEqual("<p:wrap xmlns:p=\"" + StrictP + "\" a=\"1\">", PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
        Assert.AreEqual("<p:wrap xmlns:p=\"" + TransitionalP + "\" a=\"1\">", PayloadNamespaceMapper.MapXml("<p:wrap xmlns:p=\"" + StrictP + "\" a=\"1\">", ConformanceClass.Transitional));
    }

    [TestMethod]
    public void MapXml_MapsTheDeclarationsInsideAnAlternateContentBlock_AndKeepsTheMarkupCompatibilityOnes()
    {
        const string Input =
            "<mc:AlternateContent xmlns:mc=\"" + Mc + "\" xmlns:p=\"" + TransitionalP + "\" xmlns:p14=\"" + P14 + "\">"
            + "<mc:Choice Requires=\"p14\"><p14:media/></mc:Choice>"
            + "<mc:Fallback><p:pic xmlns:a=\"" + TransitionalA + "\"/></mc:Fallback></mc:AlternateContent>";
        const string Expected =
            "<mc:AlternateContent xmlns:mc=\"" + Mc + "\" xmlns:p=\"" + StrictP + "\" xmlns:p14=\"" + P14 + "\">"
            + "<mc:Choice Requires=\"p14\"><p14:media/></mc:Choice>"
            + "<mc:Fallback><p:pic xmlns:a=\"" + StrictA + "\"/></mc:Fallback></mc:AlternateContent>";

        Assert.AreEqual(Expected, PayloadNamespaceMapper.MapXml(Input, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_ATextInTheRightClassAlready_ComesBackAsTheSameInstance()
    {
        string strict = "<c:chart xmlns:c=\"" + StrictC + "\" xmlns:p14=\"" + P14 + "\"/>";
        string transitional = "<c:chart xmlns:c=\"" + TransitionalC + "\" xmlns:p14=\"" + P14 + "\"/>";
        string noDeclarations = "<p14:foo a=\"" + TransitionalA + "\"/>";

        Assert.AreSame(strict, PayloadNamespaceMapper.MapXml(strict, ConformanceClass.Strict));
        Assert.AreSame(transitional, PayloadNamespaceMapper.MapXml(transitional, ConformanceClass.Transitional));
        Assert.AreSame(noDeclarations, PayloadNamespaceMapper.MapXml(noDeclarations, ConformanceClass.Strict));
        Assert.AreSame(noDeclarations, PayloadNamespaceMapper.MapXml(noDeclarations, ConformanceClass.Transitional));
        Assert.AreEqual(string.Empty, PayloadNamespaceMapper.MapXml(string.Empty, ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_APayloadReadFromAStrictPackageIsMappedWhenTheOtherClassIsWritten_AndBackAgain()
    {
        // The text as read from a Strict package: the payload keeps its Strict URIs; written as Transitional they are mapped, written as Strict they stay.
        string strict = "<c:chartSpace xmlns:c=\"" + StrictC + "\" xmlns:a=\"" + StrictA + "\" xmlns:r=\"" + StrictR + "\"><c:chart r:id=\"rId1\"/></c:chartSpace>";
        string transitional = "<c:chartSpace xmlns:c=\"" + TransitionalC + "\" xmlns:a=\"" + TransitionalA + "\" xmlns:r=\"" + TransitionalR + "\"><c:chart r:id=\"rId1\"/></c:chartSpace>";

        Assert.AreSame(strict, PayloadNamespaceMapper.MapXml(strict, ConformanceClass.Strict));
        Assert.AreEqual(transitional, PayloadNamespaceMapper.MapXml(strict, ConformanceClass.Transitional));
        Assert.AreEqual(strict, PayloadNamespaceMapper.MapXml(transitional, ConformanceClass.Strict));
        Assert.AreEqual(strict, PayloadNamespaceMapper.MapXml(PayloadNamespaceMapper.MapXml(strict, ConformanceClass.Transitional), ConformanceClass.Strict));
    }

    [TestMethod]
    public void MapXml_StopsAtDamagedMarkup_AndCopiesTheRest()
    {
        // Every text is cut off or broken after at least one declaration that can be mapped.
        (string Text, string Expected)[] cases =
        [
            ("<a xmlns:p=\"" + TransitionalP + "\" b=\"cut", "<a xmlns:p=\"" + StrictP + "\" b=\"cut"),
            ("<a xmlns:p=\"" + TransitionalP + "\" b", "<a xmlns:p=\"" + StrictP + "\" b"),
            ("<a xmlns:p=\"" + TransitionalP + "\" b=", "<a xmlns:p=\"" + StrictP + "\" b="),
            ("<a xmlns:p=\"" + TransitionalP + "\" b=x xmlns:a=\"" + TransitionalA + "\"/>", "<a xmlns:p=\"" + StrictP + "\" b=x xmlns:a=\"" + TransitionalA + "\"/>"),
            ("<a xmlns:p=\"" + TransitionalP + "\" =\"1\"><b xmlns:a=\"" + TransitionalA + "\"/>", "<a xmlns:p=\"" + StrictP + "\" =\"1\"><b xmlns:a=\"" + StrictA + "\"/>"),
            ("<a xmlns:p=\"" + TransitionalP + "\"", "<a xmlns:p=\"" + StrictP + "\""),
            ("<a xmlns:p=\"" + TransitionalP[..30], "<a xmlns:p=\"" + TransitionalP[..30]),
            ("<!-- cut <a xmlns:p=\"" + TransitionalP + "\"/>", "<!-- cut <a xmlns:p=\"" + TransitionalP + "\"/>"),
            ("<![CDATA[ cut <a xmlns:p=\"" + TransitionalP + "\"/>", "<![CDATA[ cut <a xmlns:p=\"" + TransitionalP + "\"/>"),
            ("<?cut <a xmlns:p=\"" + TransitionalP + "\"/>", "<?cut <a xmlns:p=\"" + TransitionalP + "\"/>"),
            ("</", "</"),
            ("<", "<"),
            ("<a", "<a"),
            ("<a ", "<a "),
            ("text <<<>>>", "text <<<>>>"),
        ];
        foreach ((string text, string expected) in cases)
        {
            Assert.AreEqual(expected, PayloadNamespaceMapper.MapXml(text, ConformanceClass.Strict), text);
        }
    }

    [TestMethod]
    public void MapXml_RefusesNullAndAnUndefinedClass()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PayloadNamespaceMapper.MapXml(null!, ConformanceClass.Strict));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PayloadNamespaceMapper.MapXml("<a/>", (ConformanceClass)5));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PayloadNamespaceMapper.MapNamespaceUri(null!, ConformanceClass.Strict));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PayloadNamespaceMapper.MapNamespaceUri(TransitionalP, (ConformanceClass)5));
    }

    [TestMethod]
    public void MapNamespaceUri_MapsTheTableBothWays_AndLeavesOtherNamespacesTheSameInstance()
    {
        foreach (string[] row in s_schemaTargets)
        {
            Assert.AreEqual(row[1], PayloadNamespaceMapper.MapNamespaceUri(row[0], ConformanceClass.Strict), row[0]);
            Assert.AreEqual(row[0], PayloadNamespaceMapper.MapNamespaceUri(row[1], ConformanceClass.Transitional), row[1]);
            Assert.AreEqual(row[1], PayloadNamespaceMapper.MapNamespaceUri(row[1], ConformanceClass.Strict), "already Strict");
            Assert.AreEqual(row[0], PayloadNamespaceMapper.MapNamespaceUri(row[0], ConformanceClass.Transitional), "already Transitional");
        }

        string[] unchanged =
        [
            P14,
            Mc,
            "http://schemas.openxmlformats.org/package/2006/relationships",
            "http://purl.oclc.org/ooxml/wordprocessingml/main",
            string.Empty,
        ];
        foreach (string uri in unchanged)
        {
            Assert.AreSame(uri, PayloadNamespaceMapper.MapNamespaceUri(uri, ConformanceClass.Strict), uri);
            Assert.AreSame(uri, PayloadNamespaceMapper.MapNamespaceUri(uri, ConformanceClass.Transitional), uri);
        }
    }

    [TestMethod]
    public void MapXml_CopiesAHugeTextWithoutDeclarationsUnchanged()
    {
        string text = "<root>" + new string('x', 1_000_000) + "<a b=\"" + new string('y', 100_000) + "\"/></root>";
        Assert.AreSame(text, PayloadNamespaceMapper.MapXml(text, ConformanceClass.Strict));
    }
}
