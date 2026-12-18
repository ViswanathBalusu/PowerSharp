// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Namespaces;

/// <summary>
/// Omitting content that only Transitional allows when writing Strict (T06.08.02, FR-PKG-305): the registry of VML and legacy diagram content, the
/// decisions for elements, namespaces, relationship types and content types, and the single <c>PS0660</c> per kind. The names are written out here from
/// the spec chapters (spec 06 sections 6.5, 6.8 and 6.9, spec 15), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-305")]
public sealed class TransitionalOnlyTests
{
    private const string V = "urn:schemas-microsoft-com:vml";
    private const string O = "urn:schemas-microsoft-com:office:office";
    private const string Pvml = "urn:schemas-microsoft-com:office:powerpoint";
    private const string W10 = "urn:schemas-microsoft-com:office:word";
    private const string X = "urn:schemas-microsoft-com:office:excel";
    private const string Compat = "http://schemas.openxmlformats.org/drawingml/2006/compatibility";
    private const string TransitionalP = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string StrictP = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string TransitionalRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide2 = "/ppt/slides/slide2.xml";

    private static readonly string[] s_argumentNames = ["kind", "name"];
    private static readonly string[] s_vmlThenLegacy = ["vml", "legacyDiagram"];
    private static readonly string[] s_vmlOnly = ["vml"];
    private static readonly string[] s_keptElements = ["b", "c"];

    private static OperationScope NewScope(CollectingDiagnosticsSink sink, DiagnosticSeverity minimum = DiagnosticSeverity.Info)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink, minimum));
    }

    [TestMethod]
    public void Default_RegistersTheVmlNamespacesAsVml_AndTheCompatibilityNamespaceAsLegacyDiagram()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        foreach (string uri in new[] { V, O, Pvml, W10, X })
        {
            Assert.AreEqual("vml", registry.FindNamespaceKind(uri), uri);
            Assert.AreEqual("vml", registry.FindElementKind(uri, "anything"), uri);
        }

        Assert.AreEqual("legacyDiagram", registry.FindNamespaceKind(Compat));
        Assert.AreEqual("legacyDiagram", registry.FindElementKind(Compat, "legacyDrawing"));
    }

    [TestMethod]
    public void Default_DoesNotRegisterVocabulariesThatStrictAllows()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        string[] allowed =
        [
            TransitionalP,
            StrictP,
            "http://schemas.openxmlformats.org/drawingml/2006/main",
            "http://schemas.openxmlformats.org/markup-compatibility/2006",
            "http://schemas.openxmlformats.org/package/2006/relationships",
            "http://schemas.microsoft.com/office/powerpoint/2010/main",
            "urn:schemas-microsoft-com:office:smarttags",
            string.Empty,
        ];
        foreach (string uri in allowed)
        {
            Assert.IsNull(registry.FindNamespaceKind(uri), uri);
            Assert.IsNull(registry.FindElementKind(uri, "sld"), uri);
        }

        Assert.IsNull(registry.FindElementKind(null, "shape"));
        Assert.IsNull(registry.FindElementKind(string.Empty, "shape"));
    }

    [TestMethod]
    public void Default_RegistersTheVmlDrawingAndLegacyDiagramTextPartsInBothSpellingsOfTheType()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        Assert.AreEqual("vml", registry.FindRelationshipTypeKind(TransitionalRelationships + "vmlDrawing"));
        Assert.AreEqual("vml", registry.FindRelationshipTypeKind(StrictRelationships + "vmlDrawing"));
        Assert.AreEqual("legacyDiagram", registry.FindRelationshipTypeKind(TransitionalRelationships + "legacyDiagramText"));
        Assert.AreEqual("vml", registry.FindContentTypeKind("application/vnd.openxmlformats-officedocument.vmlDrawing"));

        Assert.IsNull(registry.FindRelationshipTypeKind(TransitionalRelationships + "image"));
        Assert.IsNull(registry.FindRelationshipTypeKind(TransitionalRelationships + "slide"));
        Assert.IsNull(registry.FindRelationshipTypeKind("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail"));
        Assert.IsNull(registry.FindRelationshipTypeKind(TransitionalRelationships));
        Assert.IsNull(registry.FindContentTypeKind("application/vnd.openxmlformats-officedocument.presentationml.slide+xml"));
        Assert.IsNull(registry.FindContentTypeKind("APPLICATION/VND.OPENXMLFORMATS-OFFICEDOCUMENT.VMLDRAWING"));
    }

    [TestMethod]
    public void Lookups_TakeTheArgumentsAsWritten_AndNullIsRefused()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        Assert.IsNull(registry.FindNamespaceKind(V.ToUpperInvariant()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.FindNamespaceKind(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.FindElementKind(V, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.FindRelationshipTypeKind(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.FindContentTypeKind(null!));
    }

    [TestMethod]
    public void With_AddsEntriesToACopy_AndKeepsTheReceiverAndTheDefault()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        TransitionalOnlyContent extended = registry
            .WithElement("oleSpid", TransitionalP, "oleObj")
            .WithNamespace("custom", "http://example.com/transitional")
            .WithRelationshipType("custom", TransitionalRelationships + "customPart")
            .WithContentType("custom", "application/x-custom");

        Assert.AreEqual("oleSpid", extended.FindElementKind(TransitionalP, "oleObj"));
        Assert.IsNull(extended.FindElementKind(TransitionalP, "sld"), "an element entry covers one name, not its namespace");
        Assert.AreEqual("custom", extended.FindElementKind("http://example.com/transitional", "x"));
        Assert.AreEqual("custom", extended.FindRelationshipTypeKind(TransitionalRelationships + "customPart"));
        Assert.AreEqual("custom", extended.FindContentTypeKind("application/x-custom"));
        Assert.AreEqual("vml", extended.FindNamespaceKind(V), "the entries of the receiver stay");

        Assert.IsNull(registry.FindElementKind(TransitionalP, "oleObj"));
        Assert.IsNull(registry.FindNamespaceKind("http://example.com/transitional"));
        Assert.IsNull(TransitionalOnlyContent.Default.FindContentTypeKind("application/x-custom"));
    }

    [TestMethod]
    public void With_AnEntryThatExistsReturnsTheSameRegistry_AndANewKindReplacesTheOldOne()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        Assert.AreSame(registry, registry.WithNamespace("vml", V));
        Assert.AreSame(registry, registry.WithRelationshipType("vml", TransitionalRelationships + "vmlDrawing"));
        Assert.AreSame(registry, registry.WithContentType("vml", "application/vnd.openxmlformats-officedocument.vmlDrawing"));

        TransitionalOnlyContent withElement = registry.WithElement("k", TransitionalP, "oleObj");
        Assert.AreSame(withElement, withElement.WithElement("k", TransitionalP, "oleObj"));

        TransitionalOnlyContent replaced = registry.WithNamespace("other", V);
        Assert.AreEqual("other", replaced.FindNamespaceKind(V));
        Assert.AreEqual("vml", registry.FindNamespaceKind(V));
        Assert.AreEqual("other", withElement.WithElement("other", TransitionalP, "oleObj").FindElementKind(TransitionalP, "oleObj"));
    }

    [TestMethod]
    public void With_RefusesNullAndEmptyArguments()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default;
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.WithNamespace(null!, V));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.WithNamespace("k", null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.WithNamespace(string.Empty, V));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.WithNamespace("k", string.Empty));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.WithElement("k", string.Empty, "e"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.WithElement("k", V, string.Empty));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => registry.WithElement("k", V, null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.WithRelationshipType("k", string.Empty));
        _ = Assert.ThrowsExactly<ArgumentException>(() => registry.WithContentType("k", string.Empty));
    }

    [TestMethod]
    public void AStrictSpellingOfARegisteredNamespaceIsMappedBeforeTheLookup()
    {
        TransitionalOnlyContent registry = TransitionalOnlyContent.Default.WithElement("oleSpid", TransitionalP, "oleObj");
        Assert.AreEqual("oleSpid", registry.FindElementKind(StrictP, "oleObj"));
        Assert.AreEqual("oleSpid", registry.FindElementKind(TransitionalP, "oleObj"));
        Assert.IsNull(registry.FindElementKind(StrictP, "pic"));
    }

    [TestMethod]
    public void Strict_OmitsRegisteredElements_AndKeepsTheOthers()
    {
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);

        Assert.IsTrue(omission.ShouldOmitElement(V, "shape", Slide1));
        Assert.IsTrue(omission.ShouldOmitElement(O, "lock", Slide1));
        Assert.IsTrue(omission.ShouldOmitElement(Compat, "legacyDrawing", Slide1));
        Assert.IsFalse(omission.ShouldOmitElement(TransitionalP, "sp", Slide1));
        Assert.IsFalse(omission.ShouldOmitElement(StrictP, "sp", Slide1));
        Assert.IsFalse(omission.ShouldOmitElement(null, "shape", Slide1));
        Assert.IsFalse(omission.ShouldOmitElement(string.Empty, "shape", Slide1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => omission.ShouldOmitElement(V, null!));
    }

    [TestMethod]
    public void Strict_OmitsRegisteredNamespacesRelationshipsAndParts()
    {
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);

        Assert.IsTrue(omission.ShouldOmitNamespace(Compat), "the uri of an a:graphicData that holds a legacy drawing");
        Assert.IsFalse(omission.ShouldOmitNamespace("http://schemas.openxmlformats.org/drawingml/2006/chart"));
        Assert.IsTrue(omission.ShouldOmitRelationship(TransitionalRelationships + "vmlDrawing", Slide1));
        Assert.IsTrue(omission.ShouldOmitRelationship(StrictRelationships + "vmlDrawing", Slide1));
        Assert.IsFalse(omission.ShouldOmitRelationship(TransitionalRelationships + "image", Slide1));
        Assert.IsTrue(omission.ShouldOmitPart("application/vnd.openxmlformats-officedocument.vmlDrawing", "/ppt/drawings/vmlDrawing1.vml"));
        Assert.IsFalse(omission.ShouldOmitPart("application/vnd.openxmlformats-officedocument.presentationml.slide+xml", Slide1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => omission.ShouldOmitNamespace(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => omission.ShouldOmitRelationship(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => omission.ShouldOmitPart(null!));
    }

    [TestMethod]
    public void Transitional_OmitsNothingAndReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Transitional);

        Assert.IsFalse(omission.ShouldOmitElement(V, "shape", Slide1));
        Assert.IsFalse(omission.ShouldOmitNamespace(Compat, Slide1));
        Assert.IsFalse(omission.ShouldOmitRelationship(TransitionalRelationships + "vmlDrawing", Slide1));
        Assert.IsFalse(omission.ShouldOmitPart("application/vnd.openxmlformats-officedocument.vmlDrawing", Slide1));
        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.AreEqual(0, omission.OmittedKinds.Count);
        Assert.AreEqual(ConformanceClass.Transitional, omission.Conformance);
    }

    [TestMethod]
    public void Strict_ReportsPs0660OncePerKind_AcrossPartsAndKindsOfContent()
    {
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);

        // Three kinds of content of the VML kind on two slides: an element, a relationship and a part, then the legacy diagram kind twice.
        Assert.IsTrue(omission.ShouldOmitElement(V, "shapetype", Slide1));
        Assert.IsTrue(omission.ShouldOmitElement(V, "shape", Slide1));
        Assert.IsTrue(omission.ShouldOmitRelationship(TransitionalRelationships + "vmlDrawing", Slide2));
        Assert.IsTrue(omission.ShouldOmitPart("application/vnd.openxmlformats-officedocument.vmlDrawing", "/ppt/drawings/vmlDrawing2.vml"));
        Assert.IsTrue(omission.ShouldOmitNamespace(Compat, Slide2));
        Assert.IsTrue(omission.ShouldOmitRelationship(TransitionalRelationships + "legacyDiagramText", Slide2));

        Assert.AreEqual(2, sink.Diagnostics.Count);
        Diagnostic first = sink.Diagnostics[0];
        Assert.AreEqual("PS0660", first.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, first.Severity);
        Assert.AreEqual(Slide1, first.Location?.PartName);
        CollectionAssert.AreEqual(s_argumentNames, first.Arguments.Select(static a => a.Key).ToArray());
        Assert.AreEqual("vml", first.Arguments[0].Value);
        Assert.AreEqual("{" + V + "}shapetype", first.Arguments[1].Value);

        Diagnostic second = sink.Diagnostics[1];
        Assert.AreEqual("PS0660", second.Code.Value);
        Assert.AreEqual(Slide2, second.Location?.PartName);
        Assert.AreEqual("legacyDiagram", second.Arguments[0].Value);
        Assert.AreEqual(Compat, second.Arguments[1].Value);

        CollectionAssert.AreEqual(s_vmlThenLegacy, omission.OmittedKinds.ToArray());
    }

    [TestMethod]
    public void Strict_ADifferentOperationReportsAgain()
    {
        var sink = new CollectingDiagnosticsSink();
        var first = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);
        var second = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);

        Assert.IsTrue(first.ShouldOmitElement(V, "shape"));
        Assert.IsTrue(second.ShouldOmitElement(V, "shape"));

        Assert.AreEqual(2, sink.Diagnostics.Count);
        Assert.IsNull(sink.Diagnostics[0].Location, "no part name was given");
    }

    [TestMethod]
    public void Strict_StillOmitsWhenTheReportIsNotWanted_AndKeepsTheKind()
    {
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink, DiagnosticSeverity.Error), ConformanceClass.Strict);

        Assert.IsTrue(omission.ShouldOmitElement(V, "shape", Slide1));

        Assert.AreEqual(0, sink.Diagnostics.Count);
        CollectionAssert.AreEqual(s_vmlOnly, omission.OmittedKinds.ToArray());
    }

    [TestMethod]
    public void Strict_AGivenRegistryDecidesWhatIsOmitted()
    {
        var sink = new CollectingDiagnosticsSink();
        TransitionalOnlyContent registry = TransitionalOnlyContent.Empty.WithElement("oleSpid", TransitionalP, "control");
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict, registry);

        Assert.IsTrue(omission.ShouldOmitElement(TransitionalP, "control"));
        Assert.IsFalse(omission.ShouldOmitElement(V, "shape"), "the given registry replaces the default one");
        Assert.AreEqual("oleSpid", sink.Diagnostics[0].Arguments[0].Value);
    }

    [TestMethod]
    public void TrySkipElement_SkipsATransitionalOnlyElementWithItsContent()
    {
        const string Xml =
            "<p:a xmlns:p=\"" + TransitionalP + "\" xmlns:v=\"" + V + "\"><v:shape id=\"1\"><v:fill/><v:path/></v:shape><p:b/><v:line/><p:c/></p:a>";
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);
        using var reader = XmlReader.Create(new StringReader(Xml));

        var kept = new List<string>();
        _ = reader.Read();
        _ = reader.Read();
        while (reader.NodeType != XmlNodeType.EndElement)
        {
            if (reader.NodeType == XmlNodeType.Element && omission.TrySkipElement(reader, Slide1))
            {
                continue;
            }

            kept.Add(reader.LocalName);
            reader.Skip();
        }

        CollectionAssert.AreEqual(s_keptElements, kept);
        Assert.AreEqual(1, sink.Diagnostics.Count, "two elements of the VML kind, one report");
        Assert.AreEqual(Slide1, sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    public void TrySkipElement_LeavesAKeptElementAndANonElementWhereTheyAre()
    {
        var sink = new CollectingDiagnosticsSink();
        var omission = new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict);
        using var reader = XmlReader.Create(new StringReader("<p:a xmlns:p=\"" + TransitionalP + "\">text</p:a>"));

        Assert.IsFalse(omission.TrySkipElement(reader), "before the first read the reader is on no node");
        _ = reader.Read();
        Assert.IsFalse(omission.TrySkipElement(reader));
        Assert.AreEqual("a", reader.LocalName);
        _ = reader.Read();
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        Assert.IsFalse(omission.TrySkipElement(reader));
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => omission.TrySkipElement(null!));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void TrySkipElement_SkipsAnEmptyElement_AndTransitionalKeepsIt()
    {
        const string Xml = "<p:a xmlns:p=\"" + TransitionalP + "\" xmlns:v=\"" + V + "\"><v:shape/><p:b/></p:a>";
        var sink = new CollectingDiagnosticsSink();

        using var strictReader = XmlReader.Create(new StringReader(Xml));
        _ = strictReader.Read();
        _ = strictReader.Read();
        Assert.IsTrue(new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Strict).TrySkipElement(strictReader));
        Assert.AreEqual("b", strictReader.LocalName);

        using var transitionalReader = XmlReader.Create(new StringReader(Xml));
        _ = transitionalReader.Read();
        _ = transitionalReader.Read();
        Assert.IsFalse(new TransitionalOnlyOmission(NewScope(sink), ConformanceClass.Transitional).TrySkipElement(transitionalReader));
        Assert.AreEqual("shape", transitionalReader.LocalName);
    }

    [TestMethod]
    public void Constructor_RefusesANullScope_AndAnUndefinedClass()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new TransitionalOnlyOmission(null!, ConformanceClass.Strict));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TransitionalOnlyOmission(NewScope(new CollectingDiagnosticsSink()), (ConformanceClass)7));
    }
}
