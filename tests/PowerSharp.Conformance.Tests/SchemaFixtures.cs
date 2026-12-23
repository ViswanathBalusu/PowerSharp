// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Tests;

/// <summary>A small vocabulary with an extension, for the tests of the schema harness that must run without the published schemas.</summary>
internal static class SchemaFixtures
{
    public const string ContentType = "application/x-fixture+xml";

    private const string Base = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns="urn:fixture" targetNamespace="urn:fixture" elementFormDefault="qualified">
          <xs:element name="doc">
            <xs:complexType>
              <xs:sequence>
                <xs:element name="item" minOccurs="0" maxOccurs="unbounded">
                  <xs:complexType>
                    <xs:sequence><xs:element name="extLst" minOccurs="0"><xs:complexType><xs:sequence><xs:any processContents="lax"/></xs:sequence></xs:complexType></xs:element></xs:sequence>
                    <xs:attribute name="size" type="xs:int" use="required"/>
                  </xs:complexType>
                </xs:element>
              </xs:sequence>
            </xs:complexType>
          </xs:element>
        </xs:schema>
        """;

    private const string Extension = """
        <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns="urn:fixture-ext" targetNamespace="urn:fixture-ext" elementFormDefault="qualified">
          <xs:element name="glow"><xs:complexType><xs:attribute name="radius" type="xs:unsignedInt" use="required"/></xs:complexType></xs:element>
          <xs:attribute name="dur" type="xs:unsignedInt"/>
        </xs:schema>
        """;

    public static ContentTypeRoots Roots { get; } = ContentTypeRoots.Default.With(ContentType, new XmlQualifiedName("doc", "urn:fixture"));

    public static SchemaDocument ExtensionDocument { get; } = new("fixture-ext.xsd", Encoding.UTF8.GetBytes(Extension));

    public static SchemaSets Sets(params SchemaDocument[] extensions)
    {
        IReadOnlyList<SchemaDocument> documents = [new SchemaDocument("fixture.xsd", Encoding.UTF8.GetBytes(Base))];
        return new SchemaSets(() => documents, () => documents, () => extensions);
    }

    public static SchemaValidationResult Validate(string xml, params SchemaDocument[] extensions)
    {
        byte[] package = new OpcBuilder().AddPart("/doc.xml", ContentType, xml).Build();
        return new SchemaValidator(Sets(extensions), Roots).Validate(new MemoryStream(package));
    }
}
