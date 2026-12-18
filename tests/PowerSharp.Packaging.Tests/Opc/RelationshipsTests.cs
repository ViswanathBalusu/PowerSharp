// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The relationships parts reader and writer and the relationship collection (T06.02.06): parsing with identifier, target-mode and target
/// validation (PS0630 to PS0636), dangling and external targets, identifier allocation, the per-part limit and the golden output. The
/// expected texts are written out from ECMA-376-2:2021 clause 9.3 and RFC 3986 and not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-150")]
[Requirement("FR-PKG-151")]
[Requirement("FR-PKG-152")]
[Requirement("FR-PKG-153")]
[Requirement("FR-PKG-154")]
[Requirement("FR-PKG-155")]
[Requirement("FR-PKG-156")]
[Requirement("FR-PKG-157")]
[Requirement("FR-PKG-158")]
[Requirement("FR-PKG-159")]
[Requirement("FR-PKG-160")]
[Requirement("FR-PKG-161")]
[Requirement("FR-PKG-163")]
[Requirement("SR-PKG-004")]
[Requirement("SR-PKG-005")]
public sealed class RelationshipsTests
{
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string Slide = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string Hyperlink = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly PartName s_presentationRels = PartName.Parse("/ppt/_rels/presentation.xml.rels");
    private static readonly PartName s_presentation = PartName.Parse("/ppt/presentation.xml");

    private static string Doc(string body, string ns = Ns, string root = "Relationships")
    {
        return $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<{root} xmlns=\"{ns}\">{body}</{root}>";
    }

    private static string Rel(string id, string target, string? type = null, string? mode = null)
    {
        string modeText = mode is null ? string.Empty : $" TargetMode=\"{mode}\"";
        return $"<Relationship Id=\"{id}\" Type=\"{type ?? Slide}\" Target=\"{target}\"{modeText}/>";
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static RelationshipCollection Read(string xml, PartName part, CollectingDiagnosticsSink sink, RelationshipsReadOptions? options = null, ResourceLimits? limits = null)
    {
        using OperationScope scope = NewScope(sink, limits);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return RelationshipsReader.Read(input, part, scope, options);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, string? message, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink), message);
    }

    private static void AssertIds(IEnumerable<Relationship> relationships, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, relationships.Select(static r => r.Id).ToArray());
    }
    private static string Written(RelationshipCollection collection)
    {
        using var output = new MemoryStream();
        Assert.IsTrue(RelationshipsWriter.Write(collection, output));
        return Encoding.UTF8.GetString(output.ToArray());
    }

    // ---- Parsing: the shape of the part ----

    [TestMethod]
    public void Read_PackageRelationships_AreResolvedAgainstThePackageRoot()
    {
        string xml = Doc(
            Rel("rId1", "ppt/presentation.xml", OfficeDocument)
            + Rel("rId2", "/docProps/core.xml", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties")
            + Rel("rId3", "docProps/thumbnail.jpeg", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, PartName.PackageRelationships, sink);

        Assert.IsNull(collection.Source);
        Assert.HasCount(3, collection);
        Assert.AreEqual("rId1", collection[0].Id);
        Assert.AreEqual(OfficeDocument, collection[0].Type);
        Assert.AreEqual("ppt/presentation.xml", collection[0].Target);
        Assert.AreEqual(TargetMode.Internal, collection[0].TargetMode);
        Assert.AreEqual("/ppt/presentation.xml", collection[0].ResolvedTarget!.Value.Value);
        Assert.AreEqual("/docProps/core.xml", collection[1].ResolvedTarget!.Value.Value);
        Assert.AreEqual("/docProps/thumbnail.jpeg", collection[2].ResolvedTarget!.Value.Value);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_PartRelationships_AreResolvedAgainstTheSourcePart()
    {
        string xml = Doc(
            Rel("rId1", "slides/slide1.xml")
            + Rel("rId2", "../docProps/app.xml")
            + Rel("rId3", "./theme/theme1.xml")
            + Rel("rId4", "/ppt/presProps.xml")
            + Rel("rId5", "slides/slide2.xml#section"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        Assert.AreEqual(s_presentation, collection.Source);
        Assert.AreEqual("/ppt/slides/slide1.xml", collection[0].ResolvedTarget!.Value.Value);
        Assert.AreEqual("/docProps/app.xml", collection[1].ResolvedTarget!.Value.Value);
        Assert.AreEqual("/ppt/theme/theme1.xml", collection[2].ResolvedTarget!.Value.Value);
        Assert.AreEqual("/ppt/presProps.xml", collection[3].ResolvedTarget!.Value.Value);
        Assert.AreEqual("slides/slide2.xml#section", collection[4].Target);
        Assert.AreEqual("/ppt/slides/slide2.xml", collection[4].ResolvedTarget!.Value.Value);
        Assert.AreEqual("section", collection[4].Fragment);
        Assert.IsNull(collection[0].Fragment);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_EmptyTarget_ResolvesToTheSourcePartItself()
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", string.Empty) + Rel("rId2", "#top")), s_presentationRels, sink);

        Assert.AreEqual(s_presentation, collection[0].ResolvedTarget);
        Assert.AreEqual(s_presentation, collection[1].ResolvedTarget);
        Assert.AreEqual("top", collection[1].Fragment);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_EmptyTargetOfAPackageRelationship_DoesNotResolve()
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", string.Empty) + Rel("rId2", "#top")), PartName.PackageRelationships, sink);

        Assert.HasCount(2, collection);
        Assert.IsNull(collection[0].ResolvedTarget);
        Assert.IsNull(collection[1].ResolvedTarget);
        AssertCodes(sink, null, "PS0632", "PS0632");
    }

    [TestMethod]
    public void Read_NonAsciiTarget_IsKeptAsWrittenAndResolvedToTheCanonicalName()
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", "slides/caf\u00e9.xml")), s_presentationRels, sink);

        Assert.AreEqual("slides/caf\u00e9.xml", collection[0].Target);
        Assert.AreEqual("/ppt/slides/caf%C3%A9.xml", collection[0].ResolvedTarget!.Value.Value);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_EmptyRoot_GivesAnEmptyCollection()
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read($"<Relationships xmlns=\"{Ns}\"/>", s_presentationRels, sink);

        Assert.IsEmpty(collection);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_UnknownChildrenAndAttributes_AreIgnored()
    {
        string xml = Doc(
            "<!-- note --> <Other Id=\"rIdX\"><Relationship Id=\"rIdNested\" Type=\"t\" Target=\"x.xml\"/></Other>"
            + "<Relationship xmlns=\"urn:other\" Id=\"rIdOther\" Type=\"t\" Target=\"x.xml\"/>"
            + $"<Relationship Id=\"rId1\" Type=\"{Slide}\" Target=\"slides/slide1.xml\" extra=\"1\"><Child/>text</Relationship>"
            + Rel("rId2", "slides/slide2.xml"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        AssertIds(collection, "rId1", "rId2");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_WrongNamespaceOrRoot_IsIgnoredWithPs0636()
    {
        foreach (string xml in new[]
        {
            Doc(Rel("rId1", "a.xml"), ns: "http://example.com/other"),
            Doc(Rel("rId1", "a.xml"), root: "Rels"),
            Doc(Rel("rId1", "a.xml"), root: "relationships"),
            $"<Relationships>{Rel("rId1", "a.xml")}</Relationships>",
        })
        {
            var sink = new CollectingDiagnosticsSink();

            RelationshipCollection collection = Read(xml, s_presentationRels, sink);

            Assert.IsEmpty(collection, xml);
            AssertCodes(sink, xml, "PS0636");
        }
    }

    [TestMethod]
    public void Read_NotWellFormedXml_IsAnXmlException()
    {
        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<XmlException>(() => Read($"<Relationships xmlns=\"{Ns}\"><Relationship ", s_presentationRels, sink));
    }

    [TestMethod]
    public void Read_ADocumentTypeDeclaration_IsRefused()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = $"<!DOCTYPE Relationships [<!ENTITY e \"x\">]><Relationships xmlns=\"{Ns}\"/>";

        Assert.ThrowsExactly<XmlException>(() => Read(xml, s_presentationRels, sink));
    }

    // ---- Parsing: identifiers ----

    [TestMethod]
    public void Read_DuplicateIds_KeepTheFirstAndReportPs0630()
    {
        string xml = Doc(Rel("rId1", "slides/slide1.xml") + Rel("rId2", "slides/slide2.xml") + Rel("rId1", "slides/slide3.xml") + Rel("rId1", "slides/slide4.xml"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        Assert.HasCount(2, collection);
        Assert.AreEqual("slides/slide1.xml", collection.GetById("rId1")!.Target);
        Assert.AreEqual("slides/slide2.xml", collection.GetById("rId2")!.Target);
        Assert.AreEqual("PS0630", Codes(sink)[0]);
        Assert.IsTrue(Codes(sink).All(static code => code == "PS0630"));
    }

    [TestMethod]
    public void Read_IdsThatDifferInCase_AreDifferentIds()
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", "a.xml") + Rel("RID1", "b.xml")), s_presentationRels, sink);

        Assert.HasCount(2, collection);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [DataRow("1abc")]
    [DataRow("a b")]
    [DataRow("a:b")]
    [DataRow("-a")]
    [DataRow("a/b")]
    [DataRow("")]
    public void Read_IdThatIsNotAnXsdId_IsIgnoredWithPs0636(string id)
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel(id, "a.xml") + Rel("rId2", "b.xml")), s_presentationRels, sink);

        AssertIds(collection, "rId2");
        AssertCodes(sink, null, "PS0636");
    }

    [TestMethod]
    public void Read_NcNameIds_AreAccepted()
    {
        string[] ids = ["rId1", "_a.b-c9", "rId_x"];
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(string.Concat(ids.Select(static id => Rel(id, "a.xml")))), s_presentationRels, sink);

        Assert.HasCount(3, collection);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_MissingRequiredAttributes_IgnoreTheRelationshipWithPs0636()
    {
        string xml = Doc(
            "<Relationship Type=\"t\" Target=\"a.xml\"/>"
            + "<Relationship Id=\"rId1\" Target=\"a.xml\"/>"
            + "<Relationship Id=\"rId2\" Type=\"t\"/>"
            + "<Relationship Id=\"rId3\" Type=\"t\" Target=\"a.xml\"/>");
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        AssertIds(collection, "rId3");
        AssertCodes(sink, null, "PS0636", "PS0636", "PS0636");
    }

    // ---- Parsing: target mode and targets ----

    [TestMethod]
    public void Read_TargetModes_AreCaseSensitiveAndInternalByDefault()
    {
        string xml = Doc(
            Rel("rId1", "a.xml")
            + Rel("rId2", "b.xml", mode: "Internal")
            + Rel("rId3", "https://example.com/x", Hyperlink, "External")
            + Rel("rId4", "https://example.com/y", Hyperlink, "external")
            + Rel("rId5", "d.xml", mode: "Bogus"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        Assert.AreEqual(TargetMode.Internal, collection[0].TargetMode);
        Assert.AreEqual(TargetMode.Internal, collection[1].TargetMode);
        Assert.AreEqual(TargetMode.External, collection[2].TargetMode);
        Assert.AreEqual(TargetMode.Internal, collection[3].TargetMode, "lowercase \"external\" is not External: it is reported and treated as Internal");
        Assert.AreEqual(TargetMode.Internal, collection[4].TargetMode);
        Assert.AreEqual("/ppt/d.xml", collection[4].ResolvedTarget!.Value.Value);

        // rId4: the invalid mode (PS0631) and then a target that is a URI and no part name (PS0632); rId5: the invalid mode only.
        AssertCodes(sink, null, "PS0631", "PS0632", "PS0631");
        Assert.AreEqual("https://example.com/y", collection[3].Target);
        Assert.IsNull(collection[3].ResolvedTarget);
    }

    [TestMethod]
    public void Read_ExternalTargets_AreKeptAsWrittenAndNeverResolved()
    {
        string[] targets =
        [
            "https://example.com/a b?q=1#frag",
            "file:///C:/decks/other.pptx",
            "mailto:someone@example.com",
            "../../../outside.xml",
            "..\\media\\x.png",
            string.Empty,
            "//host/share/x",
        ];
        string xml = Doc(string.Concat(targets.Select((target, index) => Rel("rId" + (index + 1), target.Replace("&", "&amp;"), Hyperlink, "External"))));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        Assert.HasCount(targets.Length, collection);
        for (int i = 0; i < targets.Length; i++)
        {
            Assert.AreEqual(targets[i], collection[i].Target);
            Assert.AreEqual(TargetMode.External, collection[i].TargetMode);
            Assert.IsNull(collection[i].ResolvedTarget);
            Assert.IsNull(collection[i].Fragment);
        }

        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [DataRow("../../../x.xml")]
    [DataRow("http://example.com/x.xml")]
    [DataRow("slides/")]
    [DataRow("slides/slide1.xml?x=1")]
    [DataRow("//host/x.xml")]
    [DataRow("slides\\slide1.xml")]
    [DataRow("slides/slide 1.xml")]
    public void Read_InternalTargetThatIsNoPartName_IsKeptAsWrittenAndReportedWithPs0632(string target)
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", target)), s_presentationRels, sink);

        Assert.HasCount(1, collection);
        Assert.AreEqual(target, collection[0].Target);
        Assert.AreEqual(TargetMode.Internal, collection[0].TargetMode);
        Assert.IsNull(collection[0].ResolvedTarget);
        Assert.IsNull(collection[0].Fragment);
        AssertCodes(sink, null, "PS0632");
    }

    [TestMethod]
    public void Read_InternalTargetOfAMissingPart_IsKeptAsDanglingWithPs0633()
    {
        var existing = new HashSet<PartName> { PartName.Parse("/ppt/slides/slide1.xml") };
        var options = new RelationshipsReadOptions { PartExists = existing.Contains };
        string xml = Doc(Rel("rId1", "slides/slide1.xml") + Rel("rId2", "slides/SLIDE9.xml") + Rel("rId3", "https://example.com/x", Hyperlink, "External"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink, options);

        Assert.HasCount(3, collection);
        Assert.AreEqual("slides/SLIDE9.xml", collection[1].Target);
        Assert.AreEqual("/ppt/slides/SLIDE9.xml", collection[1].ResolvedTarget!.Value.Value);
        AssertCodes(sink, null, "PS0633");
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Read_PartExistsIsMatchedWithoutRegardToCase()
    {
        var existing = new HashSet<PartName> { PartName.Parse("/ppt/slides/Slide1.xml") };
        var sink = new CollectingDiagnosticsSink();

        Read(Doc(Rel("rId1", "slides/slide1.xml")), s_presentationRels, sink, new RelationshipsReadOptions { PartExists = existing.Contains });

        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_WithoutAnExistenceCheck_DanglingRelationshipsAreNotReported()
    {
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", "slides/missing.xml")), s_presentationRels, sink);

        Assert.HasCount(1, collection);
        Assert.IsEmpty(Codes(sink));
    }

    // ---- Parsing: relationship types ----

    [TestMethod]
    public void Read_TypesAreComparedCaseSensitively_AndALenientCaseMatchIsAccepted()
    {
        string[] known = [Slide, OfficeDocument];
        string upperSlide = Slide.Replace("/slide", "/Slide", StringComparison.Ordinal);
        string xml = Doc(Rel("rId1", "a.xml", Slide) + Rel("rId2", "b.xml", upperSlide) + Rel("rId3", "c.xml", "urn:unknown"));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink, new RelationshipsReadOptions { KnownTypes = known });

        Assert.AreEqual(Slide, collection[0].Type);
        Assert.AreEqual(Slide, collection[1].Type, "the known spelling is used");
        Assert.AreEqual("urn:unknown", collection[2].Type);
        AssertCodes(sink, null, "PS0634");
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Diagnostics[0].Severity);
        Assert.HasCount(2, collection.GetByType(Slide).ToList());
    }

    [TestMethod]
    public void Read_NotLenient_KeepsTheTypeAsWrittenWithoutADiagnostic()
    {
        string upperSlide = Slide.Replace("/slide", "/Slide", StringComparison.Ordinal);
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", "b.xml", upperSlide)), s_presentationRels, sink, new RelationshipsReadOptions { KnownTypes = [Slide], Lenient = false });

        Assert.AreEqual(upperSlide, collection[0].Type);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Read_WithoutKnownTypes_NoTypeIsChanged()
    {
        string upperSlide = Slide.Replace("/slide", "/Slide", StringComparison.Ordinal);
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(Doc(Rel("rId1", "b.xml", upperSlide)), s_presentationRels, sink);

        Assert.AreEqual(upperSlide, collection[0].Type);
        Assert.IsEmpty(collection.GetByType(Slide));
        Assert.IsEmpty(Codes(sink));
    }

    // ---- Relationships of relationships parts ----

    [TestMethod]
    public void Read_RelationshipsPartOfARelationshipsPart_IsIgnoredWithPs0635WithoutReadingIt()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var input = new UnreadableStream();

        RelationshipCollection collection = RelationshipsReader.Read(input, PartName.Parse("/ppt/_rels/_rels/presentation.xml.rels.rels"), scope);

        Assert.IsEmpty(collection);
        AssertCodes(sink, null, "PS0635");
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    public void Read_RelationshipsPartOfThePackageRelationshipsPart_IsIgnoredWithPs0635()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var input = new UnreadableStream();

        RelationshipCollection collection = RelationshipsReader.Read(input, PartName.PackageRelationships.GetRelationshipsPartName(), scope);

        Assert.IsEmpty(collection);
        AssertCodes(sink, null, "PS0635");
    }

    [TestMethod]
    public void Read_Arguments_AreChecked()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var input = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipsReader.Read(null!, s_presentationRels, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipsReader.Read(input, s_presentationRels, null!));
        Assert.ThrowsExactly<ArgumentException>(() => RelationshipsReader.Read(input, s_presentation, scope));
        Assert.ThrowsExactly<ArgumentException>(() => RelationshipsReader.Read(input, default, scope));
    }

    // ---- The limit ----

    [TestMethod]
    public void Read_MoreRelationshipsThanTheLimit_FailsWithPs0511()
    {
        string xml = Doc(Rel("rId1", "a.xml") + Rel("rId2", "b.xml") + Rel("rId3", "c.xml"));
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxRelationshipsPerPart = 2 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(xml, s_presentationRels, sink, limits: limits));

        Assert.AreEqual("PS0511", exception.Code.Value);
        AssertCodes(sink, null, "PS0511");
    }

    [TestMethod]
    public void Read_RelationshipsAtTheLimit_AreRead()
    {
        string xml = Doc(Rel("rId1", "a.xml") + Rel("rId2", "b.xml"));
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxRelationshipsPerPart = 2 };

        RelationshipCollection collection = Read(xml, s_presentationRels, sink, limits: limits);

        Assert.HasCount(2, collection);
    }

    [TestMethod]
    public void Read_DuplicatesAndInvalidRelationships_CountAgainstTheLimit()
    {
        string xml = Doc(Rel("rId1", "a.xml") + Rel("rId1", "b.xml") + Rel("1x", "c.xml"));
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxRelationshipsPerPart = 2 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(xml, s_presentationRels, sink, limits: limits));
    }

    [TestMethod]
    public void Read_ManyRelationships_AreReadInOrder()
    {
        const int Total = 20_000;
        string xml = Doc(string.Concat(Enumerable.Range(1, Total).Select(static n => Rel("rId" + n, "slides/slide" + n + ".xml"))));
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink);

        Assert.HasCount(Total, collection);
        Assert.AreEqual("rId20000", collection[Total - 1].Id);
        Assert.AreEqual("rId20001", collection.NextId());
    }

    // ---- NextId ----

    [TestMethod]
    public void NextId_OfAnEmptyCollection_IsRId1()
    {
        Assert.AreEqual("rId1", new RelationshipCollection(s_presentation).NextId());
    }

    [TestMethod]
    public void NextId_AfterRId7AndRIdFoo_IsRId8()
    {
        var sink = new CollectingDiagnosticsSink();
        RelationshipCollection collection = Read(Doc(Rel("rId7", "a.xml") + Rel("rIdFoo", "b.xml")), s_presentationRels, sink);

        Assert.AreEqual("rId8", collection.NextId());
    }

    [TestMethod]
    public void NextId_IsOneMoreThanTheLargestSuffix_WhateverTheOrder()
    {
        var sink = new CollectingDiagnosticsSink();
        RelationshipCollection collection = Read(Doc(Rel("rId3", "a.xml") + Rel("rId10", "b.xml") + Rel("rId2", "c.xml")), s_presentationRels, sink);

        Assert.AreEqual("rId11", collection.NextId());
        Assert.AreEqual("rId11", collection.NextId(), "NextId reserves nothing");
    }

    [TestMethod]
    public void NextId_OnlyCountsRIdFollowedByDigits()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add("t", "a.xml", id: "rId");
        collection.Add("t", "b.xml", id: "rid9");
        collection.Add("t", "c.xml", id: "x5");
        collection.Add("t", "d.xml", id: "rId5a");
        collection.Add("t", "e.xml", id: "rId4");

        Assert.AreEqual("rId5", collection.NextId());
    }

    [TestMethod]
    public void NextId_LeadingZeros_CountAsTheirNumber()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add("t", "a.xml", id: "rId007");

        Assert.AreEqual("rId8", collection.NextId());
    }

    [TestMethod]
    public void NextId_SuffixesThatAreNotNumbersOfTheRange_AreIgnoredAndNeverCollide()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add("t", "a.xml", id: "rId999999999999999999");
        collection.Add("t", "b.xml", id: "rId1000000000000000000");
        collection.Add("t", "c.xml", id: "rId99999999999999999999999");

        Assert.AreEqual("rId1000000000000000001", collection.NextId());
    }

    [TestMethod]
    public void NextId_FollowsRemovals()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add("t", "a.xml");
        collection.Add("t", "b.xml");
        collection.Add("t", "c.xml");
        Assert.AreEqual("rId4", collection.NextId());

        Assert.IsTrue(collection.Remove("rId3"));
        Assert.AreEqual("rId3", collection.NextId());

        Assert.IsTrue(collection.Remove("rId1"));
        Assert.AreEqual("rId3", collection.NextId());

        Assert.IsTrue(collection.Remove("rId2"));
        Assert.AreEqual("rId1", collection.NextId());
    }

    [TestMethod]
    public void Add_WithoutAnId_AllocatesSequentialIds()
    {
        var collection = new RelationshipCollection(s_presentation);

        Relationship first = collection.Add(Slide, "slides/slide1.xml");
        Relationship second = collection.Add(Slide, "slides/slide2.xml");
        Relationship third = collection.Add(Hyperlink, "https://example.com", TargetMode.External);

        AssertIds([first, second, third], "rId1", "rId2", "rId3");
    }

    // ---- The collection ----

    [TestMethod]
    public void Add_InternalTarget_IsResolved_AndAnExternalTargetIsNot()
    {
        var collection = new RelationshipCollection(s_presentation);

        Relationship internalRelationship = collection.Add(Slide, "slides/slide1.xml#x");
        Relationship externalRelationship = collection.Add(Hyperlink, "slides/slide1.xml", TargetMode.External);

        Assert.AreEqual("/ppt/slides/slide1.xml", internalRelationship.ResolvedTarget!.Value.Value);
        Assert.AreEqual("x", internalRelationship.Fragment);
        Assert.IsNull(externalRelationship.ResolvedTarget);
        Assert.AreEqual(TargetMode.External, externalRelationship.TargetMode);
    }

    [TestMethod]
    public void Add_InvalidArguments_Throw()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add(Slide, "a.xml", id: "rId1");

        Assert.ThrowsExactly<ArgumentNullException>(() => collection.Add(null!, "a.xml"));
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.Add(Slide, null!));
        Assert.ThrowsExactly<ArgumentException>(() => collection.Add(Slide, "b.xml", id: "rId1"));
        Assert.ThrowsExactly<ArgumentException>(() => collection.Add(Slide, "b.xml", id: "1"));
        Assert.ThrowsExactly<ArgumentException>(() => collection.Add(Slide, "b.xml", id: string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => collection.Add(Slide, "http://example.com/x.xml"));
        Assert.ThrowsExactly<ArgumentException>(() => collection.Add(Slide, "../../../x.xml"));
        Assert.ThrowsExactly<ArgumentException>(() => collection.Add(Slide, "b.xml", (TargetMode)7));
        Assert.ThrowsExactly<ArgumentException>(() => new RelationshipCollection(null).Add(Slide, string.Empty));
        Assert.HasCount(1, collection);
    }

    [TestMethod]
    public void AddInternal_WritesTheTargetRelativeToTheSource()
    {
        var presentation = new RelationshipCollection(s_presentation);
        var slide = new RelationshipCollection(PartName.Parse("/ppt/slides/slide1.xml"));
        var package = new RelationshipCollection();

        Relationship toSlide = presentation.AddInternal(Slide, PartName.Parse("/ppt/slides/slide1.xml"));
        Relationship toLayout = slide.AddInternal("layout", PartName.Parse("/ppt/slideLayouts/slideLayout1.xml"));
        Relationship toMedia = slide.AddInternal("image", PartName.Parse("/ppt/media/image1.png"), "rId9");
        Relationship toSelf = slide.AddInternal("self", PartName.Parse("/ppt/slides/slide1.xml"));
        Relationship toRoot = package.AddInternal(OfficeDocument, s_presentation);

        Assert.AreEqual("slides/slide1.xml", toSlide.Target);
        Assert.AreEqual("../slideLayouts/slideLayout1.xml", toLayout.Target);
        Assert.AreEqual("../media/image1.png", toMedia.Target);
        Assert.AreEqual("rId9", toMedia.Id);
        Assert.AreEqual("slide1.xml", toSelf.Target);
        Assert.AreEqual("ppt/presentation.xml", toRoot.Target);
        Assert.AreEqual(s_presentation, toRoot.ResolvedTarget);
        Assert.AreEqual(TargetMode.Internal, toRoot.TargetMode);

        // Each reference resolves back to the part it was made for.
        Assert.IsTrue(PartName.Parse("/ppt/slides/slide1.xml").TryResolve(toLayout.Target, out PartName layout));
        Assert.AreEqual("/ppt/slideLayouts/slideLayout1.xml", layout.Value);
    }

    [TestMethod]
    public void AddInternal_InvalidArguments_Throw()
    {
        var collection = new RelationshipCollection(s_presentation);

        Assert.ThrowsExactly<ArgumentNullException>(() => collection.AddInternal(null!, s_presentation));
        Assert.ThrowsExactly<ArgumentException>(() => collection.AddInternal(Slide, default));
        Assert.ThrowsExactly<ArgumentException>(() => collection.AddInternal(Slide, s_presentation, "1bad"));
    }

    [TestMethod]
    public void GetById_GetByType_AndRemove_UseOrdinalComparison()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add(Slide, "slides/slide1.xml", id: "rId1");
        collection.Add(Hyperlink, "https://example.com", TargetMode.External, "rId2");
        collection.Add(Slide, "slides/slide2.xml", id: "rId3");

        Assert.AreEqual("rId2", collection.GetById("rId2")!.Id);
        Assert.IsNull(collection.GetById("RID2"));
        AssertIds(collection.GetByType(Slide), "rId1", "rId3");
        Assert.IsEmpty(collection.GetByType(Slide.ToUpperInvariant()));
        Assert.IsFalse(collection.Remove("RID1"));
        Assert.IsTrue(collection.Remove("rId1"));
        Assert.IsFalse(collection.Remove("rId1"));
        AssertIds(collection, "rId2", "rId3");
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.GetById(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.GetByType(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => collection.Remove(null!));
    }

    // ---- The writer ----

    [TestMethod]
    public void Write_PackageRelationships_GoldenOutput()
    {
        var collection = new RelationshipCollection();
        collection.AddInternal(OfficeDocument, s_presentation);
        collection.AddInternal("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", PartName.Parse("/docProps/core.xml"));

        string expected = Declaration
            + $"<Relationships xmlns=\"{Ns}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{OfficeDocument}\" Target=\"ppt/presentation.xml\" />"
            + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\" />"
            + "</Relationships>";
        Assert.AreEqual(expected, Written(collection));
    }

    [TestMethod]
    public void Write_ExternalTarget_HasTargetModeLast_AndInternalHasNone()
    {
        var collection = new RelationshipCollection(s_presentation);
        collection.Add(Hyperlink, "https://example.com/a?b=1&c=2", TargetMode.External, "rId5");
        collection.Add(Slide, "slides/slide1.xml", id: "rId1");

        string expected = Declaration
            + $"<Relationships xmlns=\"{Ns}\">"
            + $"<Relationship Id=\"rId5\" Type=\"{Hyperlink}\" Target=\"https://example.com/a?b=1&amp;c=2\" TargetMode=\"External\" />"
            + $"<Relationship Id=\"rId1\" Type=\"{Slide}\" Target=\"slides/slide1.xml\" />"
            + "</Relationships>";
        Assert.AreEqual(expected, Written(collection), "collection order, not identifier order");
    }

    [TestMethod]
    public void Write_EmptyCollection_WritesNothing()
    {
        using var output = new MemoryStream();

        Assert.IsFalse(RelationshipsWriter.Write(new RelationshipCollection(s_presentation), output));
        Assert.IsFalse(RelationshipsWriter.Write(new RelationshipCollection(), output));

        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_Arguments_AreChecked()
    {
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipsWriter.Write(null!, output));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipsWriter.Write(new RelationshipCollection(), null!));
    }

    [TestMethod]
    public void Write_AfterRead_KeepsTargetsExactlyAsRead()
    {
        // Odd, dangling, fragmented, absolute and percent-encoded targets, a trailing dot segment, and an external target with markup characters.
        string xml = Doc(
            Rel("rId2", "./slides/../slides/slide1.xml")
            + Rel("rId1", "/ppt/slides/slide2.xml#frag")
            + Rel("rId3", "media/caf\u00e9%20x.png")
            + Rel("rId4", "missing/part.xml")
            + Rel("rId5", "http://example.com/a?b=1&amp;c=&lt;2&gt;", Hyperlink, "External")
            + Rel("rId6", "../../../way/out.xml")
            + Rel("rId7", "b.xml", mode: "Internal"));
        var existing = new HashSet<PartName>();
        var sink = new CollectingDiagnosticsSink();

        RelationshipCollection collection = Read(xml, s_presentationRels, sink, new RelationshipsReadOptions { PartExists = existing.Contains });
        string written = Written(collection);

        string expected = Declaration
            + $"<Relationships xmlns=\"{Ns}\">"
            + $"<Relationship Id=\"rId2\" Type=\"{Slide}\" Target=\"./slides/../slides/slide1.xml\" />"
            + $"<Relationship Id=\"rId1\" Type=\"{Slide}\" Target=\"/ppt/slides/slide2.xml#frag\" />"
            + $"<Relationship Id=\"rId3\" Type=\"{Slide}\" Target=\"media/caf\u00e9%20x.png\" />"
            + $"<Relationship Id=\"rId4\" Type=\"{Slide}\" Target=\"missing/part.xml\" />"
            + $"<Relationship Id=\"rId5\" Type=\"{Hyperlink}\" Target=\"http://example.com/a?b=1&amp;c=&lt;2&gt;\" TargetMode=\"External\" />"
            + $"<Relationship Id=\"rId6\" Type=\"{Slide}\" Target=\"../../../way/out.xml\" />"
            + $"<Relationship Id=\"rId7\" Type=\"{Slide}\" Target=\"b.xml\" />"
            + "</Relationships>";
        Assert.AreEqual(expected, written);
        CollectionAssert.Contains(Codes(sink), "PS0633");
        CollectionAssert.Contains(Codes(sink), "PS0632");

        // Reading the output again gives the same relationships, in the same order.
        var again = new CollectingDiagnosticsSink();
        RelationshipCollection reread = Read(written, s_presentationRels, again, new RelationshipsReadOptions { PartExists = existing.Contains });
        CollectionAssert.AreEqual(collection.ToArray(), reread.ToArray());
    }

    [TestMethod]
    public void Write_AfterRead_DropsWhatReadingDropped()
    {
        string xml = Doc(Rel("rId1", "a.xml") + Rel("rId1", "b.xml") + Rel("bad id", "c.xml") + Rel("rId2", "d.xml"));
        var sink = new CollectingDiagnosticsSink();

        string written = Written(Read(xml, s_presentationRels, sink));

        string expected = Declaration
            + $"<Relationships xmlns=\"{Ns}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{Slide}\" Target=\"a.xml\" />"
            + $"<Relationship Id=\"rId2\" Type=\"{Slide}\" Target=\"d.xml\" />"
            + "</Relationships>";
        Assert.AreEqual(expected, written);
    }

    [TestMethod]
    [DataRow("tr-TR")]
    [DataRow("fa-IR")]
    [DataRow("th-TH")]
    public void WriteAndNextId_AreTheSameInEveryCulture(string cultureName)
    {
        TestGlobalization.RequireCultureData();

        AssertSameUnderCulture(CultureInfo.GetCultureInfo(cultureName));
    }

    [TestMethod]
    public void WriteAndNextId_AreTheSameUnderACultureWithOtherNumberSymbols()
    {
        // Runs in the invariant-globalization configuration too: a modified clone of the invariant culture needs no culture data.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "\u2212";
        culture.NumberFormat.NativeDigits = ["\u0660", "\u0661", "\u0662", "\u0663", "\u0664", "\u0665", "\u0666", "\u0667", "\u0668", "\u0669"];

        AssertSameUnderCulture(culture);
    }

    private static void AssertSameUnderCulture(CultureInfo culture)
    {
        static (string Written, string Next) Run()
        {
            var collection = new RelationshipCollection(s_presentation);
            for (int i = 0; i < 12; i++)
            {
                collection.Add(Slide, "slides/slide" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".xml");
            }

            return (Written(collection), collection.NextId());
        }

        CultureInfo saved = CultureInfo.CurrentCulture;
        CultureInfo savedUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            (string Written, string Next) invariant = Run();
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            (string Written, string Next) cultured = Run();

            Assert.AreEqual("rId13", invariant.Next);
            Assert.AreEqual(invariant.Written, cultured.Written);
            Assert.AreEqual(invariant.Next, cultured.Next);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
            CultureInfo.CurrentUICulture = savedUi;
        }
    }
    /// <summary>A stream that fails when it is read, to show that a part is not opened.</summary>
    private sealed class UnreadableStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new InvalidOperationException("The stream must not be read.");
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(50L)]
    [DataRow(4096L)]
    [DataRow(1_000_000L)]
    public void Read_WithTheLengthOfThePart_GivesWhatReadingWithoutItGives(long length)
    {
        // The length only sizes the buffers of the XML reader (T21.13.04): the relationships, the order and the diagnostics are the same, whatever it says.
        string xml = Doc(
            Rel("rId1", "slides/slide1.xml")
            + Rel("rId2", "notesSlides/notesSlide1.xml", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide")
            + Rel("rId2", "slides/duplicate.xml")
            + Rel("rId3", "https://example.com/", Hyperlink, "External"));
        var plainSink = new CollectingDiagnosticsSink();
        var sizedSink = new CollectingDiagnosticsSink();

        RelationshipCollection plain = Read(xml, s_presentationRels, plainSink);
        RelationshipCollection sized = Read(xml, s_presentationRels, sizedSink, new RelationshipsReadOptions { ContentLength = length });

        Assert.HasCount(3, plain);
        Assert.AreEqual(Written(plain), Written(sized));
        CollectionAssert.AreEqual(Codes(plainSink), Codes(sizedSink));
        Assert.AreEqual("PS0630", Codes(sizedSink).Single());
    }
}
