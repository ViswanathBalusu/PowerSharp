// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the detection of the conformance class of a PPTX-family package (<see cref="ConformanceDetector"/>, T21.06.02, FR-PPTX-181): the class
/// comes from the namespace and the <c>conformance</c> attribute of the root of the main part. The namespaces, attribute values and expected classes
/// are typed out from ISO/IEC 29500-1 clause 2 and spec 21 section 4.7, and the packages are built with the independent <see cref="OpcBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-181")]
public sealed class ConformanceDetectorTests
{
    private const string TransitionalPml = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string StrictPml = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string TransitionalOdr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string StrictOdr = "http://purl.oclc.org/ooxml/officeDocument/relationships/";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string Main = "/ppt/presentation.xml";

    // ---- Classify: namespace and attribute ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Classify_StrictRootNamespace_IsStrictWhateverTheAttributeSays()
    {
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify(StrictPml, null));
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify(StrictPml, "strict"));
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify(StrictPml, "transitional"));
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify(StrictPml, string.Empty));
    }

    [TestMethod]
    public void Classify_TransitionalRootNamespace_FollowsTheAttribute()
    {
        // The attribute marks Strict even in a Transitional namespace; without it, or with any other value, the package is Transitional.
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify(TransitionalPml, "strict"));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(TransitionalPml, null));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(TransitionalPml, "transitional"));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(TransitionalPml, string.Empty));
    }

    [TestMethod]
    public void Classify_AttributeValueIsCaseSensitive()
    {
        // The value is an enumeration of the schema: "Strict" and "STRICT" are not "strict".
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(TransitionalPml, "Strict"));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(TransitionalPml, "STRICT"));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(TransitionalPml, " strict"));
    }

    [TestMethod]
    public void Classify_RootWithoutNamespaceOrOfOtherVocabulary_IsTransitional()
    {
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(null, null));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify(string.Empty, null));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify("urn:example:other", null));
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify("http://purl.oclc.org/ooxml/", null), "The bare prefix is no namespace of the family.");
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.Classify("http://PURL.oclc.org/ooxml/presentationml/main", null), "Namespaces are compared exactly.");
    }

    [TestMethod]
    public void Classify_OtherStrictFamilyNamespace_IsStrict()
    {
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify("http://purl.oclc.org/ooxml/drawingml/main", null));
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.Classify("http://purl.oclc.org/ooxml/wordprocessingml/main", null));
    }

    // ---- DetectFromMainPart: the root of a stream ---------------------------------------------------------------------------------------

    [TestMethod]
    public void DetectFromMainPart_StrictRoot_IsStrict()
    {
        Assert.AreEqual(OoxmlConformance.Strict, FromXml("<p:presentation xmlns:p=\"" + StrictPml + "\"><p:sldSz cx=\"1\" cy=\"1\"/></p:presentation>"));
    }

    [TestMethod]
    public void DetectFromMainPart_TransitionalRootWithStrictAttribute_IsStrict()
    {
        Assert.AreEqual(OoxmlConformance.Strict, FromXml("<p:presentation xmlns:p=\"" + TransitionalPml + "\" conformance=\"strict\"/>"));
    }

    [TestMethod]
    public void DetectFromMainPart_FirstEditionAndTransitionalRoots_AreTransitional()
    {
        // A file of the 1st edition has the Transitional namespace and no conformance attribute, as a Transitional file of the 2016 edition does.
        Assert.AreEqual(OoxmlConformance.Transitional, FromXml("<p:presentation xmlns:p=\"" + TransitionalPml + "\"/>"));
        Assert.AreEqual(OoxmlConformance.Transitional, FromXml("<p:presentation xmlns:p=\"" + TransitionalPml + "\" conformance=\"transitional\"/>"));
        Assert.AreEqual(OoxmlConformance.Transitional, FromXml("<presentation xmlns=\"" + TransitionalPml + "\"/>"));
    }

    [TestMethod]
    public void DetectFromMainPart_PrologAndDefaultNamespace_AreRead()
    {
        Assert.AreEqual(
            OoxmlConformance.Strict,
            FromXml("\uFEFF<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<!-- c -->\r\n<presentation xmlns=\"" + StrictPml + "\"/>"));
    }

    [TestMethod]
    public void DetectFromMainPart_AttributeInAForeignNamespace_IsNotTheConformanceAttribute()
    {
        // Only the attribute without a namespace is the conformance attribute; x:conformance is somebody else's.
        Assert.AreEqual(
            OoxmlConformance.Transitional,
            FromXml("<p:presentation xmlns:p=\"" + TransitionalPml + "\" xmlns:x=\"urn:x\" x:conformance=\"strict\"/>"));
    }

    [TestMethod]
    public void DetectFromMainPart_NoEvidence_ReturnsNull()
    {
        Assert.IsNull(FromXml(string.Empty));
        Assert.IsNull(FromXml("   "));
        Assert.IsNull(FromXml("<p:presentation"), "A start tag that is not complete.");
        Assert.IsNull(FromXml("not xml at all"));
        Assert.IsNull(FromXml("<!DOCTYPE p [<!ENTITY e \"x\">]><p xmlns=\"" + StrictPml + "\"/>"), "A document type declaration is refused, so it gives no evidence.");
    }

    [TestMethod]
    public void DetectFromMainPart_LeavesTheStreamOpenAndReadsOnlyTheRoot()
    {
        // The part is large and damaged after its root: detection stops at the start tag of the root.
        string xml = "<p:presentation xmlns:p=\"" + StrictPml + "\"><p:broken></p:presentation>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using OperationScope scope = NewScope();

        OoxmlConformance? result = ConformanceDetector.DetectFromMainPart(stream, scope, Main);

        Assert.AreEqual(OoxmlConformance.Strict, result);
        Assert.IsTrue(stream.CanRead, "The caller owns the stream.");
    }

    [TestMethod]
    public void DetectFromMainPart_NullArguments_Throw()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => ConformanceDetector.DetectFromMainPart(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ConformanceDetector.DetectFromMainPart(stream, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ConformanceDetector.Detect(null!));
    }

    // ---- Detect: an open package --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Detect_StrictPackage_IsStrict()
    {
        OpcBuilder builder = Deck(StrictOdr, "<p:presentation xmlns:p=\"" + StrictPml + "\" conformance=\"strict\"/>");

        Assert.AreEqual(OoxmlConformance.Strict, DetectPackage(builder));
    }

    [TestMethod]
    public void Detect_TransitionalPackage_IsTransitional()
    {
        OpcBuilder builder = Deck(TransitionalOdr, "<p:presentation xmlns:p=\"" + TransitionalPml + "\"/>");

        Assert.AreEqual(OoxmlConformance.Transitional, DetectPackage(builder));
    }

    [TestMethod]
    public void Detect_TransitionalNamespaceWithStrictAttribute_IsStrict()
    {
        OpcBuilder builder = Deck(TransitionalOdr, "<p:presentation xmlns:p=\"" + TransitionalPml + "\" conformance=\"strict\"/>");

        Assert.AreEqual(OoxmlConformance.Strict, DetectPackage(builder));
    }

    [TestMethod]
    public void Detect_MainPartDecidesWhenTheRelationshipTypeDisagrees()
    {
        // The value syntax belongs to the content, so the root wins over the spelling of the relationship type, in both directions.
        OpcBuilder strictContent = Deck(TransitionalOdr, "<p:presentation xmlns:p=\"" + StrictPml + "\"/>");
        OpcBuilder transitionalContent = Deck(StrictOdr, "<p:presentation xmlns:p=\"" + TransitionalPml + "\"/>");

        Assert.AreEqual(OoxmlConformance.Strict, DetectPackage(strictContent));
        Assert.AreEqual(OoxmlConformance.Transitional, DetectPackage(transitionalContent));
    }

    [TestMethod]
    public void Detect_UnreadableMainPart_FallsBackToTheRelationshipType()
    {
        Assert.AreEqual(OoxmlConformance.Strict, DetectPackage(Deck(StrictOdr, "<p:presentation")));
        Assert.AreEqual(OoxmlConformance.Transitional, DetectPackage(Deck(TransitionalOdr, "<p:presentation")));
    }

    [TestMethod]
    public void Detect_NeverReportsAsLoadedOrFirstEdition()
    {
        OoxmlConformance[] results =
        [
            DetectPackage(Deck(TransitionalOdr, "<p:presentation xmlns:p=\"" + TransitionalPml + "\"/>")),
            DetectPackage(Deck(StrictOdr, "<p:presentation xmlns:p=\"" + StrictPml + "\"/>")),
            DetectPackage(Deck(TransitionalOdr, "<broken")),
        ];

        foreach (OoxmlConformance result in results)
        {
            Assert.IsTrue(result is OoxmlConformance.Transitional or OoxmlConformance.Strict, result.ToString());
        }
    }

    // ---- The mappings between the two enumerations ----------------------------------------------------------------------------------------

    [TestMethod]
    public void FromClass_MapsBothClasses_AndRefusesOthers()
    {
        Assert.AreEqual(OoxmlConformance.Transitional, ConformanceDetector.FromClass(ConformanceClass.Transitional));
        Assert.AreEqual(OoxmlConformance.Strict, ConformanceDetector.FromClass(ConformanceClass.Strict));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ConformanceDetector.FromClass((ConformanceClass)99));
    }

    [TestMethod]
    public void ToClass_MapsEveryClassAReadOrASaveNames_AndRefusesAsLoaded()
    {
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.ToClass(OoxmlConformance.Transitional));
        Assert.AreEqual(ConformanceClass.Strict, ConformanceDetector.ToClass(OoxmlConformance.Strict));
        Assert.AreEqual(ConformanceClass.Transitional, ConformanceDetector.ToClass(OoxmlConformance.Ecma376First), "The first edition is read with the Transitional syntax.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ConformanceDetector.ToClass(OoxmlConformance.AsLoaded));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ConformanceDetector.ToClass((OoxmlConformance)99));
    }

    // ---- Presentation.SourceConformance ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SourceConformance_OfANewPresentation_IsNull()
    {
        var presentation = new Presentation();

        Assert.IsNull(presentation.SourceConformance, "A presentation that was not read has no source class.");
    }

    [TestMethod]
    public void SourceConformance_AssignedByTheReader_IsExposed()
    {
        var presentation = new Presentation { SourceConformance = ConformanceDetector.Classify(StrictPml, null) };

        Assert.AreEqual(OoxmlConformance.Strict, presentation.SourceConformance);
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
    }

    private static OoxmlConformance? FromXml(string xml)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using OperationScope scope = NewScope();
        return ConformanceDetector.DetectFromMainPart(stream, scope, Main);
    }

    private static OpcBuilder Deck(string relationshipPrefix, string mainXml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(relationshipPrefix + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, PresentationType, mainXml));
        return builder;
    }

    private static OoxmlConformance DetectPackage(OpcBuilder builder)
    {
        using var source = new MemoryStream(builder.Build());
        using OperationScope scope = NewScope();
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        return ConformanceDetector.Detect(package);
    }
}
