// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="RelationshipTransform"/> (T32.05.02, FR-SEC-112): the Relationships Transform of ECMA-376-2:2021 clause 13.2.4.24 selects by
/// <c>SourceId</c> and <c>SourceType</c>, removes everything else, sorts by <c>Id</c> and adds the default <c>TargetMode</c>. The output is
/// canonicalized with the C14N 1.0 transform of System.Security.Cryptography.Xml, and the expected canonical bytes are written out by hand from the
/// steps of the standard and the rules of Canonical XML 1.0 (attributes in name order, every element as a start tag and an end tag, the
/// Relationships namespace declared on the root). No PowerPoint-signed fixture is in the repository, so the inputs are relationships parts in the
/// form PowerPoint writes them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-112")]
public sealed class RelationshipTransformTests
{
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string SignatureNamespace = "http://schemas.openxmlformats.org/package/2006/digital-signature";
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string CoreProperties = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
    private const string ExtendedProperties = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties";
    private const string Origin = "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin";
    private const string Slide = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string Hyperlink = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";

    // The package relationships part of a signed deck as PowerPoint writes it (declaration, one line per relationship here for readability), with
    // the relationships out of Id order.
    private const string PackageRelationships =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
        + "<Relationships xmlns=\"" + RelationshipsNamespace + "\">\r\n"
        + "  <Relationship Id=\"rId3\" Type=\"" + ExtendedProperties + "\" Target=\"docProps/app.xml\"/>\r\n"
        + "  <Relationship Id=\"rId2\" Type=\"" + CoreProperties + "\" Target=\"docProps/core.xml\"/>\r\n"
        + "  <Relationship Id=\"rId1\" Type=\"" + OfficeDocument + "\" Target=\"ppt/presentation.xml\"/>\r\n"
        + "  <Relationship Id=\"rId4\" Type=\"" + Origin + "\" Target=\"_xmlsignatures/origin.sigs\"/>\r\n"
        + "</Relationships>";

    private const string CanonicalRoot = "<Relationships xmlns=\"" + RelationshipsNamespace + "\">";

    private static OperationScope NewScope(ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static string Transform(string xml, string[] ids, string[]? types = null, OperationScope? scope = null)
    {
        using OperationScope own = NewScope();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        XmlDocument? output = RelationshipTransform.Apply(input, new RelationshipSelection(ids, types ?? []), scope ?? own);
        Assert.IsNotNull(output);
        return Canonical(output);
    }

    // Canonical XML 1.0 without comments, by the transform of System.Security.Cryptography.Xml.
    private static string Canonical(XmlDocument document)
    {
        var c14n = new XmlDsigC14NTransform();
        c14n.LoadInput(document);
        using var output = (Stream)c14n.GetOutput(typeof(Stream));
        using var copy = new MemoryStream();
        output.CopyTo(copy);
        return Encoding.UTF8.GetString(copy.ToArray());
    }

    private static string Element(string id, string target, string targetMode, string type)
    {
        return "<Relationship Id=\"" + id + "\" Target=\"" + target + "\" TargetMode=\"" + targetMode + "\" Type=\"" + type + "\"></Relationship>";
    }

    // ---- selection, order, default TargetMode ----

    [TestMethod]
    public void Apply_PackageRelationshipsSelectedById_KeepsTheSelectedSortedWithDefaultTargetMode()
    {
        // PowerPoint signs the package relationships part listing every relationship but the signature origin by SourceId.
        string canonical = Transform(PackageRelationships, ["rId1", "rId2", "rId3"]);

        string expected = CanonicalRoot
            + Element("rId1", "ppt/presentation.xml", "Internal", OfficeDocument)
            + Element("rId2", "docProps/core.xml", "Internal", CoreProperties)
            + Element("rId3", "docProps/app.xml", "Internal", ExtendedProperties)
            + "</Relationships>";
        Assert.AreEqual(expected, canonical);
    }

    [TestMethod]
    public void Apply_SelectedByType_KeepsEveryRelationshipOfThatType()
    {
        string canonical = Transform(PackageRelationships, [], [CoreProperties, Origin]);

        string expected = CanonicalRoot
            + Element("rId2", "docProps/core.xml", "Internal", CoreProperties)
            + Element("rId4", "_xmlsignatures/origin.sigs", "Internal", Origin)
            + "</Relationships>";
        Assert.AreEqual(expected, canonical);
    }

    [TestMethod]
    public void Apply_IdOrTypeSelects_EachRelationshipOnce()
    {
        // rId1 is selected by its Id and by its type; it is written once.
        string canonical = Transform(PackageRelationships, ["rId1", "rId1"], [OfficeDocument]);

        Assert.AreEqual(CanonicalRoot + Element("rId1", "ppt/presentation.xml", "Internal", OfficeDocument) + "</Relationships>", canonical);
    }

    [TestMethod]
    public void Apply_ExternalAndExplicitTargetModes_AreKeptAsWritten()
    {
        const string Xml =
            "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
            + "<Relationship Id=\"rId9\" Type=\"" + Hyperlink + "\" Target=\"http://example.com/a?b=c&amp;d=e\" TargetMode=\"External\"/>"
            + "<Relationship Id=\"rId7\" Type=\"" + Slide + "\" Target=\"slides/slide1.xml\" TargetMode=\"Internal\"/>"
            + "</Relationships>";

        string canonical = Transform(Xml, ["rId7", "rId9"]);

        string expected = CanonicalRoot
            + Element("rId7", "slides/slide1.xml", "Internal", Slide)
            + Element("rId9", "http://example.com/a?b=c&amp;d=e", "External", Hyperlink)
            + "</Relationships>";
        Assert.AreEqual(expected, canonical);
    }

    [TestMethod]
    public void Apply_SelectorsMatchWithoutRegardToAsciiCase()
    {
        // ECMA-376 Part 2 clause 10.6: "Matching is ASCII case-insensitive"; A to Z only (clause 3.3.11), so U+00C4 does not match U+00E4.
        const string Xml =
            "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
            + "<Relationship Id=\"RID1\" Type=\"T\" Target=\"a.xml\"/>"
            + "<Relationship Id=\"r2\" Type=\"URN:Kind\" Target=\"b.xml\"/>"
            + "<Relationship Id=\"\u00C4\" Type=\"U\" Target=\"c.xml\"/>"
            + "</Relationships>";

        string canonical = Transform(Xml, ["rid1", "\u00E4"], ["urn:kind"]);

        Assert.AreEqual(CanonicalRoot + Element("RID1", "a.xml", "Internal", "T") + Element("r2", "b.xml", "Internal", "URN:Kind") + "</Relationships>", canonical);
    }

    [TestMethod]
    [DataRow("Target=\"https://example.com/", "Target=\"https://example.org/")]
    [DataRow("</Relationships>", "<Relationship Id=\"RID7\" Type=\"T\" Target=\"evil\" TargetMode=\"External\"/></Relationships>")]
    public void ATamperedSignedRelationship_IsDetected(string from, string to)
    {
        const string Item = "ppt/slides/_rels/slide1.xml.rels";
        byte[] signed = SigningTestPackage.Sign(SigningTestPackage.Unsigned(), new SignatureRequest(TestSignatureBuilder.RsaCertificate));
        Assert.AreEqual(SignatureValidity.Valid, Assert.ContainsSingle(SigningTestPackage.Verify(signed, TestSignatureBuilder.RsaCertificate)).Validity);
        string xml = SigningTestPackage.Read(signed, Item)!;
        Assert.Contains(from, xml);

        byte[] tampered = SigningTestPackage.Replace(signed, Item, xml.Replace(from, to, StringComparison.Ordinal));

        Assert.AreEqual(SignatureValidity.Invalid, Assert.ContainsSingle(SigningTestPackage.Verify(tampered, TestSignatureBuilder.RsaCertificate)).Validity);
    }

    [TestMethod]
    public void Apply_IdsSortInAscendingOrdinalOrder()
    {
        const string Xml =
            "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
            + "<Relationship Id=\"rId2\" Type=\"T\" Target=\"b.xml\"/>"
            + "<Relationship Id=\"rId10\" Type=\"T\" Target=\"c.xml\"/>"
            + "<Relationship Id=\"rId1\" Type=\"T\" Target=\"a.xml\"/>"
            + "<Relationship Id=\"R1\" Type=\"T\" Target=\"d.xml\"/>"
            + "</Relationships>";

        string canonical = Transform(Xml, [], ["T"]);

        // Code point order: 'R' (U+0052) before 'r' (U+0072); "rId1" before "rId10" before "rId2".
        string expected = CanonicalRoot
            + Element("R1", "d.xml", "Internal", "T")
            + Element("rId1", "a.xml", "Internal", "T")
            + Element("rId10", "c.xml", "Internal", "T")
            + Element("rId2", "b.xml", "Internal", "T")
            + "</Relationships>";
        Assert.AreEqual(expected, canonical);
    }

    [TestMethod]
    public void Apply_AStrictType_DoesNotSelectByTheTransitionalOne()
    {
        // A Strict type is not the Transitional type it corresponds to; neither is an Id that differs in more than case.
        const string Xml =
            "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
            + "<Relationship Id=\"rId1\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/>"
            + "</Relationships>";

        string canonical = Transform(Xml, ["rId10", "rId"], [OfficeDocument]);

        Assert.AreEqual(CanonicalRoot + "</Relationships>", canonical);
    }

    [TestMethod]
    public void Apply_NothingSelected_GivesAnEmptyRoot()
    {
        Assert.AreEqual(CanonicalRoot + "</Relationships>", Transform(PackageRelationships, []));
    }

    [TestMethod]
    public void Apply_EmptyRoot_GivesAnEmptyRoot()
    {
        Assert.AreEqual(CanonicalRoot + "</Relationships>", Transform("<Relationships xmlns=\"" + RelationshipsNamespace + "\"/>", ["rId1"]));
    }

    // ---- what is removed ----

    [TestMethod]
    public void Apply_RemovesVersioningInstructionsForeignContentCommentsAndText()
    {
        const string Xml =
            "<?xml version=\"1.0\"?><!-- before -->"
            + "<Relationships xmlns=\"" + RelationshipsNamespace + "\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" "
            + "xmlns:x=\"urn:example:extension\" mc:Ignorable=\"x\">\n"
            + "  <!-- a comment --><?pi data?>text\n"
            + "  <Relationship Id=\"rId2\" Type=\"T2\" Target=\"b.xml\" x:extra=\"1\"><x:child>content</x:child>more text</Relationship>\n"
            + "  <x:Other Id=\"rId1\"/>\n"
            + "  <mc:AlternateContent><mc:Choice Requires=\"x\"><Relationship Id=\"rId5\" Type=\"T5\" Target=\"e.xml\"/></mc:Choice></mc:AlternateContent>\n"
            + "  <Relationship xmlns=\"" + RelationshipsNamespace + "\" xmlns:y=\"urn:y\" Id=\"rId1\" Type=\"T1\" Target=\"a.xml\"/>\n"
            + "</Relationships><!-- after -->";

        string canonical = Transform(Xml, ["rId1", "rId2", "rId5"]);

        string expected = CanonicalRoot
            + Element("rId1", "a.xml", "Internal", "T1")
            + Element("rId2", "b.xml", "Internal", "T2")
            + "</Relationships>";
        Assert.AreEqual(expected, canonical);
    }

    [TestMethod]
    public void Apply_RelationshipInAnotherNamespace_IsNotSelected()
    {
        const string Xml =
            "<Relationships xmlns=\"" + RelationshipsNamespace + "\">"
            + "<Relationship xmlns=\"urn:other\" Id=\"rId1\" Type=\"T\" Target=\"a.xml\"/>"
            + "</Relationships>";

        Assert.AreEqual(CanonicalRoot + "</Relationships>", Transform(Xml, ["rId1"]));
    }

    [TestMethod]
    public void Apply_SameSelectedContentWrittenDifferently_GivesTheSameOutput()
    {
        // Another order, other white space, other attribute order, explicit Internal and a prefixed namespace: the signed form is the same.
        const string Other =
            "<r:Relationships xmlns:r=\"" + RelationshipsNamespace + "\">"
            + "<r:Relationship Target=\"ppt/presentation.xml\" TargetMode=\"Internal\" Id=\"rId1\" Type=\"" + OfficeDocument + "\"></r:Relationship>"
            + "<r:Relationship Target=\"docProps/app.xml\" Type=\"" + ExtendedProperties + "\" Id=\"rId3\"/>"
            + "<r:Relationship Id=\"rId9\" Type=\"" + Hyperlink + "\" Target=\"http://example.com/\" TargetMode=\"External\"/>"
            + "<r:Relationship Target=\"docProps/core.xml\" Id=\"rId2\" Type=\"" + CoreProperties + "\"/>"
            + "</r:Relationships>";

        Assert.AreEqual(Transform(PackageRelationships, ["rId1", "rId2", "rId3"]), Transform(Other, ["rId1", "rId2", "rId3"]));
    }

    // ---- input that is not a relationships part ----

    [TestMethod]
    [DataRow("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>")]
    [DataRow("<Relationships xmlns=\"urn:not-the-relationships-namespace\"/>")]
    [DataRow("<Relationships/>")]
    public void Apply_RootIsNotRelationships_ReturnsNull(string xml)
    {
        using OperationScope scope = NewScope();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));

        Assert.IsNull(RelationshipTransform.Apply(input, new RelationshipSelection(["rId1"], []), scope));
    }

    [TestMethod]
    [DataRow("<Relationships xmlns=\"" + RelationshipsNamespace + "\"><Relationship Id=\"rId1\"></Relationships>")]
    [DataRow("<!DOCTYPE Relationships [<!ENTITY e \"x\">]><Relationships xmlns=\"" + RelationshipsNamespace + "\"/>")]
    [DataRow("<Relationships xmlns=\"" + RelationshipsNamespace + "\"/><Relationships xmlns=\"" + RelationshipsNamespace + "\"/>")]
    public void Apply_NotWellFormedOrWithADoctype_ThrowsXmlException(string xml)
    {
        using OperationScope scope = NewScope();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));

        Assert.ThrowsExactly<XmlException>(() => RelationshipTransform.Apply(input, new RelationshipSelection(["rId1"], []), scope));
    }

    [TestMethod]
    public void Apply_MoreRelationshipsThanTheLimit_ThrowsResourceLimitExceeded()
    {
        using OperationScope scope = NewScope(ResourceLimits.Server with { MaxRelationshipsPerPart = 3 });
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(PackageRelationships));

        // Four Relationship elements, none selected: they count all the same.
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => RelationshipTransform.Apply(input, new RelationshipSelection([], []), scope));
    }

    [TestMethod]
    public void Apply_RelationshipsAtTheLimit_AreRead()
    {
        using OperationScope scope = NewScope(ResourceLimits.Server with { MaxRelationshipsPerPart = 4 });

        Assert.AreEqual(CanonicalRoot + "</Relationships>", Transform(PackageRelationships, [], scope: scope));
    }

    // ---- the Transform element ----

    private static XmlElement TransformElement(string content)
    {
        var document = new XmlDocument { PreserveWhitespace = true };
        document.LoadXml(
            "<Transform xmlns=\"http://www.w3.org/2000/09/xmldsig#\" xmlns:mdssi=\"" + SignatureNamespace + "\" "
            + "Algorithm=\"http://schemas.openxmlformats.org/package/2006/RelationshipTransform\">" + content + "</Transform>");
        return document.DocumentElement!;
    }

    [TestMethod]
    public void TryReadSelection_ReadsSourceIdsAndSourceTypesInOrder()
    {
        XmlElement transform = TransformElement(
            "\n  <mdssi:RelationshipReference SourceId=\"rId3\"/><!-- note -->\n"
            + "  <mdssi:RelationshipsGroupReference SourceType=\"" + Slide + "\"/>\n"
            + "  <mdssi:RelationshipReference SourceId=\"rId1\"></mdssi:RelationshipReference>\n");

        Assert.IsTrue(RelationshipTransform.TryReadSelection(transform, out RelationshipSelection? selection));

        Assert.AreEqual("rId3, rId1", string.Join(", ", selection!.SourceIds));
        Assert.AreEqual(Slide, string.Join(", ", selection.SourceTypes));
        Assert.IsTrue(selection.Selects("rId1", "T"));
        Assert.IsTrue(selection.Selects("rId9", Slide));
        Assert.IsFalse(selection.Selects("rId2", "T"));
        Assert.IsFalse(selection.Selects(null, null));
    }

    [TestMethod]
    public void TryReadSelection_NoSelectors_SelectsNothing()
    {
        Assert.IsTrue(RelationshipTransform.TryReadSelection(TransformElement(string.Empty), out RelationshipSelection? selection));

        Assert.AreEqual(0, selection!.SourceIds.Count);
        Assert.AreEqual(0, selection.SourceTypes.Count);
        Assert.IsFalse(selection.Selects("rId1", Slide));
    }

    [TestMethod]
    [DataRow("<mdssi:RelationshipReference/>")]
    [DataRow("<mdssi:RelationshipReference SourceType=\"T\"/>")]
    [DataRow("<mdssi:RelationshipsGroupReference SourceId=\"rId1\"/>")]
    [DataRow("<mdssi:Other SourceId=\"rId1\"/>")]
    [DataRow("<RelationshipReference SourceId=\"rId1\"/>")]
    [DataRow("<x:RelationshipReference xmlns:x=\"urn:x\" SourceId=\"rId1\"/>")]
    [DataRow("<mdssi:RelationshipReference SourceId=\"rId1\"/>text")]
    public void TryReadSelection_MalformedContent_ReturnsFalse(string content)
    {
        Assert.IsFalse(RelationshipTransform.TryReadSelection(TransformElement(content), out RelationshipSelection? selection));
        Assert.IsNull(selection);
    }
}
