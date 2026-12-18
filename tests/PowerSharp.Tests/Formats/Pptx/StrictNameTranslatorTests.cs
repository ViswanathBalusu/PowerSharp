// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the Strict to Transitional translation of names (<see cref="StrictNameTranslator"/>, T21.06.01): every namespace of the table of
/// spec 06 section 6.9 for elements and attributes, and every relationship type of spec 21 section 5.2. The expected URIs are typed out in full
/// from the spec tables, not built from the constants of the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-025")]
[Requirement("SR-PPTX-004")]
public sealed class StrictNameTranslatorTests
{
    // The rows of spec 06 section 6.9 that are namespaces: Strict, then Transitional.
    private static readonly (string Strict, string Transitional)[] s_namespaces =
    [
        ("http://purl.oclc.org/ooxml/presentationml/main", "http://schemas.openxmlformats.org/presentationml/2006/main"),
        ("http://purl.oclc.org/ooxml/drawingml/main", "http://schemas.openxmlformats.org/drawingml/2006/main"),
        ("http://purl.oclc.org/ooxml/drawingml/chart", "http://schemas.openxmlformats.org/drawingml/2006/chart"),
        ("http://purl.oclc.org/ooxml/drawingml/chartDrawing", "http://schemas.openxmlformats.org/drawingml/2006/chartDrawing"),
        ("http://purl.oclc.org/ooxml/drawingml/diagram", "http://schemas.openxmlformats.org/drawingml/2006/diagram"),
        ("http://purl.oclc.org/ooxml/drawingml/picture", "http://schemas.openxmlformats.org/drawingml/2006/picture"),
        ("http://purl.oclc.org/ooxml/drawingml/lockedCanvas", "http://schemas.openxmlformats.org/drawingml/2006/lockedCanvas"),
        ("http://purl.oclc.org/ooxml/officeDocument/relationships", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"),
        ("http://purl.oclc.org/ooxml/officeDocument/math", "http://schemas.openxmlformats.org/officeDocument/2006/math"),
        ("http://purl.oclc.org/ooxml/officeDocument/extendedProperties", "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"),
        ("http://purl.oclc.org/ooxml/officeDocument/customProperties", "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties"),
        ("http://purl.oclc.org/ooxml/officeDocument/docPropsVTypes", "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes"),
        ("http://purl.oclc.org/ooxml/officeDocument/customXml", "http://schemas.openxmlformats.org/officeDocument/2006/customXml"),
        ("http://purl.oclc.org/ooxml/officeDocument/sharedTypes", "http://schemas.openxmlformats.org/officeDocument/2006/sharedTypes"),
        ("http://purl.oclc.org/ooxml/spreadsheetml/main", "http://schemas.openxmlformats.org/spreadsheetml/2006/main"),
    ];

    // Namespaces that are the same in both classes or that belong to extensions (spec 06 section 6.9, last paragraph).
    private static readonly string[] s_unchangedNamespaces =
    [
        "",
        "http://schemas.openxmlformats.org/package/2006/content-types",
        "http://schemas.openxmlformats.org/package/2006/relationships",
        "http://schemas.openxmlformats.org/package/2006/metadata/core-properties",
        "http://schemas.openxmlformats.org/package/2006/digital-signature",
        "http://schemas.openxmlformats.org/markup-compatibility/2006",
        "http://www.w3.org/XML/1998/namespace",
        "http://schemas.microsoft.com/office/powerpoint/2010/main",
        "http://schemas.microsoft.com/office/drawing/2010/main",
        "urn:schemas-microsoft-com:vml",
        "http://purl.oclc.org/ooxml/wordprocessingml/main",
        "http://purl.oclc.org/ooxml/",
        "HTTP://PURL.OCLC.ORG/OOXML/PRESENTATIONML/MAIN",
        "http://purl.oclc.org/ooxml/presentationml/main/",
    ];

    // The relationship types written "odr:x" in spec 21 section 5.2, as the names after the prefix, with the Strict and Transitional spelling of the name.
    private static readonly (string StrictName, string TransitionalName)[] s_officeDocumentTypes =
    [
        ("officeDocument", "officeDocument"),
        ("slide", "slide"),
        ("slideLayout", "slideLayout"),
        ("slideMaster", "slideMaster"),
        ("notesSlide", "notesSlide"),
        ("notesMaster", "notesMaster"),
        ("handoutMaster", "handoutMaster"),
        ("theme", "theme"),
        ("themeOverride", "themeOverride"),
        ("presProps", "presProps"),
        ("viewProps", "viewProps"),
        ("tableStyles", "tableStyles"),
        ("commentAuthors", "commentAuthors"),
        ("comments", "comments"),
        ("tags", "tags"),
        ("customXml", "customXml"),
        ("customXmlProps", "customXmlProps"),
        ("extendedProperties", "extended-properties"),
        ("customProperties", "custom-properties"),
        ("image", "image"),
        ("audio", "audio"),
        ("video", "video"),
        ("oleObject", "oleObject"),
        ("package", "package"),
        ("font", "font"),
        ("control", "control"),
        ("vmlDrawing", "vmlDrawing"),
        ("printerSettings", "printerSettings"),
        ("slideUpdateInfo", "slideUpdateInfo"),

        // The types that chapters 16 and 18 add to the table, and the ones that slides use for links and layouts.
        ("chart", "chart"),
        ("chartUserShapes", "chartUserShapes"),
        ("diagramData", "diagramData"),
        ("diagramLayout", "diagramLayout"),
        ("diagramQuickStyle", "diagramQuickStyle"),
        ("diagramColors", "diagramColors"),
        ("hyperlink", "hyperlink"),
        ("footer", "footer"),
    ];

    // Relationship types that are the same in both classes: the OPC (pkr:) and Microsoft (msr:), from the legend and rows of section 5.2.
    private static readonly string[] s_unchangedRelationshipTypes =
    [
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties",
        "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail",
        "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin",
        "http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature",
        "http://schemas.microsoft.com/office/2018/10/relationships/authors",
        "http://schemas.microsoft.com/office/2018/10/relationships/comments",
        "http://schemas.microsoft.com/office/2007/relationships/media",
        "http://schemas.microsoft.com/office/2006/relationships/vbaProject",
        "http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary",
        "http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels",
    ];

    private const string TransitionalPrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string StrictPrefix = "http://purl.oclc.org/ooxml/officeDocument/relationships/";

    [TestMethod]
    public void The_namespace_table_has_the_fifteen_rows_of_the_spec()
    {
        // A row added to the table of chapter 06 must be added to this test, so that the new namespace is checked too.
        Assert.AreEqual(s_namespaces.Length, OoxmlNamespaces.Table.Length);
    }

    [TestMethod]
    public void Every_strict_namespace_translates_to_its_transitional_counterpart()
    {
        foreach ((string strict, string transitional) in s_namespaces)
        {
            Assert.IsTrue(StrictNameTranslator.IsStrictNamespace(strict), strict);
            Assert.IsFalse(StrictNameTranslator.IsStrictNamespace(transitional), transitional);
            Assert.AreEqual(transitional, StrictNameTranslator.TranslateNamespace(strict), strict);
            Assert.AreEqual(transitional, StrictNameTranslator.TranslateNamespace(transitional), transitional);
        }
    }

    [TestMethod]
    public void Elements_of_every_strict_namespace_translate_and_keep_their_local_name()
    {
        foreach ((string strict, string transitional) in s_namespaces)
        {
            (string namespaceUri, string localName) = StrictNameTranslator.TranslateElement(strict, "sld");

            Assert.AreEqual(transitional, namespaceUri, strict);
            Assert.AreEqual("sld", localName, strict);
        }
    }

    [TestMethod]
    public void Attributes_in_every_strict_namespace_translate_and_keep_their_local_name()
    {
        foreach ((string strict, string transitional) in s_namespaces)
        {
            (string namespaceUri, string localName) = StrictNameTranslator.TranslateAttribute(strict, "embed");

            Assert.AreEqual(transitional, namespaceUri, strict);
            Assert.AreEqual("embed", localName, strict);
        }
    }

    [TestMethod]
    public void The_relationship_attribute_namespace_translates_as_r_id_needs()
    {
        (string namespaceUri, string localName) = StrictNameTranslator.TranslateAttribute("http://purl.oclc.org/ooxml/officeDocument/relationships", "id");

        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships", namespaceUri);
        Assert.AreEqual("id", localName);
    }

    [TestMethod]
    public void An_attribute_without_a_namespace_passes_unchanged()
    {
        const string LocalName = "type";
        (string namespaceUri, string name) = StrictNameTranslator.TranslateAttribute(string.Empty, LocalName);

        Assert.AreEqual(string.Empty, namespaceUri);
        Assert.AreSame(LocalName, name);
    }

    [TestMethod]
    public void Namespaces_of_both_classes_and_extensions_pass_unchanged_as_the_same_instance()
    {
        foreach (string namespaceUri in s_unchangedNamespaces)
        {
            string copy = new(namespaceUri.AsSpan());

            Assert.IsFalse(StrictNameTranslator.IsStrictNamespace(copy), namespaceUri);
            Assert.AreSame(copy, StrictNameTranslator.TranslateNamespace(copy), namespaceUri);
            Assert.AreSame(copy, StrictNameTranslator.TranslateElement(copy, "x").NamespaceUri, namespaceUri);
            Assert.AreSame(copy, StrictNameTranslator.TranslateAttribute(copy, "x").NamespaceUri, namespaceUri);
        }
    }

    [TestMethod]
    public void An_element_without_a_namespace_passes_unchanged()
    {
        (string namespaceUri, string localName) = StrictNameTranslator.TranslateElement(string.Empty, "extLst");

        Assert.AreEqual(string.Empty, namespaceUri);
        Assert.AreEqual("extLst", localName);
    }

    [TestMethod]
    public void A_translated_namespace_is_the_instance_that_the_mappers_compare_by_reference()
    {
        string strictPresentationMl = new("http://purl.oclc.org/ooxml/presentationml/main".AsSpan());
        string strictDrawingMl = new("http://purl.oclc.org/ooxml/drawingml/main".AsSpan());
        string strictRelationships = new("http://purl.oclc.org/ooxml/officeDocument/relationships".AsSpan());

        Assert.AreSame(PptxNames.PresentationMl, StrictNameTranslator.TranslateNamespace(strictPresentationMl));
        Assert.AreSame(PptxNames.DrawingMl, StrictNameTranslator.TranslateElement(strictDrawingMl, "p").NamespaceUri);
        Assert.AreSame(PptxNames.Relationships, StrictNameTranslator.TranslateAttribute(strictRelationships, "id").NamespaceUri);

        var table = new PptxNameTable();
        Assert.IsTrue(table.IsAtomized(StrictNameTranslator.TranslateNamespace(strictPresentationMl)));
    }

    [TestMethod]
    public void Every_odr_relationship_type_of_the_part_table_translates_to_its_transitional_type()
    {
        foreach ((string strictName, string transitionalName) in s_officeDocumentTypes)
        {
            string strict = StrictPrefix + strictName;
            string transitional = TransitionalPrefix + transitionalName;

            Assert.IsTrue(StrictNameTranslator.IsStrictRelationshipType(strict), strictName);
            Assert.AreEqual(transitional, StrictNameTranslator.TranslateRelationshipType(strict), strictName);
            Assert.IsTrue(StrictNameTranslator.TryTranslateRelationshipType(strict, out string translated), strictName);
            Assert.AreEqual(transitional, translated, strictName);
        }
    }

    [TestMethod]
    public void Transitional_odr_relationship_types_pass_unchanged_as_the_same_instance()
    {
        foreach ((string _, string transitionalName) in s_officeDocumentTypes)
        {
            string transitional = new((TransitionalPrefix + transitionalName).AsSpan());

            Assert.IsFalse(StrictNameTranslator.IsStrictRelationshipType(transitional), transitionalName);
            Assert.AreSame(transitional, StrictNameTranslator.TranslateRelationshipType(transitional), transitionalName);
            Assert.IsFalse(StrictNameTranslator.TryTranslateRelationshipType(transitional, out string translated), transitionalName);
            Assert.AreSame(transitional, translated, transitionalName);
        }
    }

    [TestMethod]
    public void The_extended_and_custom_properties_types_change_their_spelling()
    {
        Assert.AreEqual(
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties",
            StrictNameTranslator.TranslateRelationshipType("http://purl.oclc.org/ooxml/officeDocument/relationships/extendedProperties"));
        Assert.AreEqual(
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties",
            StrictNameTranslator.TranslateRelationshipType("http://purl.oclc.org/ooxml/officeDocument/relationships/customProperties"));
    }

    [TestMethod]
    public void Opc_and_microsoft_relationship_types_pass_unchanged_as_the_same_instance()
    {
        foreach (string type in s_unchangedRelationshipTypes)
        {
            string copy = new(type.AsSpan());

            Assert.IsFalse(StrictNameTranslator.IsStrictRelationshipType(copy), type);
            Assert.AreSame(copy, StrictNameTranslator.TranslateRelationshipType(copy), type);
            Assert.IsFalse(StrictNameTranslator.TryTranslateRelationshipType(copy, out string translated), type);
            Assert.AreSame(copy, translated, type);
        }
    }

    [TestMethod]
    public void A_strict_type_of_a_name_that_the_part_table_does_not_list_is_translated_by_its_prefix()
    {
        // Types that the table does not fix are preserved as read, in the Transitional form (spec 06 section 6.9, last row).
        Assert.AreEqual(
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/someFutureType",
            StrictNameTranslator.TranslateRelationshipType("http://purl.oclc.org/ooxml/officeDocument/relationships/someFutureType"));
    }

    [TestMethod]
    public void Relationship_types_are_compared_case_sensitively()
    {
        string upper = "HTTP://PURL.OCLC.ORG/OOXML/OFFICEDOCUMENT/RELATIONSHIPS/SLIDE";
        string wrongName = "http://purl.oclc.org/ooxml/officeDocument/relationships/Slide";

        Assert.AreSame(upper, StrictNameTranslator.TranslateRelationshipType(upper));

        // The prefix matches, so the type is a Strict type with an unknown name; the name keeps its case.
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/Slide", StrictNameTranslator.TranslateRelationshipType(wrongName));
    }

    [TestMethod]
    public void A_type_that_is_only_the_strict_prefix_or_empty_passes_unchanged()
    {
        string prefixOnly = new(StrictPrefix.AsSpan());
        string empty = new([]);

        Assert.AreSame(prefixOnly, StrictNameTranslator.TranslateRelationshipType(prefixOnly));
        Assert.AreSame(empty, StrictNameTranslator.TranslateRelationshipType(empty));
        Assert.IsFalse(StrictNameTranslator.IsStrictRelationshipType(prefixOnly));
        Assert.IsFalse(StrictNameTranslator.IsStrictRelationshipType(empty));
        Assert.IsFalse(StrictNameTranslator.IsStrictRelationshipType(null));
    }

    [TestMethod]
    public void A_translated_type_of_a_part_table_row_is_the_instance_of_the_table()
    {
        string strictSlide = new((StrictPrefix + "slide").AsSpan());
        string strictExtended = new((StrictPrefix + "extendedProperties").AsSpan());

        Assert.AreSame(PptxPartTable.Get(PartKind.Slide).RelationshipTypes[0], StrictNameTranslator.TranslateRelationshipType(strictSlide));
        Assert.AreSame(PptxPartTable.Get(PartKind.ExtendedProperties).RelationshipTypes[0], StrictNameTranslator.TranslateRelationshipType(strictExtended));
    }

    [TestMethod]
    public void Every_relationship_type_of_the_part_table_round_trips_through_its_strict_form()
    {
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            for (int i = 0; i < row.RelationshipTypes.Length; i++)
            {
                string transitional = row.RelationshipTypes[i];
                string strict = transitional.StartsWith(TransitionalPrefix, StringComparison.Ordinal)
                    ? StrictPrefix + StrictSpellingOf(transitional[TransitionalPrefix.Length..])
                    : transitional;

                Assert.AreEqual(transitional, StrictNameTranslator.TranslateRelationshipType(strict), row.DisplayName);
            }
        }
    }

    [TestMethod]
    public void Translation_agrees_with_the_namespace_normalizing_reader()
    {
        const string StrictPresentationMl = "http://purl.oclc.org/ooxml/presentationml/main";
        const string StrictDrawingMl = "http://purl.oclc.org/ooxml/drawingml/main";
        const string StrictRelationships = "http://purl.oclc.org/ooxml/officeDocument/relationships";
        const string StrictXml =
            $"<p:sld xmlns:p=\"{StrictPresentationMl}\" xmlns:r=\"{StrictRelationships}\" xmlns:a=\"{StrictDrawingMl}\">" +
            "<a:blip r:embed=\"rId2\" plain=\"2\"/></p:sld>";

        using var reader = new NamespaceNormalizingReader(XmlReader.Create(new StringReader(StrictXml)));
        reader.MoveToContent();
        Assert.AreEqual("sld", reader.LocalName);
        Assert.AreEqual(StrictNameTranslator.TranslateElement(StrictPresentationMl, "sld").NamespaceUri, reader.NamespaceURI);

        reader.Read();
        Assert.AreEqual("blip", reader.LocalName);
        Assert.AreEqual(StrictNameTranslator.TranslateElement(StrictDrawingMl, "blip").NamespaceUri, reader.NamespaceURI);

        Assert.IsTrue(reader.MoveToAttribute("embed", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"));
        Assert.AreEqual(StrictNameTranslator.TranslateAttribute(StrictRelationships, "embed").NamespaceUri, reader.NamespaceURI);

        Assert.IsTrue(reader.MoveToAttribute("plain"));
        Assert.AreEqual(StrictNameTranslator.TranslateAttribute(string.Empty, "plain").NamespaceUri, reader.NamespaceURI);
    }
    [TestMethod]
    public void A_null_argument_is_refused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TranslateNamespace(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TranslateElement(null!, "sld"));
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TranslateElement(string.Empty, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TranslateAttribute(null!, "id"));
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TranslateAttribute(string.Empty, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TranslateRelationshipType(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => StrictNameTranslator.TryTranslateRelationshipType(null!, out _));
        Assert.IsFalse(StrictNameTranslator.IsStrictNamespace(null));
    }

    private static string StrictSpellingOf(string transitionalName)
    {
        return transitionalName switch
        {
            "extended-properties" => "extendedProperties",
            "custom-properties" => "customProperties",
            _ => transitionalName,
        };
    }
}
