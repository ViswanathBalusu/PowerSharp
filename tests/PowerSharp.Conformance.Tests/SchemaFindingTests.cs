// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Reporting;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of the part mapping and of the places that findings name (T36.05.03; FR-TST-192).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-192")]
public sealed class SchemaFindingTests
{
    [TestMethod]
    public void Finding_HasPartLineColumnPathAndMessage()
    {
        // The attribute is on line 6, and "size" starts at column 9. The block that markup compatibility removes shifts nothing.
        const string Xml = "<f:doc xmlns:f=\"urn:fixture\" xmlns:v=\"urn:vendor\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" mc:Ignorable=\"v\">\n"
            + "  <v:gone>\n"
            + "  </v:gone>\n"
            + "  <f:item size=\"1\"/>\n"
            + "  <f:item size=\"2\"/>\n"
            + "  <f:item\n"
            + "    size=\"x\"/>\n"
            + "</f:doc>";

        SchemaFinding finding = SchemaFixtures.Validate(Xml).Findings.Single();

        Assert.AreEqual("PSH-SC-001", finding.RuleId);
        Assert.AreEqual("/doc.xml", finding.Part);
        Assert.AreEqual(7, finding.Line);
        Assert.AreEqual(5, finding.Column);
        Assert.AreEqual("/f:doc[1]/f:item[3]", finding.Path);
        StringAssert.Contains(finding.Message, "size");
        StringAssert.StartsWith(finding.ToString(), "/doc.xml(7,5): PSH-SC-001 /f:doc[1]/f:item[3]: ");
    }

    // The message for a missing child comes at the end tag, still with the path of the parent.
    [TestMethod]
    public void IncompleteContent_NamesTheParent()
    {
        SchemaFinding finding = SchemaFixtures.Validate("<doc xmlns='urn:fixture'><item size='1'><extLst>\n</extLst></item></doc>").Findings.Single();

        Assert.AreEqual("/doc[1]/item[1]/extLst[1]", finding.Path);
        Assert.AreEqual(2, finding.Line);
    }

    [TestMethod]
    public void ManyErrors_AreCutPerPart()
    {
        SchemaValidationResult result = SchemaFixtures.Validate("<doc xmlns='urn:fixture'>" + string.Concat(Enumerable.Repeat("<item/>", 500)) + "</doc>");

        Assert.HasCount(100, result.Findings);
    }

    [TestMethod]
    public void Roots_FollowTheConformanceClassAndCanBeExtended()
    {
        const string Slide = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";

        Assert.AreEqual(new XmlQualifiedName("sld", "http://schemas.openxmlformats.org/presentationml/2006/main"), ContentTypeRoots.Default.Find(Slide, ConformanceClass.Transitional));
        Assert.AreEqual(new XmlQualifiedName("sld", "http://purl.oclc.org/ooxml/presentationml/main"), ContentTypeRoots.Default.Find(Slide + "; charset=utf-8", ConformanceClass.Strict));
        Assert.IsNull(ContentTypeRoots.Default.Find(SchemaFixtures.ContentType, ConformanceClass.Transitional));
        Assert.AreEqual("doc", SchemaFixtures.Roots.Find(SchemaFixtures.ContentType, ConformanceClass.Transitional)!.Name);
    }

    // Every root of the table exists in the published schemas of both classes.
    [TestMethod]
    [DataRow(ConformanceClass.Transitional)]
    [DataRow(ConformanceClass.Strict)]
    public void Roots_AreDeclaredByThePublishedSchemas(ConformanceClass conformance)
    {
        CompiledSchemas schemas = SchemaAssert.RequireSchemas().For(conformance);

        string[] missing = [.. ContentTypeRoots.Default.ContentTypes.Select(type => ContentTypeRoots.Default.Find(type, conformance)!).Where(root => !schemas.Set.GlobalElements.Contains(root)).Select(static root => root.ToString())];

        Assert.IsEmpty(missing, string.Join(", ", missing));
    }

    [TestMethod]
    public void UnknownXmlPart_IsNoted()
    {
        byte[] package = new OpcBuilder().AddPart("/custom.xml", "application/xml", "<any/>").AddPart("/picture.bin", "image/png", [1]).Build();

        SchemaValidationResult result = new SchemaValidator(SchemaFixtures.Sets()).Validate(new MemoryStream(package));

        Assert.IsTrue(result.IsValid, string.Join("\n", result.Findings));
        Assert.IsTrue(result.Notes.Any(static note => note.StartsWith("/custom.xml", StringComparison.Ordinal)));
        Assert.IsFalse(result.Notes.Any(static note => note.StartsWith("/picture.bin", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Findings_UseTheRulesOfTheHarness()
    {
        string[] rules = [.. HarnessRules.Schema.Select(static rule => rule.Id)];

        CollectionAssert.AreEqual((string[])["PSH-SC-001", "PSH-SC-002", "PSH-SC-003"], rules);
    }
}
