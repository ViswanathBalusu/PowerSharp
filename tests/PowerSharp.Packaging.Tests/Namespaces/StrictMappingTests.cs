// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Packaging.Tests.Namespaces;

/// <summary>
/// Strict and Transitional packages (T06.03.08, FR-PKG-300 to FR-PKG-303, FR-PKG-306, FR-PKG-308): every row of the table of spec 06 section 6.9,
/// the mapping reader, the relationship types, and the detection of the conformance class. The expected namespace URIs are written out here from
/// the target namespaces of the ISO/IEC 29500-1:2016 Strict schemas and of the ECMA-376-1:2016 Transitional schemas, not taken from the code
/// under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-300")]
[Requirement("FR-PKG-301")]
[Requirement("FR-PKG-302")]
[Requirement("FR-PKG-303")]
[Requirement("FR-PKG-306")]
[Requirement("FR-PKG-308")]
public sealed class StrictMappingTests
{
    private const string PresentationContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideContentType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string TransitionalOfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string StrictOfficeDocument = "http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument";
    private const string RelsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string TransitionalP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string StrictP = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string TransitionalA = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string StrictA = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string TransitionalR = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictR = "http://purl.oclc.org/ooxml/officeDocument/relationships";

    // Vocabulary, Transitional target namespace, Strict target namespace: one row per row of the table of spec 06 section 6.9, from the schemas.
    private static readonly string[][] s_schemaTargets =
    [
        ["PresentationML", "http://schemas.openxmlformats.org/presentationml/2006/main", "http://purl.oclc.org/ooxml/presentationml/main"],
        ["DrawingML main", "http://schemas.openxmlformats.org/drawingml/2006/main", "http://purl.oclc.org/ooxml/drawingml/main"],
        ["DrawingML chart", "http://schemas.openxmlformats.org/drawingml/2006/chart", "http://purl.oclc.org/ooxml/drawingml/chart"],
        ["DrawingML chartDrawing", "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing", "http://purl.oclc.org/ooxml/drawingml/chartDrawing"],
        ["DrawingML diagram", "http://schemas.openxmlformats.org/drawingml/2006/diagram", "http://purl.oclc.org/ooxml/drawingml/diagram"],
        ["DrawingML picture", "http://schemas.openxmlformats.org/drawingml/2006/picture", "http://purl.oclc.org/ooxml/drawingml/picture"],
        ["DrawingML lockedCanvas", "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas", "http://purl.oclc.org/ooxml/drawingml/lockedCanvas"],
        ["Relationships (in markup)", "http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships"],
        ["Math", "http://schemas.openxmlformats.org/officeDocument/2006/math", "http://purl.oclc.org/ooxml/officeDocument/math"],
        ["Extended properties", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties", "http://purl.oclc.org/ooxml/officeDocument/extendedProperties"],
        ["Custom properties", "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties", "http://purl.oclc.org/ooxml/officeDocument/customProperties"],
        ["docPropsVTypes", "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes", "http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes"],
        ["Custom XML", "http://schemas.openxmlformats.org/officeDocument/2006/customXml", "http://purl.oclc.org/ooxml/officeDocument/customXml"],
        ["Shared types", "http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes", "http://purl.oclc.org/ooxml/officeDocument/sharedTypes"],
        ["SpreadsheetML (embedded chart data)", "http://schemas.openxmlformats.org/spreadsheetml/2006/main", "http://purl.oclc.org/ooxml/spreadsheetml/main"],
    ];

    // Namespaces that are the same in both classes (spec 06 section 6.9, last paragraph) and Office extensions: none of them may change.
    private static readonly string[] s_identicalNamespaces =
    [
        "http://schemas.openxmlformats.org/package/2006/relationships",
        "http://schemas.openxmlformats.org/package/2006/content-types",
        "http://schemas.openxmlformats.org/package/2006/metadata/core-properties",
        "http://schemas.openxmlformats.org/package/2006/digital-signature",
        "http://schemas.openxmlformats.org/markup-compatibility/2006",
        "http://schemas.microsoft.com/office/powerpoint/2010/main",
        "http://schemas.microsoft.com/office/drawing/2010/main",
        "http://www.w3.org/XML/1998/namespace",
        "http://purl.oclc.org/ooxml/",
        "",
    ];

    // ---- the table ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Table_HasEveryRowOfTheSpecificationInOrder()
    {
        Assert.AreEqual(s_schemaTargets.Length, OoxmlNamespaces.Table.Length);
        for (int i = 0; i < s_schemaTargets.Length; i++)
        {
            Assert.AreEqual(s_schemaTargets[i][0], OoxmlNamespaces.Table[i].Vocabulary);
            Assert.AreEqual(s_schemaTargets[i][1], OoxmlNamespaces.Table[i].Transitional);
            Assert.AreEqual(s_schemaTargets[i][2], OoxmlNamespaces.Table[i].Strict);
        }
    }

    [TestMethod]
    public void ToTransitional_MapsEveryStrictNamespaceOfTheTable()
    {
        foreach (string[] row in s_schemaTargets)
        {
            Assert.AreEqual(row[1], OoxmlNamespaces.ToTransitional(row[2]), row[0]);
            Assert.AreEqual(row[1], OoxmlNamespaces.ToTransitional(row[1]), row[0] + " (already Transitional)");
            Assert.IsTrue(OoxmlNamespaces.IsStrict(row[2]), row[0]);
            Assert.IsFalse(OoxmlNamespaces.IsStrict(row[1]), row[0]);
            Assert.IsTrue(OoxmlNamespaces.IsStrictFamily(row[2]), row[0]);
            Assert.IsFalse(OoxmlNamespaces.IsStrictFamily(row[1]), row[0]);
        }
    }

    [TestMethod]
    public void ToStrict_MapsEveryTransitionalNamespaceOfTheTable()
    {
        foreach (string[] row in s_schemaTargets)
        {
            Assert.AreEqual(row[2], OoxmlNamespaces.ToStrict(row[1]), row[0]);
            Assert.AreEqual(row[2], OoxmlNamespaces.ToStrict(row[2]), row[0] + " (already Strict)");
        }
    }

    [TestMethod]
    public void Mappings_LeaveOtherNamespacesAlone()
    {
        foreach (string uri in s_identicalNamespaces)
        {
            string copy = new([.. uri]);
            Assert.AreSame(copy, OoxmlNamespaces.ToTransitional(copy), uri);
            Assert.AreSame(copy, OoxmlNamespaces.ToStrict(copy), uri);
        }

        // A Strict URI of a vocabulary that the table does not list is in the Strict family but is not mapped.
        const string WordStrict = "http://purl.oclc.org/ooxml/wordprocessingml/main";
        Assert.IsTrue(OoxmlNamespaces.IsStrictFamily(WordStrict));
        Assert.IsFalse(OoxmlNamespaces.IsStrict(WordStrict));
        Assert.AreEqual(WordStrict, OoxmlNamespaces.ToTransitional(WordStrict));

        // The comparison is exact: case, a trailing slash and a different scheme are other URIs.
        Assert.AreEqual(StrictP.ToUpperInvariant(), OoxmlNamespaces.ToTransitional(StrictP.ToUpperInvariant()));
        Assert.AreEqual(StrictP + "/", OoxmlNamespaces.ToTransitional(StrictP + "/"));
        Assert.AreEqual("https://purl.oclc.org/ooxml/presentationml/main", OoxmlNamespaces.ToTransitional("https://purl.oclc.org/ooxml/presentationml/main"));
        Assert.IsFalse(OoxmlNamespaces.IsStrict(null));
        Assert.IsFalse(OoxmlNamespaces.IsStrictFamily(null));
        Assert.ThrowsExactly<ArgumentNullException>(() => OoxmlNamespaces.ToTransitional(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => OoxmlNamespaces.ToStrict(null!));
    }

    [TestMethod]
    [DataRow("slide", "slide")]
    [DataRow("slideMaster", "slideMaster")]
    [DataRow("slideLayout", "slideLayout")]
    [DataRow("notesSlide", "notesSlide")]
    [DataRow("image", "image")]
    [DataRow("theme", "theme")]
    [DataRow("chart", "chart")]
    [DataRow("hyperlink", "hyperlink")]
    [DataRow("presProps", "presProps")]
    [DataRow("tableStyles", "tableStyles")]
    [DataRow("officeDocument", "officeDocument")]
    [DataRow("extendedProperties", "extended-properties")]
    [DataRow("customProperties", "custom-properties")]
    public void RelationshipTypes_MapByTheNamePattern(string strictName, string transitionalName)
    {
        string strict = "http://purl.oclc.org/ooxml/officeDocument/relationships/" + strictName;
        string transitional = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/" + transitionalName;

        Assert.AreEqual(transitional, OoxmlNamespaces.ToTransitionalRelationshipType(strict));
        Assert.AreEqual(strict, OoxmlNamespaces.ToStrictRelationshipType(transitional));
        Assert.AreSame(transitional, OoxmlNamespaces.ToTransitionalRelationshipType(transitional));
        Assert.AreSame(strict, OoxmlNamespaces.ToStrictRelationshipType(strict));
    }

    // Measured: PowerPoint 16.0 writes this type in the package relationships of a Strict presentation.
    [TestMethod]
    public void RelationshipTypes_ThumbnailWithTheStrictPrefix_IsTheOpcType()
    {
        Assert.AreEqual(
            "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail",
            OoxmlNamespaces.ToTransitionalRelationshipType("http://purl.oclc.org/ooxml/officeDocument/relationships/metadata/thumbnail"));
    }

    [TestMethod]
    [DataRow("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties")]
    [DataRow("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail")]
    [DataRow("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin")]
    [DataRow("http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties")]
    [DataRow("http://purl.oclc.org/ooxml/officeDocument/relationships/")]
    [DataRow("http://purl.oclc.org/ooxml/officeDocument/relationships")]
    [DataRow("http://PURL.oclc.org/ooxml/officeDocument/relationships/slide")]
    [DataRow("http://purl.oclc.org/ooxml/officeDocument/Relationships/slide")]
    [DataRow("http://purl.oclc.org/ooxml/drawingml/main/slide")]
    [DataRow("http://example.com/relationships/slide")]
    [DataRow("")]
    public void RelationshipTypes_OtherTypesAreNeverChanged(string type)
    {
        string copy = new([.. type]);

        Assert.AreSame(copy, OoxmlNamespaces.ToTransitionalRelationshipType(copy));
        Assert.AreSame(copy, OoxmlNamespaces.ToStrictRelationshipType(copy));
    }

    [TestMethod]
    public void ValueSyntax_FollowsTheConformanceClass()
    {
        Assert.AreEqual(OoxmlValueSyntax.Transitional, ConformanceDetector.GetValueSyntax(ConformanceClass.Transitional));
        Assert.AreEqual(OoxmlValueSyntax.Strict, ConformanceDetector.GetValueSyntax(ConformanceClass.Strict));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ConformanceDetector.GetValueSyntax((ConformanceClass)7));
    }

    // ---- the reader ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Reader_PresentsEveryStrictNamespaceAsTransitional()
    {
        foreach (string[] row in s_schemaTargets)
        {
            string xml = $"<x:root xmlns:x=\"{row[2]}\" xmlns:y=\"{row[2]}\" y:attr=\"v\"><x:child/></x:root>";
            using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(xml)));

            Assert.IsTrue(reader.Read(), row[0]);
            Assert.AreEqual(row[1], reader.NamespaceURI, row[0]);
            Assert.AreEqual("root", reader.LocalName);
            Assert.AreEqual("x", reader.Prefix);
            Assert.AreEqual("x:root", reader.Name);
            Assert.AreEqual(row[1], reader.LookupNamespace("x"));
            Assert.AreEqual(row[1], reader.GetAttribute("xmlns:x"));
            Assert.AreEqual(row[1], reader.GetAttribute("xmlns:y"));
            Assert.AreEqual("v", reader.GetAttribute("attr", row[1]), "A lookup by the Transitional namespace finds the attribute written with the Strict one.");
            Assert.AreEqual("v", reader.GetAttribute("attr", row[2]));
            Assert.IsTrue(reader.Read());
            Assert.AreEqual(row[1], reader.NamespaceURI, row[0]);
            Assert.AreEqual("child", reader.LocalName);
        }
    }

    [TestMethod]
    public void Reader_MapsNamespaceDeclarationsThroughEveryAccessor()
    {
        string xml = $"<p:presentation xmlns:p=\"{StrictP}\" xmlns:a=\"{StrictA}\" xmlns=\"{StrictR}\" id=\"1\"/>";
        using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(xml)));
        Assert.IsTrue(reader.Read());

        Assert.AreEqual(TransitionalP, reader.NamespaceURI);
        Assert.AreEqual(4, reader.AttributeCount);
        Assert.AreEqual(TransitionalP, reader.GetAttribute("xmlns:p"));
        Assert.AreEqual(TransitionalA, reader.GetAttribute("xmlns:a"));
        Assert.AreEqual(TransitionalR, reader.GetAttribute("xmlns"));
        Assert.AreEqual(TransitionalP, reader.GetAttribute("p", "http://www.w3.org/2000/xmlns/"));
        Assert.AreEqual(TransitionalA, reader.LookupNamespace("a"));
        Assert.AreEqual(TransitionalR, reader.LookupNamespace(string.Empty));

        // By index, with the reader on the element and with the reader on an attribute: the position stays where it was.
        string?[] byIndex = [reader.GetAttribute(0), reader.GetAttribute(1), reader.GetAttribute(2), reader.GetAttribute(3)];
        CollectionAssert.AreEquivalent(new[] { TransitionalP, TransitionalA, TransitionalR, "1" }, byIndex);
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.IsTrue(reader.MoveToAttribute("id"));
        Assert.AreEqual(TransitionalP, reader.GetAttribute("xmlns:p"));
        string?[] onAttribute = [reader.GetAttribute(0), reader.GetAttribute(1), reader.GetAttribute(2), reader.GetAttribute(3)];
        CollectionAssert.AreEqual(byIndex, onAttribute);
        Assert.AreEqual("id", reader.Name);
        Assert.AreEqual("1", reader.Value);

        // The nodes of the declarations: value, and the value read as attribute text.
        Assert.IsTrue(reader.MoveToAttribute("xmlns:p"));
        Assert.AreEqual(TransitionalP, reader.Value);
        Assert.AreEqual("http://www.w3.org/2000/xmlns/", reader.NamespaceURI);
        Assert.IsTrue(reader.ReadAttributeValue());
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        Assert.AreEqual(TransitionalP, reader.Value);
        Assert.IsTrue(reader.MoveToAttribute("id"));
        Assert.IsTrue(reader.ReadAttributeValue());
        Assert.AreEqual("1", reader.Value);

        var seen = new List<string>();
        Assert.IsTrue(reader.MoveToFirstAttribute());
        do
        {
            seen.Add(reader.Name + "=" + reader.Value);
        }
        while (reader.MoveToNextAttribute());
        CollectionAssert.AreEquivalent(
            new[] { "xmlns:p=" + TransitionalP, "xmlns:a=" + TransitionalA, "xmlns=" + TransitionalR, "id=1" },
            seen);
        Assert.IsTrue(reader.MoveToElement());
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
    }

    [TestMethod]
    public void Reader_FindsAttributesByTheTransitionalNamespace()
    {
        string xml = $"<p:sldId xmlns:p=\"{StrictP}\" xmlns:r=\"{StrictR}\" id=\"256\" r:id=\"rId2\"/>";
        using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(xml)));
        Assert.IsTrue(reader.Read());

        Assert.AreEqual("rId2", reader.GetAttribute("id", TransitionalR));
        Assert.AreEqual("rId2", reader.GetAttribute("id", StrictR));
        Assert.AreEqual("256", reader.GetAttribute("id", string.Empty));
        Assert.IsNull(reader.GetAttribute("id", "http://schemas.openxmlformats.org/drawingml/2006/main"));
        Assert.IsTrue(reader.MoveToAttribute("id", TransitionalR));
        Assert.AreEqual("r:id", reader.Name);
        Assert.AreEqual(TransitionalR, reader.NamespaceURI);
        Assert.AreEqual("rId2", reader.Value);
        Assert.IsFalse(reader.MoveToAttribute("missing", TransitionalR));
        reader.MoveToAttribute(1);
        Assert.IsTrue(reader.MoveToElement());
        Assert.IsTrue(reader.MoveToAttribute("r:id"));
    }

    [TestMethod]
    public void Reader_LeavesEverythingElseAsItIs()
    {
        string xml = "<?xml version=\"1.0\"?>\n"
            + $"<p:presentation xmlns:p=\"{StrictP}\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" "
            + "xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" mc:Ignorable=\"p14\">\n"
            + $"  <p:note>see {StrictP} and {StrictA}</p:note><p14:ext uri=\"{StrictA}\"/>\n</p:presentation>";
        using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(xml), new XmlReaderSettings { IgnoreWhitespace = true }));

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.XmlDeclaration, reader.NodeType);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(0, reader.Depth);
        Assert.AreEqual(2, reader.LineNumber, "Line information is the wrapped reader's.");
        Assert.IsTrue(reader.HasLineInfo());
        Assert.AreEqual("p14", reader.GetAttribute("mc:Ignorable"));
        Assert.AreEqual("http://schemas.openxmlformats.org/markup-compatibility/2006", reader.LookupNamespace("mc"));
        Assert.AreEqual("http://schemas.openxmlformats.org/markup-compatibility/2006", reader.GetAttribute("xmlns:mc"));
        Assert.AreEqual("http://schemas.microsoft.com/office/powerpoint/2010/main", reader.GetAttribute("xmlns:p14"));
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(1, reader.Depth);
        Assert.AreEqual("note", reader.LocalName);
        Assert.AreEqual($"see {StrictP} and {StrictA}", reader.ReadElementContentAsString(), "Text is never rewritten.");
        Assert.AreEqual("ext", reader.LocalName);
        Assert.AreEqual("http://schemas.microsoft.com/office/powerpoint/2010/main", reader.NamespaceURI);
        Assert.AreEqual(StrictA, reader.GetAttribute("uri"), "The value of an attribute that merely holds a URI is not rewritten.");
    }

    [TestMethod]
    public void Reader_MixedStrictAndTransitionalPartsGiveTheSameNodes()
    {
        string strict = $"<p:sld xmlns:p=\"{StrictP}\" xmlns:a=\"{StrictA}\" xmlns:r=\"{StrictR}\"><p:cSld><a:t r:id=\"rId1\"/></p:cSld></p:sld>";
        string transitional = $"<p:sld xmlns:p=\"{TransitionalP}\" xmlns:a=\"{TransitionalA}\" xmlns:r=\"{TransitionalR}\"><p:cSld><a:t r:id=\"rId1\"/></p:cSld></p:sld>";

        // A part that mixes both classes: Strict PresentationML around Transitional DrawingML.
        string mixed = $"<p:sld xmlns:p=\"{StrictP}\" xmlns:a=\"{TransitionalA}\" xmlns:r=\"{TransitionalR}\"><p:cSld><a:t r:id=\"rId1\"/></p:cSld></p:sld>";

        string[] expected = ["Element p:sld " + TransitionalP, "Element p:cSld " + TransitionalP, "Element a:t " + TransitionalA, "Attribute r:id " + TransitionalR + " rId1", "EndElement p:cSld " + TransitionalP, "EndElement p:sld " + TransitionalP];
        CollectionAssert.AreEqual(expected, Walk(strict));
        CollectionAssert.AreEqual(expected, Walk(transitional));
        CollectionAssert.AreEqual(expected, Walk(mixed));
    }

    [TestMethod]
    public void Reader_DisposesTheWrappedReader()
    {
        var inner = XmlReader.Create(new StringReader("<a/>"));
        var reader = new NamespaceNormalizingReader(inner);
        _ = reader.Read();
        reader.Dispose();

        Assert.AreEqual(ReadState.Closed, inner.ReadState);
        Assert.ThrowsExactly<ArgumentNullException>(() => new NamespaceNormalizingReader(null!));
    }

    // ---- relationship parsing -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RelationshipsReader_MapsStrictTypesWhenAsked()
    {
        const string Slide = "http://purl.oclc.org/ooxml/officeDocument/relationships/slide";
        string xml = $"<Relationships xmlns=\"{RelsNs}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{StrictOfficeDocument}\" Target=\"ppt/presentation.xml\"/>"
            + $"<Relationship Id=\"rId2\" Type=\"{Slide}\" Target=\"slides/slide1.xml\"/>"
            + "<Relationship Id=\"rId3\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/extendedProperties\" Target=\"docProps/app.xml\"/>"
            + "<Relationship Id=\"rId4\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>"
            + $"<Relationship Id=\"rId5\" Type=\"{TransitionalOfficeDocument}\" Target=\"ppt/other.xml\"/>"
            + "<Relationship Id=\"rId6\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/hyperlink\" Target=\"https://example.com/\" TargetMode=\"External\"/>"
            + "</Relationships>";
        using OperationScope scope = NewScope(out _);

        RelationshipCollection read = Read(xml, scope, new RelationshipsReadOptions { NormalizeStrictTypes = true });

        Assert.AreEqual(6, read.Count);
        Assert.AreEqual(TransitionalOfficeDocument, read[0].Type);
        Assert.AreEqual(StrictOfficeDocument, read[0].OriginalType);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", read[1].Type);
        Assert.AreEqual(Slide, read[1].OriginalType);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties", read[2].Type);
        Assert.AreEqual("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", read[3].Type);
        Assert.IsNull(read[3].OriginalType, "OPC relationship types are identical in both classes.");
        Assert.AreEqual(TransitionalOfficeDocument, read[4].Type);
        Assert.IsNull(read[4].OriginalType);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", read[5].Type);
        Assert.AreEqual("https://example.com/", read[5].Target);
        Assert.AreEqual("/slides/slide1.xml", read[1].ResolvedTarget!.Value.Value, "Package relationships resolve against the package root.");
    }

    [TestMethod]
    public void RelationshipsReader_KeepsTypesAsWrittenByDefault()
    {
        string xml = $"<Relationships xmlns=\"{RelsNs}\"><Relationship Id=\"rId1\" Type=\"{StrictOfficeDocument}\" Target=\"ppt/presentation.xml\"/></Relationships>";
        using OperationScope scope = NewScope(out _);

        RelationshipCollection read = Read(xml, scope, options: null);

        Assert.AreEqual(StrictOfficeDocument, read[0].Type);
        Assert.IsNull(read[0].OriginalType);
        Assert.AreEqual(StrictOfficeDocument, Read(xml, scope, new RelationshipsReadOptions())[0].Type);
    }

    [TestMethod]
    public void RelationshipsReader_NormalizesBeforeTheKnownTypeCheck()
    {
        // The known type is Transitional; the written type is Strict with the case of a letter changed in the name: not the same type, and not known.
        const string Known = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
        string xml = $"<Relationships xmlns=\"{RelsNs}\">"
            + "<Relationship Id=\"rId1\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/slide\" Target=\"s1.xml\"/>"
            + "<Relationship Id=\"rId2\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/Slide\" Target=\"s2.xml\"/>"
            + "</Relationships>";
        using OperationScope scope = NewScope(out CollectingDiagnosticsSink sink);

        RelationshipCollection read = Read(xml, scope, new RelationshipsReadOptions { NormalizeStrictTypes = true, KnownTypes = [Known] });

        Assert.AreEqual(Known, read[0].Type);
        Assert.AreEqual(Known, read[1].Type, "The case of a known type is fixed after the mapping, as for a Transitional type (PS0634).");
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS0634"));
    }

    // ---- detection ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Classify_IsStrictForAStrictRootNamespaceOrTheConformanceAttribute()
    {
        foreach (string[] row in s_schemaTargets)
        {
            Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.Classify(row[2], null), row[0]);
            Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify(row[1], null), row[0]);
        }

        Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.Classify("http://purl.oclc.org/ooxml/wordprocessingml/main", null));
        Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.Classify(TransitionalP, "strict"));
        Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.Classify(StrictP, "transitional"));
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify(TransitionalP, "transitional"));
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify(TransitionalP, "Strict"), "The enumeration is case-sensitive.");
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify(TransitionalP, " strict"));
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify(null, null));
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify(string.Empty, string.Empty));
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.Classify("http://purl.oclc.org/ooxml/", null), "The family prefix alone is no namespace.");
    }

    [TestMethod]
    public void DetectFromMainPart_ReadsOnlyTheRootElement()
    {
        using OperationScope scope = NewScope(out _);

        Assert.AreEqual(ConformanceClass.Strict, Detect($"<p:presentation xmlns:p=\"{StrictP}\"/>", scope));
        Assert.AreEqual(ConformanceClass.Transitional, Detect($"<p:presentation xmlns:p=\"{TransitionalP}\"/>", scope));
        Assert.AreEqual(ConformanceClass.Strict, Detect($"<p:presentation xmlns:p=\"{TransitionalP}\" conformance=\"strict\"/>", scope));
        Assert.AreEqual(ConformanceClass.Strict, Detect($"<presentation xmlns=\"{StrictP}\"/>", scope));
        Assert.AreEqual(ConformanceClass.Transitional, Detect("<presentation/>", scope));

        // A declaration, a comment and a processing instruction come first; a byte order mark may precede them.
        Assert.AreEqual(ConformanceClass.Strict, Detect($"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<!-- c --><?pi x?>\n<p:presentation xmlns:p=\"{StrictP}\"/>", scope));
        byte[] withBom = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes($"<p:presentation xmlns:p=\"{StrictP}\"/>")];
        Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.DetectFromMainPart(new MemoryStream(withBom), scope));

        // An attribute in a namespace is not the conformance attribute; a Strict namespace deeper in the document does not count.
        Assert.AreEqual(ConformanceClass.Transitional, Detect($"<p:presentation xmlns:p=\"{TransitionalP}\" xmlns:x=\"urn:x\" x:conformance=\"strict\"/>", scope));
        Assert.AreEqual(ConformanceClass.Transitional, Detect($"<p:presentation xmlns:p=\"{TransitionalP}\"><a:x xmlns:a=\"{StrictA}\" conformance=\"strict\"/></p:presentation>", scope));

        // The rest of the part is never read: the document is cut off after the start tag.
        Assert.AreEqual(ConformanceClass.Strict, Detect($"<p:presentation xmlns:p=\"{StrictP}\" conformance=\"strict\"><p:sldMasterIdLst><p:sldMasterId", scope));
    }

    [TestMethod]
    public void DetectFromMainPart_GivesNoEvidenceWithoutARoot()
    {
        using OperationScope scope = NewScope(out _);

        Assert.IsNull(Detect(string.Empty, scope));
        Assert.IsNull(Detect("   ", scope));
        Assert.IsNull(Detect("<!-- only a comment -->", scope));
        Assert.IsNull(Detect("this is not xml", scope));
        Assert.IsNull(Detect("<p:presentation xmlns:p=\"urn:x\" a=\"1\" a=\"2\"/>", scope));
        Assert.IsNull(ConformanceDetector.DetectFromMainPart(new MemoryStream([0x00, 0x01, 0xFF, 0xFE, 0x80]), scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ConformanceDetector.DetectFromMainPart(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ConformanceDetector.DetectFromMainPart(new MemoryStream(), null!));
    }

    [TestMethod]
    public void DetectFromRelationships_UsesTheTypeOfTheMainRelationship()
    {
        using OperationScope scope = NewScope(out _);

        Assert.AreEqual(ConformanceClass.Strict, Class(MainRelationships(StrictOfficeDocument)));
        Assert.AreEqual(ConformanceClass.Transitional, Class(MainRelationships(TransitionalOfficeDocument)));
        Assert.AreEqual(ConformanceClass.Transitional, Class(MainRelationships("http://example.com/officeDocument")));
        Assert.AreEqual(ConformanceClass.Transitional, Class(new RelationshipCollection()));

        // A relationship that normalization changed still says what the package wrote.
        RelationshipCollection normalized = Read(
            $"<Relationships xmlns=\"{RelsNs}\"><Relationship Id=\"rId1\" Type=\"{StrictOfficeDocument}\" Target=\"ppt/presentation.xml\"/></Relationships>",
            scope,
            new RelationshipsReadOptions { NormalizeStrictTypes = true });
        Assert.AreEqual(TransitionalOfficeDocument, normalized[0].Type);
        Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.DetectFromRelationships(normalized));
        Assert.ThrowsExactly<ArgumentNullException>(() => ConformanceDetector.DetectFromRelationships(null!));
    }

    // ---- packages -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Package_StrictRootAndStrictRelationship_IsStrict()
    {
        using var run = new Run(Package(StrictOfficeDocument, $"<p:presentation xmlns:p=\"{StrictP}\"/>"));
        using OpcPackage package = run.Open();

        Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        Assert.AreEqual(OoxmlValueSyntax.Strict, package.ValueSyntax);
    }

    [TestMethod]
    public void Package_TheRootDecidesNotTheRelationshipType()
    {
        using (var run = new Run(Package(TransitionalOfficeDocument, $"<p:presentation xmlns:p=\"{StrictP}\"/>")))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(ConformanceClass.Strict, package.Conformance, "A Strict root with the Transitional type.");
        }

        using (var run = new Run(Package(StrictOfficeDocument, $"<p:presentation xmlns:p=\"{TransitionalP}\"/>")))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(ConformanceClass.Transitional, package.Conformance, "A Transitional root with the Strict type.");
            Assert.AreEqual(OoxmlValueSyntax.Transitional, package.ValueSyntax);
        }

        using (var run = new Run(Package(TransitionalOfficeDocument, $"<p:presentation xmlns:p=\"{TransitionalP}\" conformance=\"strict\"/>")))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(ConformanceClass.Strict, package.Conformance, "The conformance attribute.");
        }
    }

    [TestMethod]
    public void Package_FirstEditionPackageIsTransitional()
    {
        // ECMA-376 1st edition (2006): Transitional namespaces and relationship types, an early core-properties type, no conformance attribute.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(TransitionalOfficeDocument, "ppt/presentation.xml");
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties", "docProps/core.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<p:presentation xmlns:p=\"{TransitionalP}\" xmlns:a=\"{TransitionalA}\" xmlns:r=\"{TransitionalR}\" saveSubsetFonts=\"1\"/>");
        builder.AddPart("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open(PackageReadOptions.Default with { NormalizeStrictRelationshipTypes = true });

        Assert.AreEqual(ConformanceClass.Transitional, package.Conformance);
        Assert.AreEqual(OoxmlValueSyntax.Transitional, package.ValueSyntax);
        Assert.AreEqual("http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties", package.Relationships[1].Type);
        Assert.IsNull(package.Relationships[1].OriginalType);
    }

    [TestMethod]
    public void Package_WithoutAMainRelationship_IsTransitional()
    {
        var builder = new OpcBuilder();
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, $"<p:presentation xmlns:p=\"{StrictP}\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(ConformanceClass.Transitional, package.Conformance, "Nothing names the main part.");
    }

    [TestMethod]
    public void Package_MainPartWithoutEvidence_FallsBackToTheRelationshipType()
    {
        using (var run = new Run(Package(StrictOfficeDocument, "this is not xml")))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        }

        using (var run = new Run(Package(TransitionalOfficeDocument, "this is not xml")))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(ConformanceClass.Transitional, package.Conformance);
        }

        // The main part does not exist.
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(StrictOfficeDocument, "ppt/presentation.xml");
        builder.AddPart("/ppt/other.xml", PresentationContentType, $"<p:presentation xmlns:p=\"{TransitionalP}\"/>");
        using (var run = new Run(builder.Build()))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        }
    }

    [TestMethod]
    public void Package_NormalizedRelationshipTypesDoNotChangeTheClass()
    {
        using (var run = new Run(Package(StrictOfficeDocument, "this is not xml")))
        {
            using OpcPackage package = run.Open(PackageReadOptions.Default with { NormalizeStrictRelationshipTypes = true });
            Assert.AreEqual(TransitionalOfficeDocument, package.Relationships[0].Type);
            Assert.AreEqual(StrictOfficeDocument, package.Relationships[0].OriginalType);
            Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        }

        using (var run = new Run(Package(StrictOfficeDocument, $"<p:presentation xmlns:p=\"{StrictP}\"/>")))
        {
            using OpcPackage package = run.Open();
            Assert.AreEqual(StrictOfficeDocument, package.Relationships[0].Type, "Types are kept as written unless asked for.");
            Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        }
    }

    [TestMethod]
    public void Package_PartRelationshipTypesAreNormalizedToo()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(StrictOfficeDocument, "ppt/presentation.xml");
        var presentation = new BuilderPart("/ppt/presentation.xml", PresentationContentType, $"<p:presentation xmlns:p=\"{StrictP}\"/>");
        presentation.AddRelationship("http://purl.oclc.org/ooxml/officeDocument/relationships/slide", "slides/slide1.xml");
        builder.AddPart(presentation);
        builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, $"<p:sld xmlns:p=\"{StrictP}\"/>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open(PackageReadOptions.Default with { NormalizeStrictRelationshipTypes = true });

        Relationship slide = package.GetPart(PartName.Parse("/ppt/presentation.xml"))!.Relationships[0];

        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", slide.Type);
        Assert.AreEqual("http://purl.oclc.org/ooxml/officeDocument/relationships/slide", slide.OriginalType);
    }

    [TestMethod]
    public void Package_ContentTypesAreTheSameForBothClasses()
    {
        using var strictRun = new Run(Package(StrictOfficeDocument, $"<p:presentation xmlns:p=\"{StrictP}\"/>"));
        using var transitionalRun = new Run(Package(TransitionalOfficeDocument, $"<p:presentation xmlns:p=\"{TransitionalP}\"/>"));
        using OpcPackage strict = strictRun.Open(PackageReadOptions.Default with { NormalizeStrictRelationshipTypes = true });
        using OpcPackage transitional = transitionalRun.Open(PackageReadOptions.Default with { NormalizeStrictRelationshipTypes = true });

        Assert.AreEqual(ConformanceClass.Strict, strict.Conformance);
        Assert.AreEqual(ConformanceClass.Transitional, transitional.Conformance);
        Assert.AreEqual(PresentationContentType, strict.GetPart(PartName.Parse("/ppt/presentation.xml"))!.ContentType);
        Assert.AreEqual(strict.GetPart(PartName.Parse("/ppt/presentation.xml"))!.ContentType, transitional.GetPart(PartName.Parse("/ppt/presentation.xml"))!.ContentType);
        CollectionAssert.AreEqual(transitional.ContentTypes.Defaults.OrderBy(static p => p.Key).ToList(), strict.ContentTypes.Defaults.OrderBy(static p => p.Key).ToList());
        CollectionAssert.AreEqual(
            transitional.ContentTypes.Overrides.Select(static p => p.Key.Value + "=" + p.Value).ToList(),
            strict.ContentTypes.Overrides.Select(static p => p.Key.Value + "=" + p.Value).ToList());
    }

    [TestMethod]
    public void Package_MixedStrictAndTransitionalPartsReadAsOneVocabulary()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(StrictOfficeDocument, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, $"<p:presentation xmlns:p=\"{StrictP}\" xmlns:r=\"{StrictR}\"><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst></p:presentation>");
        builder.AddPart("/ppt/slides/slide1.xml", SlideContentType, $"<p:sld xmlns:p=\"{TransitionalP}\" xmlns:r=\"{TransitionalR}\"><p:cSld r:id=\"rId2\"/></p:sld>");
        using var run = new Run(builder.Build());
        using OpcPackage package = run.Open();

        Assert.AreEqual(ConformanceClass.Strict, package.Conformance, "The main part decides for the package; the other parts are read as they are.");
        string[] presentation = WalkPart(package, "/ppt/presentation.xml", run.Scope);
        string[] slide = WalkPart(package, "/ppt/slides/slide1.xml", run.Scope);
        CollectionAssert.AreEqual(
            new[] { "Element p:presentation " + TransitionalP, "Element p:sldIdLst " + TransitionalP, "Element p:sldId " + TransitionalP, "Attribute r:id " + TransitionalR + " rId2", "EndElement p:sldIdLst " + TransitionalP, "EndElement p:presentation " + TransitionalP },
            presentation.Where(static l => !l.StartsWith("Attribute id", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEqual(
            new[] { "Element p:sld " + TransitionalP, "Element p:cSld " + TransitionalP, "Attribute r:id " + TransitionalR + " rId2", "EndElement p:sld " + TransitionalP },
            slide);
    }

    [TestMethod]
    public void Package_AfterDispose_UsesTheRelationshipTypeWithoutReadingThePart()
    {
        var run = new Run(Package(StrictOfficeDocument, $"<p:presentation xmlns:p=\"{TransitionalP}\"/>"));
        OpcPackage package = run.Open();
        package.Dispose();

        Assert.AreEqual(ConformanceClass.Strict, package.Conformance, "The part cannot be read any more; the Strict type decides.");
        run.Dispose();
    }

    [TestMethod]
    public void Package_ConformanceIsDetectedOnceAndNotAtOpen()
    {
        using var run = new Run(Package(StrictOfficeDocument, $"<p:presentation xmlns:p=\"{StrictP}\"/>"));
        using OpcPackage package = run.Open();
        OpcPart main = package.GetPart(PartName.Parse("/ppt/presentation.xml"))!;

        Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        Assert.AreEqual(ConformanceClass.Strict, package.Conformance);
        Assert.IsFalse(main.IsModified);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------------

    private static byte[] Package(string mainType, string mainXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(mainType, "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", PresentationContentType, mainXml);
        return builder.Build();
    }

    private static OperationScope NewScope(out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static RelationshipCollection Read(string xml, OperationScope scope, RelationshipsReadOptions? options)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return RelationshipsReader.Read(stream, PartName.PackageRelationships, scope, options);
    }

    private static ConformanceClass? Detect(string xml, OperationScope scope)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return ConformanceDetector.DetectFromMainPart(stream, scope, "/ppt/presentation.xml");
    }

    private static ConformanceClass Class(RelationshipCollection relationships)
    {
        return ConformanceDetector.DetectFromRelationships(relationships);
    }

    private static RelationshipCollection MainRelationships(string type)
    {
        using OperationScope scope = NewScope(out _);
        return Read($"<Relationships xmlns=\"{RelsNs}\"><Relationship Id=\"rId1\" Type=\"{type}\" Target=\"ppt/presentation.xml\"/></Relationships>", scope, null);
    }

    // The nodes of a document as the normalizing reader presents them: kind, qualified name, namespace, and the value of attributes.
    private static string[] Walk(string xml)
    {
        using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(xml)));
        return WalkReader(reader);
    }

    private static string[] WalkPart(OpcPackage package, string name, OperationScope scope)
    {
        using Stream stream = package.GetPart(PartName.Parse(name))!.OpenRead();
        using var reader = new NamespaceNormalizingReader(PowerSharp.Packaging.Xml.SafeXml.CreateReader(stream, PowerSharp.Packaging.Xml.SafeXmlReaderOptions.Default, scope, name));
        return WalkReader(reader);
    }

    private static string[] WalkReader(XmlReader reader)
    {
        var nodes = new List<string>();
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    nodes.Add("Element " + reader.Name + " " + reader.NamespaceURI);
                    if (reader.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (!string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
                            {
                                nodes.Add("Attribute " + reader.Name + " " + reader.NamespaceURI + " " + reader.Value);
                            }
                        }
                        while (reader.MoveToNextAttribute());
                        _ = reader.MoveToElement();
                    }

                    break;
                case XmlNodeType.EndElement:
                    nodes.Add("EndElement " + reader.Name + " " + reader.NamespaceURI);
                    break;
                default:
                    break;
            }
        }

        return [.. nodes];
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(byte[] package)
        {
            _source = new MemoryStream(package, writable: false);
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Open(PackageReadOptions? options = null)
        {
            return OpcPackage.Open(_source, options ?? PackageReadOptions.Default, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
