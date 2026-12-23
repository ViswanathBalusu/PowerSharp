// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Testing.Tests;

/// <summary>Tests of the schema gate (T36.05.04; FR-TST-194).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-194")]
public sealed class SchemaAssertTests
{
    private const string CoreProperties = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" elementFormDefault="qualified">
          <xs:element name="coreProperties"><xs:complexType><xs:sequence><xs:element name="revision" type="xs:int" maxOccurs="unbounded"/></xs:sequence></xs:complexType></xs:element>
        </xs:schema>
        """;

    [TestMethod]
    public void Valid_FailsWithTheFindings()
    {
        SchemaAssert.Valid(Package("<revision>1</revision>"), Fixture());

        AssertFailedException exception = Assert.ThrowsExactly<AssertFailedException>(() => SchemaAssert.Valid(Package("<revision>one</revision>"), Fixture(), "the fixture"));

        StringAssert.Contains(exception.Message, "the fixture: 1 schema errors (Transitional)");
        StringAssert.Contains(exception.Message, "/docProps/core.xml(1,");
        StringAssert.Contains(exception.Message, "/coreProperties[1]/revision[1]");
    }

    [TestMethod]
    public void Valid_ShowsTheFirstFindingsOnly()
    {
        AssertFailedException exception = Assert.ThrowsExactly<AssertFailedException>(() => SchemaAssert.Valid(Package(string.Concat(Enumerable.Repeat("<revision>one</revision>", 25))), Fixture()));

        StringAssert.Contains(exception.Message, "... and 5 more");
    }

    [TestMethod]
    public void Valid_WithThePublishedSchemas()
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();

        SchemaAssert.Valid(MinimalPptx.Transitional(), sets);
        SchemaAssert.Valid(MinimalPptx.Strict(), sets);
    }

    private static SchemaSets Fixture()
    {
        IReadOnlyList<SchemaDocument> documents = [new SchemaDocument("core.xsd", Encoding.UTF8.GetBytes(CoreProperties))];
        return new SchemaSets(() => documents, () => documents);
    }

    private static byte[] Package(string content)
    {
        const string ContentType = "application/vnd.openxmlformats-package.core-properties+xml";
        return new OpcBuilder().AddPart("/docProps/core.xml", ContentType, "<coreProperties xmlns=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\">" + content + "</coreProperties>").Build();
    }
}
