// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Namespaces;

/// <summary>
/// Writing Strict (T06.08.01, FR-PKG-304): <see cref="NamespaceMappingWriter"/> maps every Transitional namespace of the table of spec 06
/// section 6.9 to its Strict counterpart in elements, attributes and declarations, leaves prefixes and every other namespace alone, selects the
/// value syntax, and the relationships writer maps the relationship types. The expected namespace URIs are written out here from the target
/// namespaces of the ISO/IEC 29500-1:2016 Strict schemas and of the ECMA-376-1:2016 Transitional schemas, not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-304")]
public sealed class StrictWriterTests
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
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

    // Namespaces that the writer must not change: OPC and markup compatibility (the same in both classes), Office extensions, XML itself,
    // Strict namespaces (already Strict), a Strict-family namespace that the table does not list, and the empty namespace.
    private static readonly string[] s_unchangedNamespaces =
    [
        "http://schemas.openxmlformats.org/package/2006/relationships",
        "http://schemas.openxmlformats.org/package/2006/content-types",
        "http://schemas.openxmlformats.org/package/2006/metadata/core-properties",
        "http://schemas.openxmlformats.org/package/2006/digital-signature",
        "http://schemas.openxmlformats.org/markup-compatibility/2006",
        "http://schemas.microsoft.com/office/powerpoint/2010/main",
        "http://schemas.microsoft.com/office/drawing/2010/main",
        "http://purl.oclc.org/ooxml/presentationml/main",
        "http://purl.oclc.org/ooxml/wordprocessingml/main",
        "urn:schemas-microsoft-com:vml",
    ];

    // The types of the relationships of RelationshipsWriter_Strict_MapsTheTypesOfTheOfficeDocumentVocabulary as the Strict schemas spell them.
    private static readonly string[] s_strictTypes =
    [
        "http://purl.oclc.org/ooxml/officeDocument/relationships/slide",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/theme",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/hyperlink",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/extendedProperties",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/customProperties",
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail",
        "http://schemas.microsoft.com/office/2011/relationships/webextension",
    ];

    public static IEnumerable<object[]> TableRows()
    {
        foreach (string[] row in s_schemaTargets)
        {
            yield return row;
        }
    }

    // ---- construction and the value syntax ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Constructor_RejectsANullWriterAndAnUndefinedClass()
    {
        using var inner = XmlWriter.Create(new MemoryStream());

        Assert.ThrowsExactly<ArgumentNullException>(() => new NamespaceMappingWriter(null!, ConformanceClass.Strict));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new NamespaceMappingWriter(inner, (ConformanceClass)9));
    }

    [TestMethod]
    public void ValueSyntax_FollowsTheConformanceClass()
    {
        using var inner = XmlWriter.Create(new MemoryStream());
        using var strict = new NamespaceMappingWriter(inner, ConformanceClass.Strict);
        using var transitional = new NamespaceMappingWriter(XmlWriter.Create(new MemoryStream()), ConformanceClass.Transitional);

        Assert.AreEqual(ConformanceClass.Strict, strict.Conformance);
        Assert.AreEqual(OoxmlValueSyntax.Strict, strict.ValueSyntax);
        Assert.AreEqual(ConformanceClass.Transitional, transitional.Conformance);
        Assert.AreEqual(OoxmlValueSyntax.Transitional, transitional.ValueSyntax);
    }

    [TestMethod]
    public void ValueSyntax_StrictWritesPercentStringsAndTransitionalWritesIntegers()
    {
        using var strict = new NamespaceMappingWriter(XmlWriter.Create(new MemoryStream()), ConformanceClass.Strict);
        using var transitional = new NamespaceMappingWriter(XmlWriter.Create(new MemoryStream()), ConformanceClass.Transitional);

        // 50 % is 50,000 units of 1/100,000 (ECMA-376-1 ST_Percentage); the Strict schema spells it as a percent string.
        Assert.AreEqual("50%", Format(Ratio.FromPercent(50), strict.ValueSyntax));
        Assert.AreEqual("-12.5%", Format(Ratio.FromPercent(-12.5), strict.ValueSyntax));
        Assert.AreEqual("100%", Format(Ratio.FromPercent(100), strict.ValueSyntax));
        Assert.AreEqual("50000", Format(Ratio.FromPercent(50), transitional.ValueSyntax));
        Assert.AreEqual("-12500", Format(Ratio.FromPercent(-12.5), transitional.ValueSyntax));
        Assert.AreEqual("100000", Format(Ratio.FromPercent(100), transitional.ValueSyntax));
    }

    [TestMethod]
    public void ValueSyntax_PercentStringIsWrittenThroughTheWriter()
    {
        string strict = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("a", "alpha", TransitionalA);
            writer.WriteAttributeString("val", Format(Ratio.FromPercent(75), writer.ValueSyntax));
            writer.WriteEndElement();
        });

        var root = XElement.Parse(strict);
        Assert.AreEqual(XName.Get("alpha", StrictA), root.Name);
        Assert.AreEqual("75%", (string?)root.Attribute("val"));
    }

    // ---- every row of the table -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void Strict_ElementInATransitionalNamespace_IsWrittenInTheStrictNamespace(string vocabulary, string transitional, string strict)
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("x", "item", transitional);
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<x:item xmlns:x=\"{strict}\" />", xml, vocabulary);
        var root = XElement.Parse(xml);
        Assert.AreEqual(XName.Get("item", strict), root.Name, vocabulary);
    }

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void Strict_AttributeInATransitionalNamespace_IsWrittenInTheStrictNamespace(string vocabulary, string transitional, string strict)
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("item");
            writer.WriteAttributeString("x", "att", transitional, "v");
            writer.WriteEndElement();
        });

        var root = XElement.Parse(xml);
        Assert.AreEqual("v", (string?)root.Attribute(XName.Get("att", strict)), vocabulary);
        Assert.IsNull(root.Attribute(XName.Get("att", transitional)), vocabulary);
        Assert.AreEqual("x", root.GetPrefixOfNamespace(strict), vocabulary);
        Assert.IsNull(root.GetPrefixOfNamespace(transitional), vocabulary);
    }

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void Strict_Declaration_IsWrittenWithTheStrictNamespaceInEveryForm(string vocabulary, string transitional, string strict)
    {
        string expectedPrefixed = $"<x:item xmlns:x=\"{strict}\" />";
        string expectedDefault = $"<item xmlns=\"{strict}\" />";

        // The form of SafeXml's NamespaceDeclarations.WriteTo: the namespace of xmlns given.
        Assert.AreEqual(expectedPrefixed, Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("x", "item", transitional);
            writer.WriteAttributeString("xmlns", "x", XmlnsNamespace, transitional);
            writer.WriteEndElement();
        }), vocabulary + " (prefixed, xmlns namespace)");

        // The framework's own form: no namespace given.
        Assert.AreEqual(expectedPrefixed, Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("x", "item", transitional);
            writer.WriteAttributeString("xmlns", "x", null, transitional);
            writer.WriteEndElement();
        }), vocabulary + " (prefixed, no namespace)");

        // Written in three calls, as WriteStartAttribute, WriteString, WriteEndAttribute.
        Assert.AreEqual(expectedPrefixed, Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("x", "item", transitional);
            writer.WriteStartAttribute("xmlns", "x", XmlnsNamespace);
            writer.WriteString(transitional);
            writer.WriteEndAttribute();
            writer.WriteEndElement();
        }), vocabulary + " (three calls)");

        // The default namespace, with the namespace of xmlns and without.
        Assert.AreEqual(expectedDefault, Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement(string.Empty, "item", transitional);
            writer.WriteAttributeString("xmlns", XmlnsNamespace, transitional);
            writer.WriteEndElement();
        }), vocabulary + " (default, xmlns namespace)");
        Assert.AreEqual(expectedDefault, Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement(null, "item", transitional);
            writer.WriteAttributeString("xmlns", transitional);
            writer.WriteEndElement();
        }), vocabulary + " (default, no namespace)");
    }

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void Transitional_WritesEveryRowAsItIs(string vocabulary, string transitional, string strict)
    {
        string xml = Write(ConformanceClass.Transitional, writer =>
        {
            writer.WriteStartElement("x", "item", transitional);
            writer.WriteAttributeString("xmlns", "y", XmlnsNamespace, transitional);
            writer.WriteAttributeString("y", "att", transitional, "v");
            writer.WriteEndElement();
        });

        Assert.IsFalse(xml.Contains(strict, StringComparison.Ordinal), vocabulary);
        var root = XElement.Parse(xml);
        Assert.AreEqual(XName.Get("item", transitional), root.Name, vocabulary);
        Assert.AreEqual("v", (string?)root.Attribute(XName.Get("att", transitional)), vocabulary);
    }

    [TestMethod]
    [DynamicData(nameof(TableRows))]
    public void Strict_AStrictNamespaceThatTheCallerAlreadyUsesIsKept(string vocabulary, string transitional, string strict)
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("x", "item", strict);
            writer.WriteAttributeString("xmlns", "x", XmlnsNamespace, strict);
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<x:item xmlns:x=\"{strict}\" />", xml, vocabulary);
        Assert.IsFalse(xml.Contains(transitional, StringComparison.Ordinal), vocabulary);
    }

    // ---- prefixes, other namespaces and values --------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Strict_PrefixesStayAndTheDeclarationsStayInTheirOrder()
    {
        string Body(ConformanceClass conformance, string p, string a, string r)
        {
            return Write(conformance, writer =>
            {
                // The declarations come from the deterministic order of FR-PKG-447 (a, r, p here), as every format writer writes them.
                var declarations = new NamespaceDeclarations(["a", "r", "p"]);
                _ = declarations.Add("p", TransitionalP);
                _ = declarations.Add("a", TransitionalA);
                _ = declarations.Add("r", TransitionalR);
                writer.WriteStartElement("p", "sld", TransitionalP);
                declarations.WriteTo(writer);
                writer.WriteStartElement("p", "pic", TransitionalP);
                writer.WriteStartElement("a", "blip", TransitionalA);
                writer.WriteAttributeString("r", "embed", TransitionalR, "rId2");
                writer.WriteEndElement();
                writer.WriteEndElement();
                writer.WriteEndElement();
            });
        }

        string strict = Body(ConformanceClass.Strict, StrictP, StrictA, StrictR);
        string transitional = Body(ConformanceClass.Transitional, TransitionalP, TransitionalA, TransitionalR);

        Assert.AreEqual(
            $"<p:sld xmlns:a=\"{StrictA}\" xmlns:r=\"{StrictR}\" xmlns:p=\"{StrictP}\"><p:pic><a:blip r:embed=\"rId2\" /></p:pic></p:sld>",
            strict);
        Assert.AreEqual(
            $"<p:sld xmlns:a=\"{TransitionalA}\" xmlns:r=\"{TransitionalR}\" xmlns:p=\"{TransitionalP}\"><p:pic><a:blip r:embed=\"rId2\" /></p:pic></p:sld>",
            transitional);

        // Apart from the three URIs, the two outputs are the same text: prefixes, order and nesting did not change.
        Assert.AreEqual(
            transitional.Replace(TransitionalP, "P", StringComparison.Ordinal).Replace(TransitionalA, "A", StringComparison.Ordinal).Replace(TransitionalR, "R", StringComparison.Ordinal),
            strict.Replace(StrictP, "P", StringComparison.Ordinal).Replace(StrictA, "A", StringComparison.Ordinal).Replace(StrictR, "R", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Strict_ANamespaceThatIsNotInTheTableIsNeverChanged()
    {
        foreach (string uri in s_unchangedNamespaces)
        {
            string xml = Write(ConformanceClass.Strict, writer =>
            {
                writer.WriteStartElement("x", "item", uri);
                writer.WriteAttributeString("xmlns", "y", XmlnsNamespace, uri);
                writer.WriteAttributeString("y", "att", uri, "v");
                writer.WriteEndElement();
            });

            var root = XElement.Parse(xml);
            Assert.AreEqual(XName.Get("item", uri), root.Name, uri);
            Assert.AreEqual("v", (string?)root.Attribute(XName.Get("att", uri)), uri);
            Assert.AreEqual(uri, (string?)root.Attribute(XNamespace.Xmlns + "y"), uri);
        }
    }

    [TestMethod]
    public void Strict_AnElementWithoutANamespaceStaysWithout()
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("plain");
            writer.WriteAttributeString("name", "v");
            writer.WriteEndElement();
        });

        Assert.AreEqual("<plain name=\"v\" />", xml);
    }

    [TestMethod]
    public void Strict_TextAndAttributeValuesThatContainAUriAreNotRewritten()
    {
        // The uri of a:graphicData and similar values are mapped by the format writer that knows them (OoxmlNamespaces.ToStrict), not here.
        const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("a", "graphicData", TransitionalA);
            writer.WriteAttributeString("uri", Chart);
            writer.WriteString(Chart);
            writer.WriteStartElement("note");
            writer.WriteCData(TransitionalP);
            writer.WriteEndElement();
            writer.WriteComment(TransitionalR);
            writer.WriteEndElement();
        });

        var root = XElement.Parse(xml);
        Assert.AreEqual(Chart, (string?)root.Attribute("uri"));
        Assert.AreEqual(Chart, root.Nodes().OfType<XText>().First().Value);
        Assert.AreEqual(TransitionalP, root.Element("note")?.Value);
        Assert.AreEqual(TransitionalR, root.Nodes().OfType<XComment>().Single().Value);
        Assert.AreEqual(StrictA, root.Name.NamespaceName);
    }

    // ---- lookups and qualified names ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Strict_LookupPrefix_FindsATransitionalNamespaceThatWasWrittenAsStrict()
    {
        string?[] found = new string?[3];
        _ = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("p", "sld", TransitionalP);
            found[0] = writer.LookupPrefix(TransitionalP);
            found[1] = writer.LookupPrefix(StrictP);
            found[2] = writer.LookupPrefix(TransitionalA);
            writer.WriteEndElement();
        });

        Assert.AreEqual("p", found[0]);
        Assert.AreEqual("p", found[1]);
        Assert.IsNull(found[2]);
    }

    [TestMethod]
    public void Strict_WriteQualifiedName_UsesThePrefixOfTheStrictNamespace()
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("a", "ref", TransitionalA);
            writer.WriteStartAttribute("kind");
            writer.WriteQualifiedName("rect", TransitionalA);
            writer.WriteEndAttribute();
            writer.WriteEndElement();
        });

        var root = XElement.Parse(xml);
        Assert.AreEqual(XName.Get("ref", StrictA), root.Name);
        Assert.AreEqual("a:rect", (string?)root.Attribute("kind"));
        Assert.AreEqual("a", root.GetPrefixOfNamespace(StrictA));
    }

    // ---- a declaration written in pieces --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Strict_ADeclarationWrittenInPieces_IsMappedAsAWhole()
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("p", "sld", TransitionalP);
            writer.WriteStartAttribute("xmlns", "p", null);
            writer.WriteString("http://schemas.openxmlformats.org/");
            writer.WriteString("presentationml/");
            writer.WriteChars(['2', '0', '0', '6', '/', 'm', 'a', 'i', 'n'], 0, 9);
            writer.WriteEndAttribute();
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<p:sld xmlns:p=\"{StrictP}\" />", xml);
    }

    [TestMethod]
    public void Strict_ACharacterReferenceInADeclaration_StandsForItsCharacter()
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("p", "sld", TransitionalP);
            writer.WriteStartAttribute("xmlns", "p", null);
            writer.WriteString("http:");
            writer.WriteCharEntity('/');
            writer.WriteString("/schemas.openxmlformats.org/presentationml/2006/main");
            writer.WriteEndAttribute();
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<p:sld xmlns:p=\"{StrictP}\" />", xml);
    }

    [TestMethod]
    public void Strict_ADeclarationLongerThanAnyTableUri_IsWrittenAsItIs()
    {
        string longValue = TransitionalP + "/" + new string('x', 400);
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("q", "item", longValue);
            writer.WriteAttributeString("xmlns", "q", XmlnsNamespace, longValue);
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<q:item xmlns:q=\"{longValue}\" />", xml);
    }

    [TestMethod]
    public void Strict_ADeclarationThatIsPiecesOfALongValue_IsWrittenAsItIs()
    {
        // The pieces together are longer than any table URI, so the first pieces that were held back are written unchanged.
        string[] pieces = [TransitionalP[..30], TransitionalP[30..], "/extra", new string('y', 200)];
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("item");
            writer.WriteStartAttribute("xmlns", "q", null);
            foreach (string piece in pieces)
            {
                writer.WriteString(piece);
            }

            writer.WriteEndAttribute();
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<item xmlns:q=\"{string.Concat(pieces)}\" />", xml);
    }

    [TestMethod]
    public void Strict_ADeclarationThatIsExactlyATableUriInTwoPieces_IsMapped()
    {
        // Held back up to the length of the longest table URI: a table URI split anywhere is still found.
        for (int split = 0; split <= TransitionalA.Length; split++)
        {
            string xml = Write(ConformanceClass.Strict, writer =>
            {
                writer.WriteStartElement("item");
                writer.WriteStartAttribute("xmlns", "q", null);
                writer.WriteString(TransitionalA[..split]);
                writer.WriteString(TransitionalA[split..]);
                writer.WriteEndAttribute();
                writer.WriteEndElement();
            });

            Assert.AreEqual($"<item xmlns:q=\"{StrictA}\" />", xml, $"split at {split}");
        }
    }
    [TestMethod]
    public void Strict_ARawDeclarationValue_IsWrittenAsItIs()
    {
        // Raw text is the caller's own escaping; the wrapper does not look into it.
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("item");
            writer.WriteStartAttribute("xmlns", "p", null);
            writer.WriteRaw(TransitionalP);
            writer.WriteEndAttribute();
            writer.WriteEndElement();
        });

        Assert.AreEqual($"<item xmlns:p=\"{TransitionalP}\" />", xml);
    }
    [TestMethod]
    public void Strict_AnEmptyDeclarationValue_StaysEmpty()
    {
        string xml = Write(ConformanceClass.Strict, writer =>
        {
            writer.WriteStartElement("item");
            writer.WriteAttributeString("xmlns", string.Empty);
            writer.WriteEndElement();
        });

        var root = XElement.Parse(xml);
        Assert.AreEqual(XName.Get("item"), root.Name);
    }

    // ---- content that comes from a reader --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Strict_WriteNode_OfStrictInput_ReadThroughTheNormalizingReader_GivesTheSameStrictDocument()
    {
        string source =
            $"<p:sld xmlns:a=\"{StrictA}\" xmlns:r=\"{StrictR}\" xmlns:p=\"{StrictP}\">" +
            "<p:pic><a:blip r:embed=\"rId2\" /><a:alpha val=\"50%\" /></p:pic>" +
            $"<p:ext xmlns:x=\"{StrictA}\"><x:t>text</x:t></p:ext>" +
            "</p:sld>";

        Assert.AreEqual(source, Copy(source, ConformanceClass.Strict));
    }

    [TestMethod]
    public void Strict_WriteNode_OfTransitionalInput_MapsEveryDeclarationAndName()
    {
        string source =
            $"<p:sld xmlns:a=\"{TransitionalA}\" xmlns:r=\"{TransitionalR}\" xmlns:p=\"{TransitionalP}\">" +
            "<p:pic><a:blip r:embed=\"rId2\" /></p:pic>" +
            $"<p:ext xmlns:x=\"{TransitionalA}\"><x:t>text</x:t></p:ext>" +
            "</p:sld>";
        string expected = source
            .Replace(TransitionalP, StrictP, StringComparison.Ordinal)
            .Replace(TransitionalA, StrictA, StringComparison.Ordinal)
            .Replace(TransitionalR, StrictR, StringComparison.Ordinal);

        Assert.AreEqual(expected, Copy(source, ConformanceClass.Strict));
        Assert.AreEqual(source, Copy(source, ConformanceClass.Transitional));
    }

    [TestMethod]
    public void Strict_WriteNode_OfStrictInput_ToTransitional_GivesTheTransitionalDocumentThroughTheReader()
    {
        string strictSource = $"<p:sld xmlns:p=\"{StrictP}\" xmlns:a=\"{StrictA}\"><a:t xmlns:r=\"{StrictR}\" r:id=\"rId1\" /></p:sld>";
        string expected = strictSource
            .Replace(StrictP, TransitionalP, StringComparison.Ordinal)
            .Replace(StrictA, TransitionalA, StringComparison.Ordinal)
            .Replace(StrictR, TransitionalR, StringComparison.Ordinal);

        Assert.AreEqual(expected, Copy(strictSource, ConformanceClass.Transitional));
    }

    // ---- the wrapped writer ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Dispose_DisposesTheWrappedWriterAndFinishesTheDocument()
    {
        using var output = new MemoryStream();
        XmlWriter inner = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false));
        var writer = new NamespaceMappingWriter(inner, ConformanceClass.Strict);
        writer.WriteStartElement("x", "item", TransitionalP);
        Assert.AreEqual(WriteState.Element, writer.WriteState);

        writer.Dispose();

        Assert.AreEqual(WriteState.Closed, inner.WriteState);
        Assert.AreEqual($"<x:item xmlns:x=\"{StrictP}\" />", Encoding.UTF8.GetString(output.ToArray()));
    }

    [TestMethod]
    public void Flush_WritesTheStartTagAndTheWrappedSettingsAreVisible()
    {
        using var output = new MemoryStream();
        using XmlWriter inner = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false));
        using var writer = new NamespaceMappingWriter(inner, ConformanceClass.Strict);

        writer.WriteStartElement("x", "item", TransitionalP);
        writer.Flush();

        Assert.IsNotNull(writer.Settings);
        Assert.IsTrue(writer.Settings.OmitXmlDeclaration);
        Assert.IsFalse(writer.Settings.Indent);
        Assert.IsGreaterThan(0, output.Length);
    }

    [TestMethod]
    public void Strict_OutputIsTheSameInEveryCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            string[] results = new string[3];
            string[] cultures = ["en-US", "tr-TR", "de-DE"];
            for (int i = 0; i < cultures.Length; i++)
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultures[i]);
                results[i] = Write(ConformanceClass.Strict, writer =>
                {
                    writer.WriteStartElement("I", "Item", TransitionalA);
                    writer.WriteAttributeString("I", "Att", TransitionalR, "v");
                    writer.WriteEndElement();
                });
            }

            Assert.AreEqual(results[0], results[1]);
            Assert.AreEqual(results[0], results[2]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ---- relationship types ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RelationshipsWriter_Strict_MapsTheTypesOfTheOfficeDocumentVocabulary()
    {
        var source = PartName.Parse("/ppt/presentation.xml");
        var relationships = new RelationshipCollection(source);
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", "slides/slide1.xml", id: "rId1");
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme", "theme/theme1.xml", id: "rId2");
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.com/a", TargetMode.External, "rId3");
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties", "../docProps/app.xml", id: "rId4");
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties", "../docProps/custom.xml", id: "rId5");
        _ = relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail", "../docProps/thumbnail.jpeg", id: "rId6");
        _ = relationships.Add("http://schemas.microsoft.com/office/2011/relationships/webextension", "../webextensions/webextension1.xml", id: "rId7");

        string xml = WriteRelationships(relationships, ConformanceClass.Strict);

        var root = XElement.Parse(xml);
        XNamespace ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        Assert.AreEqual(ns + "Relationships", root.Name);
        string[] types = [.. root.Elements(ns + "Relationship").Select(static e => (string)e.Attribute("Type")!)];
        CollectionAssert.AreEqual(s_strictTypes, types);


        // Identifiers, targets and the target mode are written as they are; the relationships part itself stays in the OPC namespace.
        Assert.AreEqual("slides/slide1.xml", (string?)root.Elements(ns + "Relationship").First().Attribute("Target"));
        Assert.AreEqual("External", (string?)root.Elements(ns + "Relationship").ElementAt(2).Attribute("TargetMode"));
        Assert.AreEqual("rId7", (string?)root.Elements(ns + "Relationship").Last().Attribute("Id"));
    }

    [TestMethod]
    public void RelationshipsWriter_Transitional_WritesTheTypesAsTheCollectionHoldsThem()
    {
        var relationships = new RelationshipCollection(PartName.Parse("/ppt/presentation.xml"));
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide", "slides/slide1.xml", id: "rId1");
        _ = relationships.Add("http://purl.oclc.org/ooxml/officeDocument/relationships/theme", "theme/theme1.xml", id: "rId2");

        string transitional = WriteRelationships(relationships, ConformanceClass.Transitional);
        string plain;
        using (var output = new MemoryStream())
        {
            Assert.IsTrue(RelationshipsWriter.Write(relationships, output));
            plain = Encoding.UTF8.GetString(output.ToArray());
        }

        Assert.AreEqual(plain, transitional);
        Assert.IsTrue(transitional.Contains("Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/theme\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RelationshipsWriter_Strict_OfAnEmptyCollection_WritesNothing_AndAnUndefinedClassIsRejected()
    {
        using var output = new MemoryStream();

        Assert.IsFalse(RelationshipsWriter.Write(new RelationshipCollection(), output, ConformanceClass.Strict));
        Assert.AreEqual(0, output.Length);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RelationshipsWriter.Write(new RelationshipCollection(), output, (ConformanceClass)5));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipsWriter.Write(null!, output, ConformanceClass.Strict));
        Assert.ThrowsExactly<ArgumentNullException>(() => RelationshipsWriter.Write(new RelationshipCollection(), null!, ConformanceClass.Strict));
    }

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------------

    private static string Write(ConformanceClass conformance, Action<NamespaceMappingWriter> body)
    {
        using var output = new MemoryStream();
        using (XmlWriter inner = SafeXml.CreateWriter(output, new SafeXmlWriterOptions(WriteDeclaration: false)))
        using (var writer = new NamespaceMappingWriter(inner, conformance))
        {
            body(writer);
        }

        return Encoding.UTF8.GetString(output.ToArray());
    }

    // Reads a document through the normalizing reader (everything Transitional) and writes it back through the mapping writer.
    private static string Copy(string source, ConformanceClass conformance)
    {
        using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(source)));
        return Write(conformance, writer => writer.WriteNode(reader, defattr: true));
    }

    private static string WriteRelationships(RelationshipCollection relationships, ConformanceClass conformance)
    {
        using var output = new MemoryStream();
        Assert.IsTrue(RelationshipsWriter.Write(relationships, output, conformance));
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static string Format(Ratio value, OoxmlValueSyntax syntax)
    {
        Span<char> buffer = stackalloc char[32];
        Assert.IsTrue(OoxmlValues.TryFormatPercentage(value, PercentageType.Percentage, syntax, buffer, out int written, out bool clamped));
        Assert.IsFalse(clamped);
        return buffer[..written].ToString();
    }
}
