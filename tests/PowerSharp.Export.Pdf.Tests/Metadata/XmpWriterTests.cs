// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the XMP packet writer (T27.14.02). The golden packets are written by hand from ISO 16684-1 and the property mapping of spec 27
/// SR-PDF-005; the well-formedness and value checks read the packet with <see cref="XDocument"/> and the information dictionary with the
/// writer of T27.14.01, so they do not share code with the serializer under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XmpWriterTests
{
    private const string Bom = "﻿";
    private static readonly XNamespace s_rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace s_dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace s_pdf = "http://ns.adobe.com/pdf/1.3/";
    private static readonly XNamespace s_xmp = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace s_mm = "http://ns.adobe.com/xap/1.0/mm/";
    private static readonly XNamespace s_pg = "http://ns.adobe.com/xap/1.0/t/pg/";
    private static readonly XNamespace s_pdfaid = "http://www.aiim.org/pdfa/ns/id/";
    private static readonly XNamespace s_pdfuaid = "http://www.aiim.org/pdfua/ns/id/";
    private static readonly XNamespace s_pdfd = "http://pdfa.org/declarations/";
    private static readonly XNamespace s_xml = "http://www.w3.org/XML/1998/namespace";

    private static readonly string[] s_identificationOrder = ["format", "part", "conformance", "rev", "part", "rev"];
    private static readonly string[] s_extraOrder = ["format", "part", "conformance", "Zeta", "Alpha", "Flag"];
    private static readonly DateTimeOffset s_created = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset s_modified = new(2026, 2, 3, 4, 5, 6, new TimeSpan(5, 30, 0));
    private static readonly Guid s_documentId = new("0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F0");
    private static readonly Guid s_instanceId = new("00112233-4455-6677-8899-AABBCCDDEEFF");

    private static PdfInformation Information()
    {
        return new PdfInformation
        {
            Title = "T",
            Author = "A",
            Subject = "S",
            Keywords = "k1, k2",
            Creator = "App",
            Producer = "P 1.0",
            CreationDate = s_created,
            ModificationDate = s_modified,
        };
    }

    private static string PacketText(XmpPacket packet)
    {
        return new UTF8Encoding(false, true).GetString(packet.Content.Span);
    }

    private static XElement Description(XmpPacket packet)
    {
        // The xpacket header and trailer are processing instructions around the root element, so a strict XML 1.0 parser reads the packet as is.
        var document = XDocument.Parse(PacketText(packet));
        return document.Descendants(s_rdf + "Description").Single();
    }

    // Golden packets -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-272")]
    [Requirement("FR-PDF-273")]
    [Requirement("FR-PDF-280")]
    [Requirement("SR-PDF-005")]
    public void Build_WithEveryValue_WritesTheGoldenPacket()
    {
        XmpMetadata metadata = new()
        {
            Language = "en-US",
            DocumentId = s_documentId,
            InstanceId = s_instanceId,
            Identification = new XmpIdentification { PdfAPart = 2, PdfAConformance = "B" },
        };

        XmpPacket packet = XmpWriter.Build(Information(), metadata, 3);

        string expected = """
            <?xpacket begin="{BOM}" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
              <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about=""
                    xmlns:dc="http://purl.org/dc/elements/1.1/"
                    xmlns:pdf="http://ns.adobe.com/pdf/1.3/"
                    xmlns:xmp="http://ns.adobe.com/xap/1.0/"
                    xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/"
                    xmlns:xmpTPg="http://ns.adobe.com/xap/1.0/t/pg/"
                    xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/">
                  <dc:title>
                    <rdf:Alt>
                      <rdf:li xml:lang="x-default">T</rdf:li>
                    </rdf:Alt>
                  </dc:title>
                  <dc:creator>
                    <rdf:Seq>
                      <rdf:li>A</rdf:li>
                    </rdf:Seq>
                  </dc:creator>
                  <dc:description>
                    <rdf:Alt>
                      <rdf:li xml:lang="x-default">S</rdf:li>
                    </rdf:Alt>
                  </dc:description>
                  <dc:format>application/pdf</dc:format>
                  <dc:language>
                    <rdf:Bag>
                      <rdf:li>en-US</rdf:li>
                    </rdf:Bag>
                  </dc:language>
                  <pdf:Keywords>k1, k2</pdf:Keywords>
                  <pdf:Producer>P 1.0</pdf:Producer>
                  <xmp:CreatorTool>App</xmp:CreatorTool>
                  <xmp:CreateDate>2026-01-02T03:04:05Z</xmp:CreateDate>
                  <xmp:ModifyDate>2026-02-03T04:05:06+05:30</xmp:ModifyDate>
                  <xmp:MetadataDate>2026-02-03T04:05:06+05:30</xmp:MetadataDate>
                  <xmpMM:DocumentID>uuid:0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0</xmpMM:DocumentID>
                  <xmpMM:InstanceID>uuid:00112233-4455-6677-8899-aabbccddeeff</xmpMM:InstanceID>
                  <xmpTPg:NPages>3</xmpTPg:NPages>
                  <pdfaid:part>2</pdfaid:part>
                  <pdfaid:conformance>B</pdfaid:conformance>
                </rdf:Description>
              </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="r"?>
            """.Replace("{BOM}", Bom, StringComparison.Ordinal).ReplaceLineEndings("\n");

        Assert.AreEqual(expected, PacketText(packet));
    }

    [TestMethod]
    [Requirement("FR-PDF-272")]
    public void Build_StartsWithTheXpacketHeaderWithAUtf8ByteOrderMarkInTheAttributeAndEndsReadOnly()
    {
        XmpPacket packet = XmpWriter.Build(null, new XmpMetadata(), 0);

        ReadOnlySpan<byte> bytes = packet.Content.Span;
        byte[] header = [.. "<?xpacket begin=\""u8, 0xEF, 0xBB, 0xBF, .. "\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>"u8];
        Assert.IsTrue(bytes.StartsWith(header), "The header is not the standard xpacket header.");
        Assert.IsTrue(bytes.EndsWith("<?xpacket end=\"r\"?>"u8), "The trailer is not the read-only trailer.");
        Assert.AreNotEqual(0xEF, bytes[0], "The packet itself must not start with a byte-order mark.");
    }

    [TestMethod]
    [Requirement("FR-PDF-272")]
    [Requirement("FR-PDF-273")]
    public void Build_WithoutAnyValue_WritesOnlyTheFormat()
    {
        XmpPacket packet = XmpWriter.Build(null, new XmpMetadata { IncludePageCount = false }, 5);

        XElement description = Description(packet);
        Assert.AreEqual(1, description.Elements().Count());
        Assert.AreEqual("application/pdf", (string?)description.Element(s_dc + "format"));
        Assert.IsTrue(packet.Information.IsEmpty);
    }

    // Values and the information dictionary ----------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-005")]
    [Requirement("FR-PDF-273")]
    public void Build_MapsEveryValueToItsPropertyWithItsContainer()
    {
        XmpPacket packet = XmpWriter.Build(Information(), new XmpMetadata { Language = "de", DocumentId = s_documentId }, 7);
        XElement description = Description(packet);

        XElement title = description.Element(s_dc + "title")!.Element(s_rdf + "Alt")!;
        Assert.AreEqual("T", (string)title.Elements(s_rdf + "li").Single());
        Assert.AreEqual("x-default", (string?)title.Elements(s_rdf + "li").Single().Attribute(s_xml + "lang"));
        XElement creator = description.Element(s_dc + "creator")!.Element(s_rdf + "Seq")!;
        Assert.AreEqual("A", (string)creator.Elements(s_rdf + "li").Single());
        XElement subject = description.Element(s_dc + "description")!.Element(s_rdf + "Alt")!;
        Assert.AreEqual("S", (string)subject.Elements(s_rdf + "li").Single());
        Assert.AreEqual("de", (string)description.Element(s_dc + "language")!.Element(s_rdf + "Bag")!.Elements(s_rdf + "li").Single());
        Assert.AreEqual("k1, k2", (string?)description.Element(s_pdf + "Keywords"));
        Assert.AreEqual("P 1.0", (string?)description.Element(s_pdf + "Producer"));
        Assert.AreEqual("App", (string?)description.Element(s_xmp + "CreatorTool"));
        Assert.AreEqual("uuid:0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0", (string?)description.Element(s_mm + "DocumentID"));
        Assert.IsNull(description.Element(s_mm + "InstanceID"));
        Assert.AreEqual("7", (string?)description.Element(s_pg + "NPages"));
    }

    [TestMethod]
    [Requirement("FR-PDF-274")]
    public void Build_AgreesWithTheInformationDictionary()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(
            new PdfInfoOverrides { Producer = "Maker 2" },
            new PdfDocumentPropertyValues
            {
                Title = "Q3 review",
                Creator = "A. Author",
                Subject = "Results",
                Keywords = "sales",
                Application = "PowerPoint",
                Created = s_created,
                Modified = s_modified,
            });

        XmpPacket packet = XmpWriter.Build(information, new XmpMetadata(), 1);
        XElement description = Description(packet);

        // The dictionary as the T27.14.01 writer spells it, read back by hand: every value is the one that the packet carries.
        string dictionary = Encoding.Latin1.GetString(Captured(packet.Information));
        Assert.AreEqual(
            "<</Title(Q3 review)/Author(A. Author)/Subject(Results)/Keywords(sales)/Creator(PowerPoint)/Producer(Maker 2)"
            + "/CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30')>>",
            dictionary);
        Assert.AreEqual("Q3 review", (string)description.Element(s_dc + "title")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("A. Author", (string)description.Element(s_dc + "creator")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("Results", (string)description.Element(s_dc + "description")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("sales", (string?)description.Element(s_pdf + "Keywords"));
        Assert.AreEqual("PowerPoint", (string?)description.Element(s_xmp + "CreatorTool"));
        Assert.AreEqual("Maker 2", (string?)description.Element(s_pdf + "Producer"));

        // Same instant and the same offset (FR-PDF-274).
        var create = DateTimeOffset.Parse((string)description.Element(s_xmp + "CreateDate")!, CultureInfo.InvariantCulture);
        var modify = DateTimeOffset.Parse((string)description.Element(s_xmp + "ModifyDate")!, CultureInfo.InvariantCulture);
        Assert.AreEqual(s_created, create);
        Assert.AreEqual(s_created.Offset, create.Offset);
        Assert.AreEqual(s_modified, modify);
        Assert.AreEqual(s_modified.Offset, modify.Offset);
    }

    private static byte[] Captured(PdfInformation information)
    {
        // Writes the dictionary as object 3 and returns its body bytes.
        string body = WrittenObjects.Capture(objects =>
        {
            int number = objects.AllocateObjectNumber();
            InfoDictionaryWriter.Write(objects, number, information, PdfDateForm.Pdf1);
        })[3];
        return Encoding.Latin1.GetBytes(body);
    }

    [TestMethod]
    [Requirement("FR-PDF-274")]
    public void Build_WithOffsetsAndFractions_KeepsTheOffsetAndCutsTheFractionLikeThePdfDate()
    {
        DateTimeOffset withFraction = new(2026, 12, 31, 23, 59, 59, 999, new TimeSpan(-8, -30, 0));

        Assert.AreEqual("2026-12-31T23:59:59-08:30", XmpWriter.FormatDate(withFraction));
        Assert.AreEqual("2026-01-02T03:04:05Z", XmpWriter.FormatDate(s_created));
        Assert.AreEqual("0001-01-02T00:00:00+14:00", XmpWriter.FormatDate(new DateTimeOffset(1, 1, 2, 0, 0, 0, new TimeSpan(14, 0, 0))));
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void FormatDate_IgnoresTheCurrentCulture()
    {
        // The test host runs in invariant-globalization mode, so a culture with other separators, signs and digits is built by hand.
        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.NumberFormat.NegativeSign = "~";
        hostile.NumberFormat.PositiveSign = "#";
        hostile.DateTimeFormat.DateSeparator = "|";
        hostile.DateTimeFormat.TimeSeparator = "|";
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = hostile;
            Assert.AreEqual("2026-02-03T04:05:06+05:30", XmpWriter.FormatDate(s_modified));
            Assert.AreEqual("2026-02-03T04:05:06-08:30", XmpWriter.FormatDate(new DateTimeOffset(2026, 2, 3, 4, 5, 6, new TimeSpan(-8, -30, 0))));
            Assert.IsTrue(PacketText(XmpWriter.Build(null, new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 1, PdfAConformance = "B" } }, 12)).Contains("<xmpTPg:NPages>12</", StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void Build_WithoutDates_WritesNoDateAndNoMetadataDate()
    {
        PdfInformation information = new() { Title = "T", Producer = "P" };

        string text = PacketText(XmpWriter.Build(information, new XmpMetadata(), 0));

        Assert.IsFalse(text.Contains("CreateDate", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("ModifyDate", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("MetadataDate", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("xmlns:xmp=", StringComparison.Ordinal), "No xmp property is used, so the prefix is not declared.");
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void Build_WithOnlyACreationDate_WritesNoModifyOrMetadataDate()
    {
        string text = PacketText(XmpWriter.Build(new PdfInformation { CreationDate = s_created }, new XmpMetadata(), 0));

        Assert.IsTrue(text.Contains("<xmp:CreateDate>2026-01-02T03:04:05Z</xmp:CreateDate>", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("ModifyDate", StringComparison.Ordinal) || text.Contains("MetadataDate", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void XmpTypes_TakeNoClock()
    {
        Type[] types = [typeof(XmpWriter), typeof(XmpMetadata), typeof(XmpPacket), typeof(XmpIdentification), typeof(XmpProperty)];
        System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        foreach (Type type in types)
        {
            foreach (System.Reflection.MethodInfo method in type.GetMethods(all))
            {
                Assert.IsFalse(
                    method.GetParameters().Any(static p => typeof(TimeProvider).IsAssignableFrom(p.ParameterType)) || typeof(TimeProvider).IsAssignableFrom(method.ReturnType),
                    type.Name + "." + method.Name + " deals in a TimeProvider.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_IsDeterministic()
    {
        XmpMetadata metadata = new() { Language = "en", DocumentId = s_documentId, InstanceId = s_instanceId };

        byte[] first = XmpWriter.Build(Information(), metadata, 4).Content.ToArray();
        byte[] second = XmpWriter.Build(Information(), metadata, 4).Content.ToArray();

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-PDF-281")]
    public void Build_WithoutPageCountOrWithZeroPages_LeavesNPagesOut()
    {
        Assert.IsFalse(PacketText(XmpWriter.Build(null, new XmpMetadata { IncludePageCount = false }, 3)).Contains("NPages", StringComparison.Ordinal));
        Assert.IsFalse(PacketText(XmpWriter.Build(null, new XmpMetadata(), 0)).Contains("NPages", StringComparison.Ordinal));
        Assert.IsTrue(PacketText(XmpWriter.Build(null, new XmpMetadata(), 12)).Contains("<xmpTPg:NPages>12</xmpTPg:NPages>", StringComparison.Ordinal));
    }

    // Escaping and removal of characters ----------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_EscapesMarkupAndKeepsNonAsciiText()
    {
        PdfInformation information = new() { Title = "a & b < c > d \"q\" é日\U0001F600", Subject = "line1\r\nline2\ttab" };

        XmpPacket packet = XmpWriter.Build(information, new XmpMetadata(), 0);
        XElement description = Description(packet);

        Assert.AreEqual("a & b < c > d \"q\" é日\U0001F600", (string)description.Element(s_dc + "title")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("line1\r\nline2\ttab", (string)description.Element(s_dc + "description")!.Descendants(s_rdf + "li").Single());
        string text = PacketText(packet);
        Assert.IsTrue(text.Contains("a &amp; b &lt; c &gt; d \"q\"", StringComparison.Ordinal));
        Assert.IsTrue(text.Contains("line1&#xD;\nline2\ttab", StringComparison.Ordinal), "A carriage return is written as a reference so that a parser keeps it.");
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_WithCharactersXmlDoesNotAllow_RemovesThemAndReportsPS2725Once()
    {
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);
        PdfInformation information = new()
        {
            Title = "Ti\u0000tle\u0001",
            Author = "Au\u001Fthor",
            Subject = "ok￾ok￿",
            Keywords = "lone\uD800high and lone\uDC00low",
            Creator = "C\u000B\u000C",
            Producer = "P",
        };

        XmpPacket packet = XmpWriter.Build(information, new XmpMetadata { Language = "e\u0008n" }, 0, reporter);

        // Independent expectation: the packet parses as XML 1.0 and holds the cleaned text.
        XElement description = Description(packet);
        Assert.AreEqual("Title", (string)description.Element(s_dc + "title")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("Author", (string)description.Element(s_dc + "creator")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("okok", (string)description.Element(s_dc + "description")!.Descendants(s_rdf + "li").Single());
        Assert.AreEqual("lonehigh and lonelow", (string?)description.Element(s_pdf + "Keywords"));
        Assert.AreEqual("C", (string?)description.Element(s_xmp + "CreatorTool"));
        Assert.AreEqual("en", (string)description.Element(s_dc + "language")!.Descendants(s_rdf + "li").Single());

        // The information dictionary is written from the same cleaned values.
        Assert.AreEqual("Title", packet.Information.Title);
        Assert.AreEqual("Author", packet.Information.Author);
        Assert.AreEqual("okok", packet.Information.Subject);
        Assert.AreEqual("lonehigh and lonelow", packet.Information.Keywords);
        Assert.AreEqual("C", packet.Information.Creator);

        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS2725", reported.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Info, reported.Severity);
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_WithValidText_ReportsNothing()
    {
        CollectingDiagnosticsSink sink = new();

        _ = XmpWriter.Build(new PdfInformation { Title = "tab\there\nnewline\r\n\U0001F600 ퟿�" }, new XmpMetadata(), 1, new DiagnosticsReporter(sink));

        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_WithAValueThatIsOnlyInvalidCharacters_TreatsItAsEmpty()
    {
        XmpPacket packet = XmpWriter.Build(new PdfInformation { Title = "\u0001\u0002", Producer = "P" }, new XmpMetadata(), 0);

        Assert.IsNull(packet.Information.Title);
        Assert.IsFalse(PacketText(packet).Contains("dc:title", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void RemoveInvalidXmlCharacters_KeepsValidTextAsTheSameInstanceAndHandlesSurrogates()
    {
        bool removed = false;
        string valid = "plain \U0001F600 text";

        Assert.AreSame(valid, XmpWriter.RemoveInvalidXmlCharacters(valid, ref removed));
        Assert.IsFalse(removed);

        Assert.AreEqual("a\U0001F600b", XmpWriter.RemoveInvalidXmlCharacters("a\u0000\U0001F600\uD83Db\uDE00", ref removed));
        Assert.IsTrue(removed);
    }

    // Identification and declarations ----------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-008")]
    [Requirement("FR-PDF-292")]
    public void Build_WithPdfA4AndPdfUa2_WritesTheIdentificationInOrder()
    {
        XmpMetadata metadata = new()
        {
            Identification = new XmpIdentification { PdfAPart = 4, PdfAConformance = "F", PdfARevision = 2020, PdfUaPart = 2, PdfUaRevision = 2024 },
        };

        XElement description = Description(XmpWriter.Build(null, metadata, 0));

        Assert.AreEqual("4", (string?)description.Element(s_pdfaid + "part"));
        Assert.AreEqual("F", (string?)description.Element(s_pdfaid + "conformance"));
        Assert.AreEqual("2020", (string?)description.Element(s_pdfaid + "rev"));
        Assert.AreEqual("2", (string?)description.Element(s_pdfuaid + "part"));
        Assert.AreEqual("2024", (string?)description.Element(s_pdfuaid + "rev"));
        string[] names = [.. description.Elements().Select(static e => e.Name.LocalName)];
        CollectionAssert.AreEqual(s_identificationOrder, names);
    }

    [TestMethod]
    [Requirement("SR-PDF-008")]
    [Requirement("FR-PDF-292")]
    public void Build_WithPlainPdfA4_WritesNoConformance()
    {
        XmpMetadata metadata = new() { Identification = new XmpIdentification { PdfAPart = 4, PdfARevision = 2020 } };

        XElement description = Description(XmpWriter.Build(null, metadata, 0));

        Assert.IsNull(description.Element(s_pdfaid + "conformance"));
        Assert.AreEqual("2020", (string?)description.Element(s_pdfaid + "rev"));
    }

    [TestMethod]
    [Requirement("SR-PDF-008")]
    [Requirement("FR-PDF-343")]
    public void Build_WithDeclarations_WritesAPdfdBagOfConformsToEntries()
    {
        XmpMetadata metadata = new()
        {
            Identification = new XmpIdentification
            {
                PdfUaPart = 2,
                PdfUaRevision = 2024,
                Declarations = ["http://pdfa.org/declarations/wtpdf#accessibility1.0", "http://pdfa.org/declarations/wtpdf#reuse1.0"],
            },
        };

        XElement description = Description(XmpWriter.Build(null, metadata, 0));

        XElement[] entries = [.. description.Element(s_pdfd + "declarations")!.Element(s_rdf + "Bag")!.Elements(s_rdf + "li")];
        Assert.AreEqual(2, entries.Length);
        Assert.AreEqual("http://pdfa.org/declarations/wtpdf#accessibility1.0", (string?)entries[0].Element(s_pdfd + "conformsTo")!.Attribute(s_rdf + "resource"));
        Assert.AreEqual("http://pdfa.org/declarations/wtpdf#reuse1.0", (string?)entries[1].Element(s_pdfd + "conformsTo")!.Attribute(s_rdf + "resource"));
        Assert.AreEqual("Resource", (string?)entries[0].Attribute(s_rdf + "parseType"));
    }

    [TestMethod]
    [Requirement("SR-PDF-008")]
    public void Build_WithAnInvalidIdentification_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, new XmpMetadata { Identification = new XmpIdentification { PdfAConformance = "B" } }, 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 1, PdfAConformance = "Z" } }, 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 5 } }, 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, new XmpMetadata { Identification = new XmpIdentification { PdfUaRevision = 2024 } }, 0));
    }

    // Other schemas --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-278")]
    [Requirement("FR-PDF-286")]
    public void Build_WithExtraProperties_WritesThemAfterTheFixedOnesInTheOrderGiven()
    {
        XmpMetadata metadata = new()
        {
            Identification = new XmpIdentification { PdfAPart = 3, PdfAConformance = "U" },
            ExtraProperties =
            [
                new XmpProperty("urn:example:custom", "ex", "Zeta", "z & 1"),
                new XmpProperty("urn:example:custom", "ex", "Alpha", "a\u0001"),
                new XmpProperty("urn:example:other", "oth", "Flag", "true"),
            ],
        };

        XmpPacket packet = XmpWriter.Build(null, metadata, 0);
        XElement description = Description(packet);

        XNamespace ex = "urn:example:custom";
        XNamespace oth = "urn:example:other";
        Assert.AreEqual("z & 1", (string?)description.Element(ex + "Zeta"));
        Assert.AreEqual("a", (string?)description.Element(ex + "Alpha"));
        Assert.AreEqual("true", (string?)description.Element(oth + "Flag"));
        string[] names = [.. description.Elements().Select(static e => e.Name.LocalName)];
        CollectionAssert.AreEqual(s_extraOrder, names);
        string text = PacketText(packet);
        Assert.IsLessThan(text.IndexOf("xmlns:oth=", StringComparison.Ordinal), text.IndexOf("xmlns:ex=", StringComparison.Ordinal));
        Assert.IsLessThan(text.IndexOf("xmlns:ex=", StringComparison.Ordinal), text.IndexOf("xmlns:pdfaid=", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-286")]
    public void Build_WithAnExtraPropertyThatClashesWithAFixedSchemaOrIsMalformed_Throws()
    {
        static XmpMetadata With(params XmpProperty[] properties)
        {
            return new XmpMetadata { ExtraProperties = properties };
        }

        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("urn:x", "dc", "title", "v")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("http://purl.org/dc/elements/1.1/", "dcx", "title", "v")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("urn:x", "a:b", "n", "v")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("urn:x", "ex", "1n", "v")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("urn:x", "ex", "n", "v"), new XmpProperty("urn:y", "ex", "m", "v")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("urn:x", "ex", "n", "v"), new XmpProperty("urn:x", "ex", "n", "w")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("", "ex", "n", "v")), 0));
        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, With(new XmpProperty("urn:x", "xmlfoo", "n", "v")), 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-299")]
    public void Build_WithAnExtensionSchema_WritesThePdfaExtensionContainerLast()
    {
        XmpMetadata metadata = new()
        {
            ExtraProperties = [new XmpProperty("urn:example:custom", "ex", "Count", "3")],
            ExtensionSchemas =
            [
                new XmpExtensionSchema(
                    "Example schema",
                    "urn:example:custom",
                    "ex",
                    [new XmpExtensionProperty("Count", "Integer", "external", "A count & more")]),
            ],
        };

        XmpPacket packet = XmpWriter.Build(null, metadata, 0);
        XElement description = Description(packet);

        XNamespace extension = "http://www.aiim.org/pdfa/ns/extension/";
        XNamespace schema = "http://www.aiim.org/pdfa/ns/schema#";
        XNamespace property = "http://www.aiim.org/pdfa/ns/property#";
        XElement entry = description.Element(extension + "schemas")!.Element(s_rdf + "Bag")!.Element(s_rdf + "li")!;
        Assert.AreEqual("Example schema", (string?)entry.Element(schema + "schema"));
        Assert.AreEqual("urn:example:custom", (string?)entry.Element(schema + "namespaceURI")!.Attribute(s_rdf + "resource"));
        Assert.AreEqual("ex", (string?)entry.Element(schema + "prefix"));
        XElement declared = entry.Element(schema + "property")!.Element(s_rdf + "Seq")!.Element(s_rdf + "li")!;
        Assert.AreEqual("Count", (string?)declared.Element(property + "name"));
        Assert.AreEqual("Integer", (string?)declared.Element(property + "valueType"));
        Assert.AreEqual("external", (string?)declared.Element(property + "category"));
        Assert.AreEqual("A count & more", (string?)declared.Element(property + "description"));
        Assert.AreEqual("schemas", description.Elements().Last().Name.LocalName);
        string text = PacketText(packet);
        Assert.IsLessThan(text.IndexOf("xmlns:pdfaExtension=", StringComparison.Ordinal), text.IndexOf("xmlns:ex=", StringComparison.Ordinal));
        Assert.IsLessThan(text.IndexOf("xmlns:pdfaSchema=", StringComparison.Ordinal), text.IndexOf("xmlns:pdfaExtension=", StringComparison.Ordinal));
        Assert.IsLessThan(text.IndexOf("xmlns:pdfaProperty=", StringComparison.Ordinal), text.IndexOf("xmlns:pdfaSchema=", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-299")]
    public void Build_WithAnExtensionPropertyOfAnUnknownCategory_Throws()
    {
        XmpMetadata metadata = new()
        {
            ExtensionSchemas = [new XmpExtensionSchema("d", "urn:x", "ex", [new XmpExtensionProperty("P", "Text", "other", "d")])],
        };

        Assert.ThrowsExactly<ArgumentException>(() => XmpWriter.Build(null, metadata, 0));
    }

    // Limits -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_WithAValueBeyondTheSizeBound_FailsWithTheLimitException()
    {
        PdfInformation information = new() { Title = new string('x', XmpWriter.MaxPacketBytes + 1) };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => XmpWriter.Build(information, new XmpMetadata(), 0));

        Assert.AreEqual(XmpWriter.MaxPacketBytes, exception.ConfiguredValue);
        Assert.IsGreaterThan(XmpWriter.MaxPacketBytes, exception.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_WithAPacketThatGrowsPastTheBoundThroughEscaping_FailsToo()
    {
        // 300,000 ampersands are 300,000 characters (below the bound) but 1,500,000 bytes once escaped.
        PdfInformation information = new() { Title = new string('&', 300_000) };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => XmpWriter.Build(information, new XmpMetadata(), 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void Build_WithAValueJustUnderTheBound_Succeeds()
    {
        PdfInformation information = new() { Title = new string('x', 1_000_000) };

        XmpPacket packet = XmpWriter.Build(information, new XmpMetadata(), 0);

        Assert.IsLessThanOrEqualTo(XmpWriter.MaxPacketBytes, packet.Content.Length);
    }

    // The stream in a file -----------------------------------------------------------------------------------------------------

    private static DisplayList Scene()
    {
        string name = ConformanceScenes.All.First(static s => string.Equals(s.Category, "fill", StringComparison.Ordinal)).Name;
        return ConformanceScenes.Load(name).List;
    }

    [TestMethod]
    [Requirement("FR-PDF-272")]
    [Requirement("FR-PDF-042")]
    [Requirement("SR-PDF-001")]
    public void ClassicFile_WithXmp_WritesAnUnfilteredMetadataStreamReferencedFromTheCatalog()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Information = Information(),
            Xmp = new XmpMetadata { Language = "en", DocumentId = s_documentId },
        };

        byte[] file = ExportedPdf.Export([Scene()], settings);
        string text = ExportedPdf.Latin1(file);

        Match reference = Regex.Match(ExportedPdf.ObjectBody(file, 1), @"/Metadata (\d+) 0 R", RegexOptions.CultureInvariant);
        Assert.IsTrue(reference.Success, "The catalog has no /Metadata.");
        int number = int.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture);
        (int Number, string Dictionary, byte[] Data) stream = ExportedPdf.TopLevelStreams(file).Single(s => s.Number == number);
        Assert.IsTrue(stream.Dictionary.Contains("/Type/Metadata", StringComparison.Ordinal));
        Assert.IsTrue(stream.Dictionary.Contains("/Subtype/XML", StringComparison.Ordinal));
        Assert.IsFalse(stream.Dictionary.Contains("/Filter", StringComparison.Ordinal), "The XMP stream must not be filtered.");

        // The data is exactly the packet of the same inputs, in the file as UTF-8 bytes.
        XmpPacket expected = XmpWriter.Build(Information(), settings.Xmp, 1);
        CollectionAssert.AreEqual(expected.Content.ToArray(), stream.Data);
        Assert.IsTrue(Encoding.UTF8.GetString(stream.Data).Contains("<dc:language>", StringComparison.Ordinal));

        // FR-PDF-040: the metadata stream follows the page tree (2) and precedes the information dictionary and the catalog (1).
        int treeOffset = text.IndexOf("\n2 0 obj", StringComparison.Ordinal);
        int metadataOffset = text.IndexOf("\n" + number.ToString(CultureInfo.InvariantCulture) + " 0 obj", StringComparison.Ordinal);
        int infoNumber = int.Parse(Regex.Match(text, @"/Info (\d+) 0 R", RegexOptions.CultureInvariant).Groups[1].Value, CultureInfo.InvariantCulture);
        int infoOffset = text.IndexOf("\n" + infoNumber.ToString(CultureInfo.InvariantCulture) + " 0 obj", StringComparison.Ordinal);
        int catalogOffset = text.IndexOf("\n1 0 obj", StringComparison.Ordinal);
        Assert.IsGreaterThan(treeOffset, metadataOffset);
        Assert.IsGreaterThan(metadataOffset, infoOffset);
        Assert.IsGreaterThan(infoOffset, catalogOffset);
    }

    [TestMethod]
    [Requirement("FR-PDF-272")]
    public void PackedFile_WithXmp_KeepsTheMetadataStreamTopLevelAndPacksTheCatalogReference()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.Packed with { Information = Information(), Xmp = new XmpMetadata() };

        byte[] file = ExportedPdf.Export([Scene(), Scene()], settings);

        List<(int Number, string Dictionary, byte[] Data)> streams = ExportedPdf.TopLevelStreams(file);
        (int Number, string Dictionary, byte[] Data) metadata = streams.Single(static s => s.Dictionary.Contains("/Type/Metadata", StringComparison.Ordinal));
        Assert.IsTrue(Encoding.UTF8.GetString(metadata.Data).Contains("<xmpTPg:NPages>2</xmpTPg:NPages>", StringComparison.Ordinal));
        string packed = string.Concat(streams
            .Where(static s => s.Dictionary.Contains("/Type/ObjStm", StringComparison.Ordinal))
            .Select(static s => ExportedPdf.Latin1(s.Data)));
        Assert.IsTrue(packed.Contains("/Metadata " + metadata.Number.ToString(CultureInfo.InvariantCulture) + " 0 R", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-274")]
    [Requirement("FR-PDF-280")]
    public void File_WithControlCharacters_WritesTheSameCleanedValuesToTheInformationDictionaryAndReportsOnce()
    {
        CollectingDiagnosticsSink sink = new();
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Information = new PdfInformation { Title = "Ti\u0001tle", Author = "Au\u0002thor", Producer = "P" },
            Xmp = new XmpMetadata(),
            Diagnostics = new DiagnosticsReporter(sink),
        };

        byte[] file = ExportedPdf.Export([Scene()], settings);
        string text = ExportedPdf.Latin1(file);

        int infoNumber = int.Parse(Regex.Match(text, @"/Info (\d+) 0 R", RegexOptions.CultureInvariant).Groups[1].Value, CultureInfo.InvariantCulture);
        Assert.AreEqual("<</Title(Title)/Author(Author)/Producer(P)>>", ExportedPdf.ObjectBody(file, infoNumber));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => string.Equals(d.Code.ToString(), "PS2725", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-272")]
    public void File_WithoutXmp_HasNoMetadataEntry()
    {
        byte[] file = ExportedPdf.Export([Scene()], ExportedPdf.PlainClassic with { Information = Information() });

        Assert.IsFalse(ExportedPdf.Latin1(file).Contains("/Metadata", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-PDF-280")]
    public void File_WithXmp_IsByteIdenticalOnRepeat()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.Packed with { Information = Information(), Xmp = new XmpMetadata { InstanceId = s_instanceId } };
        DisplayList scene = Scene();

        CollectionAssert.AreEqual(ExportedPdf.Export([scene], settings), ExportedPdf.Export([scene], settings));
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    public void WriteStream_WithTheIdentityCryptFilter_NamesItInTheDictionary()
    {
        byte[] packet = XmpWriter.Build(null, new XmpMetadata(), 0).Content.ToArray();

        string plain = WriteStreamBody(packet, identity: false);
        string identity = WriteStreamBody(packet, identity: true);

        Assert.IsTrue(plain.StartsWith("<</Type/Metadata/Subtype/XML/Length ", StringComparison.Ordinal), plain);
        Assert.IsTrue(
            identity.StartsWith("<</Type/Metadata/Subtype/XML/Filter[/Crypt]/DecodeParms[<</Type/CryptFilterDecodeParms/Name/Identity>>]/Length ", StringComparison.Ordinal),
            identity);
    }

    private static string WriteStreamBody(byte[] packet, bool identity)
    {
        MemoryStream memory = new();
        using (CountingOutput output = new(memory))
        {
            PdfObjectWriter objects = new(output);
            using PdfStreamWriter streams = new(objects);
            int number = objects.AllocateObjectNumber();
            int length = XmpWriter.WriteStream(objects, streams, number, packet, identity);
            Assert.AreEqual(packet.Length, length);
            output.Flush();
        }

        string text = Encoding.Latin1.GetString(memory.ToArray());
        Match match = Regex.Match(text, @"3 0 obj\s*(<<.*?>>)\s*stream", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        Assert.IsTrue(match.Success, text);
        return match.Groups[1].Value;
    }
}
