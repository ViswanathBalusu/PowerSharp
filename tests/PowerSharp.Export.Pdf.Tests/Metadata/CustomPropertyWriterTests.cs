// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the custom document properties (T27.14.03, FR-PDF-278, FR-PDF-299): the additional information keys, the properties of the
/// PowerSharp custom-properties schema, the extension schema declarations, and the form of the declarations that the veraPDF rules of ISO
/// 19005 check, which the tests verify by reading the packet with <see cref="XDocument"/> (a veraPDF run needs the conformance corpus
/// of S27.15).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CustomPropertyWriterTests
{
    private const string SchemaNamespace = "http://schemas.powersharp.dev/2026/pdf/custom-properties/";

    private static readonly DateTimeOffset s_date = new(2026, 2, 3, 4, 5, 6, new TimeSpan(5, 30, 0));

    private static PdfCustomProperty[] Sample()
    {
        return
        [
            PdfCustomProperty.FromText("Department", "Sales (EMEA)"),
            PdfCustomProperty.FromInteger("Revision", 42),
            PdfCustomProperty.FromReal("Budget", 12.50m),
            PdfCustomProperty.FromBoolean("Approved", true),
            PdfCustomProperty.FromDate("Reviewed", s_date),
        ];
    }

    // Values -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Factories_WriteTheInvariantTextOfEachType()
    {
        Assert.AreEqual("Integer|-9223372036854775808", Describe(PdfCustomProperty.FromInteger("n", long.MinValue)));
        Assert.AreEqual("Integer|18446744073709551615", Describe(PdfCustomProperty.FromInteger("n", ulong.MaxValue)));
        Assert.AreEqual("Real|12.50", Describe(PdfCustomProperty.FromReal("n", 12.50m)));
        Assert.AreEqual("Real|0.1", Describe(PdfCustomProperty.FromReal("n", 0.1)));
        Assert.AreEqual("Real|-1000000000000000000000", Describe(PdfCustomProperty.FromReal("n", -1e21)));
        Assert.AreEqual("Boolean|True", Describe(PdfCustomProperty.FromBoolean("n", true)));
        Assert.AreEqual("Boolean|False", Describe(PdfCustomProperty.FromBoolean("n", false)));
        Assert.AreEqual("Date|2026-02-03T04:05:06+05:30", Describe(PdfCustomProperty.FromDate("n", s_date)));
        Assert.AreEqual("Text|a b", Describe(PdfCustomProperty.FromText("n", "a b")));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Factories_AreCultureIndependent()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // The test host runs in globalization-invariant mode, so the culture is built from the invariant one with German separators.
            var german = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            german.NumberFormat.NumberDecimalSeparator = ",";
            german.NumberFormat.NumberGroupSeparator = ".";
            german.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = german;

            Assert.AreEqual("Real|12.50", Describe(PdfCustomProperty.FromReal("n", 12.50m)));
            Assert.AreEqual("Integer|-1234567", Describe(PdfCustomProperty.FromInteger("n", -1234567)));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void FromReal_WithANumberThatIsNotFiniteOrTooLarge_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfCustomProperty.FromReal("n", double.NaN));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfCustomProperty.FromReal("n", double.PositiveInfinity));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfCustomProperty.FromReal("n", 1e300));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfCustomProperty.FromText(string.Empty, "x"));
    }

    private static string Describe(PdfCustomProperty property)
    {
        return property.Kind + "|" + property.Value;
    }

    // XMP names ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-278")]
    [DataRow("Budget", "Budget")]
    [DataRow("a_b-c.d9", "a_b-c.d9")]
    [DataRow("My Prop", "My_x0020_Prop")]
    [DataRow("1st", "_x0031_st")]
    [DataRow("-a", "_x002D_a")]
    [DataRow(".a", "_x002E_a")]
    [DataRow("_a", "_a")]
    [DataRow("xmlData", "_x0078_mlData")]
    [DataRow("XML", "_x0058_ML")]
    [DataRow("xmpData", "xmpData")]
    [DataRow("caf\u00E9", "caf_x00E9_")]
    [DataRow("a\uD83D\uDE00", "a_xD83D__xDE00_")]
    [DataRow("_x0020_", "_x005F_x0020_")]
    [DataRow("_x00zz_", "_x00zz_")]
    [DataRow("a:b", "a_x003A_b")]
    public void EncodeName_SpellsEveryCharacterThatAnXmlNameDoesNotAllow(string name, string expected)
    {
        Assert.AreEqual(expected, CustomPropertyWriter.EncodeName(name));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void EncodeName_GivesValidXmlNamesAndNeverTheSameNameForTwoProperties()
    {
        string[] names =
        [
            "a b", "a_x0020_b", "a_b", "_x005F_x0020_", "_x0020_", " ", "xml", "_x0078_ml", "1", "_x0031_", "caf\u00E9", "caf_x00E9_", "\uD83D\uDE00", "x", "X",
        ];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (string name in names)
        {
            string encoded = CustomPropertyWriter.EncodeName(name);

            Assert.AreEqual(encoded, XmlConvert.VerifyNCName(encoded), name);
            Assert.IsFalse(encoded.StartsWith("xml", StringComparison.OrdinalIgnoreCase), name);
            Assert.IsTrue(seen.Add(encoded), "Two names give " + encoded);
        }
    }

    // Build -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Build_ForPdf1_GivesInformationKeysInDocumentOrder()
    {
        CustomPropertyOutput output = CustomPropertyWriter.Build(Sample(), writeInformation: true, declareExtensionSchema: false);

        Assert.AreEqual(
            "Department=Sales (EMEA)|Revision=42|Budget=12.50|Approved=True|Reviewed=2026-02-03T04:05:06+05:30",
            string.Join("|", output.InformationEntries.Select(static e => e.Key + "=" + e.Value)));
        Assert.AreEqual("Department|Revision|Budget|Approved|Reviewed", string.Join("|", output.XmpProperties.Select(static p => p.Name)));
        Assert.IsTrue(output.XmpProperties.All(static p => p.NamespaceUri == SchemaNamespace && p.Prefix == "powersharp"));
        Assert.IsEmpty(output.ExtensionSchemas);
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Build_WithoutInformation_GivesNoInformationKeys()
    {
        CustomPropertyOutput output = CustomPropertyWriter.Build(Sample(), writeInformation: false, declareExtensionSchema: false);

        Assert.IsEmpty(output.InformationEntries);
        Assert.HasCount(5, output.XmpProperties);
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    [Requirement("FR-PDF-299")]
    public void Build_ForPdfA_DeclaresEveryPropertyWithTheValueTypeOfItsKind()
    {
        CustomPropertyOutput output = CustomPropertyWriter.Build(Sample(), writeInformation: true, declareExtensionSchema: true);

        XmpExtensionSchema schema = output.ExtensionSchemas.Single();
        Assert.AreEqual(SchemaNamespace, schema.NamespaceUri);
        Assert.AreEqual("powersharp", schema.Prefix);
        Assert.AreEqual(
            "Department:Text|Revision:Integer|Budget:Real|Approved:Boolean|Reviewed:Date",
            string.Join("|", schema.Properties.Select(static p => p.Name + ":" + p.ValueType)));
        Assert.IsTrue(schema.Properties.All(static p => p.Category == "external"));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Build_OmitsInformationKeysThatCannotOrShouldNotBeWritten()
    {
        PdfCustomProperty[] properties =
        [
            PdfCustomProperty.FromText("Title", "taken by the standard key"),
            PdfCustomProperty.FromText("Trapped", "False"),
            PdfCustomProperty.FromText("Empty", string.Empty),
            PdfCustomProperty.FromText(new string('n', 128), "name too long for a PDF name"),
            PdfCustomProperty.FromText("bad\uD800", "unpaired surrogate in the name"),
            PdfCustomProperty.FromText("Kept", "yes"),
            PdfCustomProperty.FromText("Kept", "a second one with the same name loses"),
        ];

        CustomPropertyOutput output = CustomPropertyWriter.Build(properties, writeInformation: true, declareExtensionSchema: false);

        Assert.AreEqual("Kept=yes", string.Join("|", output.InformationEntries.Select(static e => e.Key + "=" + e.Value)));
        Assert.HasCount(6, output.XmpProperties, "Every property but the repeated name is still written to XMP.");
        Assert.AreEqual("yes", output.XmpProperties[^1].Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Build_WithNoProperties_GivesNothing()
    {
        CustomPropertyOutput output = CustomPropertyWriter.Build([], writeInformation: true, declareExtensionSchema: true);

        Assert.IsEmpty(output.InformationEntries);
        Assert.IsEmpty(output.XmpProperties);
        Assert.IsEmpty(output.ExtensionSchemas);
    }

    [TestMethod]
    [Requirement("FR-PDF-299")]
    public void DeclareTextSchemas_GroupsThePropertiesByNamespaceInOrderOfFirstUse()
    {
        XmpProperty[] properties =
        [
            new XmpProperty("urn:b", "bb", "one", "1"),
            new XmpProperty("urn:a", "aa", "two", "2"),
            new XmpProperty("urn:b", "bb", "three", "3"),
        ];

        IReadOnlyList<XmpExtensionSchema> schemas = CustomPropertyWriter.DeclareTextSchemas(properties);

        Assert.AreEqual("urn:b|urn:a", string.Join("|", schemas.Select(static s => s.NamespaceUri)));
        Assert.AreEqual("bb|aa", string.Join("|", schemas.Select(static s => s.Prefix)));
        Assert.AreEqual("one|three", string.Join("|", schemas[0].Properties.Select(static p => p.Name)));
        Assert.IsTrue(schemas.SelectMany(static s => s.Properties).All(static p => p.ValueType == "Text" && p.Category == "external"));
        Assert.IsEmpty(CustomPropertyWriter.DeclareTextSchemas([]));
    }

    // In a file -----------------------------------------------------------------------------------------------------------------------------

    private static PdfDocumentWriterSettings Settings(int major, int minor, XmpIdentification? identification)
    {
        return ExportedPdf.PlainClassic with
        {
            MajorVersion = major,
            MinorVersion = minor,
            ObjectStreams = false,
            Information = new PdfInformation { Title = "T", Producer = "P" },
            Xmp = new XmpMetadata { Identification = identification },
            CustomProperties = Sample(),
        };
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Pdf17File_WritesTheInformationKeysAfterTheStandardOnesAndTheXmpProperties()
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], Settings(1, 7, null));

        Assert.AreEqual(
            "<</Title(T)/Producer(P)/Department(Sales \\(EMEA\\))/Revision(42)/Budget(12.50)/Approved(True)/Reviewed(2026-02-03T04:05:06+05:30)>>",
            MetadataFiles.InfoBody(file));
        XElement description = MetadataFiles.Description(file);
        XNamespace custom = SchemaNamespace;
        Assert.AreEqual("Sales (EMEA)", description.Element(custom + "Department")?.Value);
        Assert.AreEqual("42", description.Element(custom + "Revision")?.Value);
        Assert.AreEqual("12.50", description.Element(custom + "Budget")?.Value);
        Assert.AreEqual("True", description.Element(custom + "Approved")?.Value);
        Assert.AreEqual("2026-02-03T04:05:06+05:30", description.Element(custom + "Reviewed")?.Value);
        Assert.IsNull(description.Element(MetadataFiles.PdfaExtension + "schemas"), "Without PDF/A there is no extension schema container.");
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    [Requirement("FR-PDF-299")]
    [DataRow(1, "A")]
    [DataRow(2, "B")]
    [DataRow(3, "U")]
    public void PdfA1To3File_DeclaresTheCustomSchemaLikeVeraPdfExpects(int part, string conformance)
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], Settings(1, 7, new XmpIdentification { PdfAPart = part, PdfAConformance = conformance }) with { Tagged = conformance == "A", Language = "en" });

        XElement description = MetadataFiles.Description(file);
        XElement schemas = description.Element(MetadataFiles.PdfaExtension + "schemas")!;
        Assert.IsNotNull(schemas, "The extension schema container is missing.");
        List<XElement> declared = [.. schemas.Descendants(MetadataFiles.Rdf + "li").Where(static li => li.Element(MetadataFiles.PdfaSchema + "namespaceURI") is not null)];
        XElement schema = declared.Single();
        Assert.AreEqual("PowerSharp custom document properties", schema.Element(MetadataFiles.PdfaSchema + "schema")?.Value);
        Assert.AreEqual(SchemaNamespace, (string?)schema.Element(MetadataFiles.PdfaSchema + "namespaceURI")?.Attribute(MetadataFiles.Rdf + "resource"));
        Assert.AreEqual("powersharp", schema.Element(MetadataFiles.PdfaSchema + "prefix")?.Value);

        // The rule of ISO 19005 that veraPDF checks: every property outside the predefined schemas has a declaration with name, value type and category.
        var declaredTypes = schema
            .Element(MetadataFiles.PdfaSchema + "property")!
            .Descendants(MetadataFiles.Rdf + "li")
            .ToDictionary(
                static li => li.Element(MetadataFiles.PdfaProperty + "name")!.Value,
                static li => li.Element(MetadataFiles.PdfaProperty + "valueType")!.Value,
                StringComparer.Ordinal);
        List<XElement> used = [.. description.Elements().Where(static e => e.Name.NamespaceName == SchemaNamespace)];
        Assert.HasCount(5, used);
        foreach (XElement property in used)
        {
            Assert.IsTrue(declaredTypes.ContainsKey(property.Name.LocalName), property.Name.LocalName + " is not declared.");
        }

        Assert.AreEqual("Text", declaredTypes["Department"]);
        Assert.AreEqual("Integer", declaredTypes["Revision"]);
        Assert.AreEqual("Real", declaredTypes["Budget"]);
        Assert.AreEqual("Boolean", declaredTypes["Approved"]);
        Assert.AreEqual("Date", declaredTypes["Reviewed"]);
        Assert.IsTrue(schema.Descendants(MetadataFiles.PdfaProperty + "category").All(static c => c.Value == "external"));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Pdf2File_WritesTheCustomPropertiesToXmpOnly()
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], Settings(2, 0, null));

        string? info = MetadataFiles.InfoBody(file);
        Assert.IsTrue(info is null || !info.Contains("Department", StringComparison.Ordinal), "PDF 2.0 writes only date keys to the information dictionary.");
        Assert.AreEqual("Sales (EMEA)", MetadataFiles.Description(file).Element(XNamespace.Get(SchemaNamespace) + "Department")?.Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void PdfA4File_WritesTheCustomPropertiesToXmpWithoutAnExtensionSchema()
    {
        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], Settings(2, 0, new XmpIdentification { PdfAPart = 4, PdfARevision = 2020 }));

        XElement description = MetadataFiles.Description(file);
        Assert.IsNotNull(description.Element(XNamespace.Get(SchemaNamespace) + "Budget"));
        Assert.IsNull(description.Element(MetadataFiles.PdfaExtension + "schemas"));
        string? info = MetadataFiles.InfoBody(file);
        Assert.IsTrue(info is null || !info.Contains("Budget", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void FileWithoutXmp_WritesTheInformationKeysOnly()
    {
        PdfDocumentWriterSettings settings = Settings(1, 7, null) with { Xmp = null };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(MetadataFiles.InfoBody(file)!.Contains("/Revision(42)", StringComparison.Ordinal));
        Assert.IsNull(MetadataFiles.XmpBytes(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    [Requirement("FR-PDF-280")]
    public void File_WithControlCharactersInACustomValue_WritesTheSameCleanedValueAndReportsOnce()
    {
        CollectingDiagnosticsSink sink = new();
        PdfDocumentWriterSettings settings = Settings(1, 7, null) with
        {
            CustomProperties = [PdfCustomProperty.FromText("Note", "ab\u0001c")],
            Diagnostics = new DiagnosticsReporter(sink),
        };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(MetadataFiles.InfoBody(file)!.Contains("/Note(abc)", StringComparison.Ordinal));
        Assert.AreEqual("abc", MetadataFiles.Description(file).Element(XNamespace.Get(SchemaNamespace) + "Note")?.Value);
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => string.Equals(d.Code.ToString(), "PS2725", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void File_WithAPropertyNameThatIsNotAnXmlName_WritesAnEncodedXmpNameAndTheOriginalInformationKey()
    {
        PdfDocumentWriterSettings settings = Settings(1, 7, null) with { CustomProperties = [PdfCustomProperty.FromText("My Prop", "v")] };

        byte[] file = ExportedPdf.Export([MetadataFiles.Scene()], settings);

        Assert.IsTrue(MetadataFiles.InfoBody(file)!.Contains("/My#20Prop(v)", StringComparison.Ordinal));
        Assert.AreEqual("v", MetadataFiles.Description(file).Element(XNamespace.Get(SchemaNamespace) + "My_x0020_Prop")?.Value);
    }

    [TestMethod]
    [Requirement("FR-PDF-278")]
    public void Export_WithCustomProperties_IsByteIdenticalOnRepeat()
    {
        PdfDocumentWriterSettings settings = Settings(1, 7, new XmpIdentification { PdfAPart = 2, PdfAConformance = "B" });
        DisplayList scene = MetadataFiles.Scene();

        CollectionAssert.AreEqual(ExportedPdf.Export([scene], settings), ExportedPdf.Export([scene], settings));
    }
}
