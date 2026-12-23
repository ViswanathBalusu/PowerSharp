// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of the second pass with extension schemas (T36.05.05; FR-TST-193), with a fixture extension.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-193")]
public sealed class ExtensionSchemaTests
{
    private const string Prefix = "<doc xmlns='urn:fixture' xmlns:e='urn:fixture-ext' xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006' mc:Ignorable='e'>";

    [TestMethod]
    public void WithoutExtensionSchemas_ThePassIsSkippedWithANote()
    {
        SchemaValidationResult result = SchemaFixtures.Validate(Prefix + "<item size='1'><extLst><e:glow radius='x'/></extLst></item></doc>");

        Assert.IsTrue(result.IsValid, string.Join("\n", result.Findings));
        Assert.IsTrue(result.Notes.Any(static note => note.Contains("extension pass was skipped", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("<item size='1'><extLst><e:glow radius='5'/></extLst></item>", null, null)]
    [DataRow("<item size='1' e:dur='20'/>", null, null)]
    [DataRow("<item size='1'/><item size='1'><extLst><e:glow radius='x'/></extLst></item>", "/doc[1]/item[2]/extLst[1]/e:glow[1]", "radius")]
    [DataRow("<item size='1'><extLst><e:glow/></extLst></item>", "/doc[1]/item[1]/extLst[1]/e:glow[1]", "radius")]
    [DataRow("<item size='1'><extLst><e:shine/></extLst></item>", "/doc[1]/item[1]/extLst[1]/e:shine[1]", "e:shine|urn:fixture-ext:shine")]
    [DataRow("<item size='1' e:dur='soon'/>", "/doc[1]/item[1]/@e:dur", "soon")]
    [DataRow("<item size='1' e:late='1'/>", "/doc[1]/item[1]/@e:late", "does not declare")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires='e'><item size='1'><extLst><e:glow/></extLst></item></mc:Choice></mc:AlternateContent>", "/doc[1]/item[1]/extLst[1]/e:glow[1]", "radius")]
    public void WithExtensionSchemas_ExtensionContentIsValidated(string content, string? path, string? message)
    {
        SchemaValidationResult result = SchemaFixtures.Validate(Prefix + content + "</doc>", SchemaFixtures.ExtensionDocument);

        if (path is null)
        {
            Assert.AreEqual(string.Empty, string.Join("\n", result.Findings));
            return;
        }

        SchemaFinding finding = result.Findings.Single();
        Assert.AreEqual("PSH-SC-003", finding.RuleId);
        Assert.AreEqual(path, finding.Path);
        Assert.IsTrue(message!.Split('|').Any(finding.Message.Contains), finding.Message);
    }

    [TestMethod]
    public void ReadDirectory_TakesTheSchemasInOrder()
    {
        using TestTempDirectory directory = new();
        File.WriteAllText(Path.Combine(directory.Path, "b.xsd"), "b");
        File.WriteAllText(Path.Combine(directory.Path, "a.xsd"), "a");
        File.WriteAllText(Path.Combine(directory.Path, "readme.txt"), "c");

        CollectionAssert.AreEqual((string[])["a.xsd", "b.xsd"], ExtensionSchemas.ReadDirectory(directory.Path).Select(static document => document.Name).ToArray());
        Assert.IsEmpty(ExtensionSchemas.ReadDirectory(Path.Combine(directory.Path, "missing")));
    }

    [TestMethod]
    public void OpenSpecification_GivesTheSchemasOfItsCodeParagraphs()
    {
        IReadOnlyList<SchemaDocument> schemas = OpenSpecificationSchemas.Extract("[MS-X]", Document(
            Paragraph(null, "<xsd:schema> in the text is no schema"),
            Paragraph("Code", "<xsd:schema targetNamespace=\"urn:one\" xmlns:s=\"urn:shared\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">"),
            Paragraph("Code", "  <xsd:attribute name=\"id\" type=\"a:ST_Guid\"/>"),
            Paragraph("Code", "</xsd:schema>"),
            Paragraph("Heading2", "Another"),
            Paragraph("Code", "<xsd:schema targetNamespace=\"urn:two\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"></xsd:schema>")));

        CollectionAssert.AreEqual((string[])["[MS-X]: urn:one", "[MS-X]: urn:two"], schemas.Select(static schema => schema.Name).ToArray());
        string first = System.Text.Encoding.UTF8.GetString(schemas[0].Content);
        Assert.Contains("<xsd:import namespace=\"urn:shared\"", first, "What is declared is imported.");
        Assert.Contains("type=\"sharedTypes:ST_Guid\"", first, "The type is taken from where ECMA-376 has it now.");
    }

    [TestMethod]
    public void OpenSpecification_WithAnInterruptedSchemaOrWithoutOne_IsRefused()
    {
        string start = Paragraph("Code", "<xsd:schema targetNamespace=\"urn:one\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\">");

        _ = Assert.ThrowsExactly<InvalidDataException>(() => OpenSpecificationSchemas.Extract("x", Document(start)));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => OpenSpecificationSchemas.Extract("x", Document(start, Paragraph("Heading2", "Next"), Paragraph("Code", "</xsd:schema>"))));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => OpenSpecificationSchemas.Extract("x", Document(Paragraph("Code", "<other/>"))));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => OpenSpecificationSchemas.Extract("x", "no XML"u8.ToArray()));
    }

    [TestMethod]
    [DataRow(PowerSharp.Packaging.Opc.ConformanceClass.Transitional)]
    [DataRow(PowerSharp.Packaging.Opc.ConformanceClass.Strict)]
    public void PublishedExtensionSchemas_CompileWithThoseOfEcma376(PowerSharp.Packaging.Opc.ConformanceClass conformance)
    {
        ExtensionSchemas? extensions = SchemaAssert.RequireSchemas().ExtensionsFor(conformance);
        if (extensions is null)
        {
            Assert.Inconclusive("The extension schemas are not in the cache. Fetch them with: " + PowerSharp.Testing.Suites.ExternalSuites.FetchCommand);
        }

        // One namespace of each document, and the count of the two appendices without the four schemas that are left out.
        Assert.Contains("http://schemas.microsoft.com/office/powerpoint/2010/main", extensions.Namespaces);
        Assert.Contains("http://schemas.microsoft.com/office/drawing/2010/main", extensions.Namespaces);
        Assert.HasCount(58, extensions.Namespaces);
    }

    private static string Paragraph(string? style, string text)
    {
        string properties = style is null ? string.Empty : $"<w:pPr><w:pStyle w:val='{style}'/></w:pPr>";
        return $"<w:p>{properties}<w:r><w:t xml:space='preserve'>{System.Security.SecurityElement.Escape(text)}</w:t></w:r></w:p>";
    }

    private static byte[] Document(params string[] paragraphs)
    {
        return System.Text.Encoding.UTF8.GetBytes("<w:document xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main'><w:body>" + string.Concat(paragraphs) + "</w:body></w:document>");
    }
}
