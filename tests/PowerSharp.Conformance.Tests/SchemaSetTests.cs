// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of the schema cache and the compiled sets (T36.05.01; FR-TST-190, FR-TST-195).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-190")]
[Requirement("FR-TST-195")]
public sealed class SchemaSetTests
{
    [TestMethod]
    [DataRow(ConformanceClass.Transitional, "http://schemas.openxmlformats.org/presentationml/2006/main")]
    [DataRow(ConformanceClass.Strict, "http://purl.oclc.org/ooxml/presentationml/main")]
    public void PublishedSet_Compiles(ConformanceClass conformance, string presentationNamespace)
    {
        CompiledSchemas schemas = SchemaAssert.RequireSchemas().For(conformance);

        Assert.IsTrue(schemas.Set.IsCompiled);
        Assert.IsTrue(schemas.Set.GlobalElements.Contains(new XmlQualifiedName("sld", presentationNamespace)));
        CollectionAssert.Contains(schemas.Namespaces.ToArray(), "http://schemas.openxmlformats.org/package/2006/content-types");
        Assert.AreSame(schemas, SchemaSets.Default.For(conformance), "compiled once");
    }

    [TestMethod]
    public void Read_ChangedFile_Fails()
    {
        using TestTempDirectory directory = new();
        byte[] published = "published"u8.ToArray();
        ExternalSuites suites = new(directory.Path, [new ExternalSuite("fixture", "1", "MIT", [new ExternalArchive("a/fixture.xsd", Convert.ToHexStringLower(SHA256.HashData(published)))])]);
        string path = Path.Combine(directory.Path, "a", "fixture.xsd");

        Assert.IsFalse(suites.AreCached("fixture"));
        SuiteNotCachedException missing = Assert.ThrowsExactly<SuiteNotCachedException>(() => _ = suites.Read("fixture"));
        StringAssert.Contains(missing.Message, ExternalSuites.FetchCommand);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, published);
        CollectionAssert.AreEqual(published, new SchemaCache(suites).Read("fixture").Single().Content);

        File.WriteAllBytes(path, "publishee"u8.ToArray());
        InvalidDataException changed = Assert.ThrowsExactly<InvalidDataException>(() => _ = suites.Read("fixture"));
        StringAssert.Contains(changed.Message, "SHA-256");
    }

    // An import with a location that would need the network: the location is not followed, and the missing namespace is an error.
    [TestMethod]
    public void Compile_DoesNotFollowLocations()
    {
        const string Schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:o="urn:other" targetNamespace="urn:a">
              <xs:import namespace="urn:other" schemaLocation="http://localhost:9/other.xsd"/>
              <xs:element name="a" type="o:Missing"/>
            </xs:schema>
            """;

        XmlSchemaException exception = Assert.ThrowsExactly<XmlSchemaException>(() => _ = CompiledSchemas.Compile([new SchemaDocument("a.xsd", Encoding.UTF8.GetBytes(Schema))]));

        StringAssert.Contains(exception.Message, "urn:other:Missing");
    }

    [TestMethod]
    public void Registry_HasTheSchemaSuites()
    {
        var suites = ExternalSuites.Open(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));

        foreach (string name in (string[])[SchemaCache.TransitionalSuite, SchemaCache.StrictSuite, SchemaCache.PackagingSuite, SchemaCache.XmlNamespaceSuite, SchemaCache.OpenXpsSuite])
        {
            ExternalSuite suite = suites.Get(name);
            Assert.AreNotEqual(string.Empty, suite.License);
            Assert.IsTrue(suite.Archives.All(static archive => archive.Sha256.Length == 64), name);
        }
    }
}
