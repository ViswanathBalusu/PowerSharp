// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The core properties codec (T06.02.07): finding the part, reading the fifteen elements in any order with W3CDTF dates and <c>xml:lang</c>,
/// unknown elements, forbidden markup (PS0640), and the fixed order of the output. Expected texts are written out from ECMA-376-2:2021
/// clause 11 and spec 06 SR-PKG-006 and SR-PKG-007, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-200")]
[Requirement("FR-PKG-201")]
[Requirement("FR-PKG-202")]
[Requirement("FR-PKG-203")]
[Requirement("FR-PKG-204")]
[Requirement("FR-PKG-205")]
[Requirement("SR-PKG-006")]
[Requirement("SR-PKG-007")]
public sealed class CorePropertiesTests
{
    private const string Cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string Dc = "http://purl.org/dc/elements/1.1/";
    private const string DcTerms = "http://purl.org/dc/terms/";
    private const string DcType = "http://purl.org/dc/dcmitype/";
    private const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private const string RootOpen =
        "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:dcterms=\"" + DcTerms + "\" xmlns:dcmitype=\"" + DcType + "\" xmlns:xsi=\"" + Xsi + "\">";

    private static readonly PartName s_core = PartName.Parse("/docProps/core.xml");

    private static string Doc(string body, string rootAttributes = "")
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:dcterms=\"" + DcTerms + "\" xmlns:dcmitype=\"" + DcType + "\" xmlns:xsi=\"" + Xsi + "\""
            + rootAttributes + ">" + body + "</cp:coreProperties>";
    }

    private static OperationScope NewScope(CollectingDiagnosticsSink sink)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
    }

    private static CorePropertiesData Read(string xml, CollectingDiagnosticsSink? sink = null)
    {
        sink ??= new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return CorePropertiesCodec.Read(input, scope, s_core);
    }

    private static string Written(CorePropertiesData data)
    {
        using var output = new MemoryStream();
        CorePropertiesCodec.Write(data, output);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink));
    }

    private static W3cDateTime Utc(int year, int month, int day, int hour, int minute, int second)
    {
        return W3cDateTime.FromUtc(new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.Zero));
    }

    private static CorePropertiesData Full()
    {
        return new CorePropertiesData
        {
            Title = "Quarterly review",
            Subject = "Finance",
            Creator = "Ada Lovelace",
            Keywords = "q3; budget",
            Description = "Draft for the board",
            LastModifiedBy = "Grace Hopper",
            Revision = "7",
            LastPrinted = Utc(2020, 2, 3, 4, 5, 6),
            Created = Utc(2019, 1, 2, 3, 4, 5),
            Modified = Utc(2021, 6, 7, 8, 9, 10),
            Category = "Reports",
            ContentStatus = "Draft",
            Identifier = "ID-42",
            Language = "en-US",
            Version = "1.2",
        };
    }

    private const string FullBody =
        "<dc:title>Quarterly review</dc:title>"
        + "<dc:subject>Finance</dc:subject>"
        + "<dc:creator>Ada Lovelace</dc:creator>"
        + "<cp:keywords>q3; budget</cp:keywords>"
        + "<dc:description>Draft for the board</dc:description>"
        + "<cp:lastModifiedBy>Grace Hopper</cp:lastModifiedBy>"
        + "<cp:revision>7</cp:revision>"
        + "<cp:lastPrinted>2020-02-03T04:05:06Z</cp:lastPrinted>"
        + "<dcterms:created xsi:type=\"dcterms:W3CDTF\">2019-01-02T03:04:05Z</dcterms:created>"
        + "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">2021-06-07T08:09:10Z</dcterms:modified>"
        + "<cp:category>Reports</cp:category>"
        + "<cp:contentStatus>Draft</cp:contentStatus>"
        + "<dc:identifier>ID-42</dc:identifier>"
        + "<dc:language>en-US</dc:language>"
        + "<cp:version>1.2</cp:version>";

    // ------------------------------------------------------------------ FR-PKG-200: finding the part

    [TestMethod]
    public void FindPart_NormativeRelationshipType_GivesItsTarget()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");
        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");

        Assert.AreEqual(s_core, CorePropertiesCodec.FindPart(relationships));
    }

    [TestMethod]
    public void FindPart_LegacyRelationshipType_IsAccepted()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties", "/docProps/core.xml");

        Assert.AreEqual(s_core, CorePropertiesCodec.FindPart(relationships));
    }

    [TestMethod]
    public void FindPart_NormativeTypeWinsOverALegacyOneListedFirst()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/officedocument/2006/relationships/metadata/core-properties", "docProps/old.xml");
        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml");

        Assert.AreEqual(s_core, CorePropertiesCodec.FindPart(relationships));
    }

    [TestMethod]
    public void FindPart_FirstOfTheTypeWins_ExternalAndOtherTypesAreIgnored()
    {
        var relationships = new RelationshipCollection();
        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "https://example.com/core.xml", TargetMode.External);
        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail", "docProps/thumbnail.jpeg");
        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/first.xml");
        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/second.xml");

        Assert.AreEqual(PartName.Parse("/docProps/first.xml"), CorePropertiesCodec.FindPart(relationships));
    }

    [TestMethod]
    public void FindPart_TypesAreCaseSensitive_AndNoRelationshipGivesNull()
    {
        var relationships = new RelationshipCollection();
        Assert.IsNull(CorePropertiesCodec.FindPart(relationships));

        relationships.Add("http://schemas.openxmlformats.org/package/2006/relationships/metadata/Core-Properties", "docProps/core.xml");
        Assert.IsNull(CorePropertiesCodec.FindPart(relationships));
    }

    [TestMethod]
    public void FindPart_NullCollection_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(static () => CorePropertiesCodec.FindPart(null!));
    }

    // ------------------------------------------------------------------ FR-PKG-201, FR-PKG-202: reading

    [TestMethod]
    public void Read_AllFifteenElements_AreRead()
    {
        var sink = new CollectingDiagnosticsSink();

        CorePropertiesData data = Read(Doc(FullBody), sink);

        Assert.AreEqual("Quarterly review", data.Title);
        Assert.AreEqual("Finance", data.Subject);
        Assert.AreEqual("Ada Lovelace", data.Creator);
        Assert.AreEqual("q3; budget", data.Keywords);
        Assert.AreEqual("Draft for the board", data.Description);
        Assert.AreEqual("Grace Hopper", data.LastModifiedBy);
        Assert.AreEqual("7", data.Revision);
        Assert.AreEqual("Reports", data.Category);
        Assert.AreEqual("Draft", data.ContentStatus);
        Assert.AreEqual("ID-42", data.Identifier);
        Assert.AreEqual("en-US", data.Language);
        Assert.AreEqual("1.2", data.Version);
        Assert.AreEqual(new DateTimeOffset(2020, 2, 3, 4, 5, 6, TimeSpan.Zero), data.LastPrinted!.Value.Value);
        Assert.AreEqual(new DateTimeOffset(2019, 1, 2, 3, 4, 5, TimeSpan.Zero), data.Created!.Value.Value);
        Assert.AreEqual(new DateTimeOffset(2021, 6, 7, 8, 9, 10, TimeSpan.Zero), data.Modified!.Value.Value);
        Assert.IsEmpty(data.PreservedElements);
        Assert.IsEmpty(data.ElementLanguages);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_EmptyPart_GivesNoProperties()
    {
        CorePropertiesData data = Read(Doc(string.Empty));

        Assert.IsNull(data.Title);
        Assert.IsNull(data.Created);
        Assert.IsNull(data.LastPrinted);
        Assert.IsNull(data.Version);
        Assert.IsEmpty(data.PreservedElements);
        Assert.IsEmpty(data.ElementLanguages);
    }

    [TestMethod]
    public void Read_FromAStreamThatCannotSeek_GivesTheSameDataAndFindsADocumentType()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = "<?xml version=\"1.0\"?><!DOCTYPE cp:coreProperties SYSTEM \"http://127.0.0.1:1/never-fetched.dtd\">"
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\"><dc:title>T</dc:title></cp:coreProperties>";
        using OperationScope scope = NewScope(sink);
        using var input = new ForwardOnlyStream(Encoding.UTF8.GetBytes(xml));

        CorePropertiesData data = CorePropertiesCodec.Read(input, scope, s_core);

        Assert.AreEqual("T", data.Title);
        AssertCodes(sink, "PS0640");
        Assert.IsFalse(input.IsDisposed, "The codec does not close the stream it is given.");
    }

    [TestMethod]
    public void Read_StartsWhereTheStreamIs()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("garbage before " + Doc("<dc:title>T</dc:title>").Replace("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n", string.Empty, StringComparison.Ordinal));
        using var input = new MemoryStream(bytes) { Position = "garbage before ".Length };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        Assert.AreEqual("T", CorePropertiesCodec.Read(input, scope).Title);
    }

    private sealed class ForwardOnlyStream : MemoryStream
    {
        public ForwardOnlyStream(byte[] bytes)
            : base(bytes)
        {
        }

        public bool IsDisposed { get; private set; }

        public override bool CanSeek => false;

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
    [TestMethod]
    public void Read_ElementsInAnyOrder_GiveTheSameData()
    {
        string reversed = string.Concat(
            "<cp:version>1.2</cp:version>",
            "<dc:language>en-US</dc:language>",
            "<dc:identifier>ID-42</dc:identifier>",
            "<cp:contentStatus>Draft</cp:contentStatus>",
            "<cp:category>Reports</cp:category>",
            "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">2021-06-07T08:09:10Z</dcterms:modified>",
            "<dcterms:created xsi:type=\"dcterms:W3CDTF\">2019-01-02T03:04:05Z</dcterms:created>",
            "<cp:lastPrinted>2020-02-03T04:05:06Z</cp:lastPrinted>",
            "<cp:revision>7</cp:revision>",
            "<cp:lastModifiedBy>Grace Hopper</cp:lastModifiedBy>",
            "<dc:description>Draft for the board</dc:description>",
            "<cp:keywords>q3; budget</cp:keywords>",
            "<dc:creator>Ada Lovelace</dc:creator>",
            "<dc:subject>Finance</dc:subject>",
            "<dc:title>Quarterly review</dc:title>");

        CorePropertiesData data = Read(Doc(reversed));

        Assert.AreEqual(Written(Full()), Written(data));
    }

    [TestMethod]
    public void Read_IsByNamespaceNotPrefix()
    {
        string xml = "<?xml version=\"1.0\"?><x:coreProperties xmlns:x=\"" + Cp + "\" xmlns:t=\"" + Dc + "\" xmlns:d=\"" + DcTerms + "\">"
            + "<t:title>Prefixed differently</t:title><x:keywords>k</x:keywords><d:created>2018-05-06</d:created></x:coreProperties>";

        CorePropertiesData data = Read(xml);

        Assert.AreEqual("Prefixed differently", data.Title);
        Assert.AreEqual("k", data.Keywords);
        Assert.AreEqual(W3cPrecision.Date, data.Created!.Value.Precision);
    }

    [TestMethod]
    public void Read_ElementInTheWrongNamespace_IsUnknownNotAProperty()
    {
        // dc:keywords and cp:title are not elements of the schema; they are other elements and are kept.
        CorePropertiesData data = Read(Doc("<dc:keywords>not a keyword</dc:keywords><cp:title>not a title</cp:title>"));

        Assert.IsNull(data.Keywords);
        Assert.IsNull(data.Title);
        Assert.HasCount(2, data.PreservedElements);
    }

    [TestMethod]
    public void Read_TextIsKeptAsWritten_EmptyIsEmptyAndAbsentIsNull()
    {
        CorePropertiesData data = Read(Doc("<dc:title>  spaced \n and lined  </dc:title><dc:subject/><dc:creator></dc:creator><dc:description><![CDATA[a < b & c]]></dc:description>"));

        Assert.AreEqual("  spaced \n and lined  ", data.Title);
        Assert.AreEqual(string.Empty, data.Subject);
        Assert.AreEqual(string.Empty, data.Creator);
        Assert.AreEqual("a < b & c", data.Description);
        Assert.IsNull(data.Keywords);
    }

    [TestMethod]
    public void Read_ChildElementInsideTextElement_IsIgnored()
    {
        CorePropertiesData data = Read(Doc("<dc:title>a<b>hidden</b>c</dc:title>"));

        Assert.AreEqual("ac", data.Title);
    }

    [TestMethod]
    public void Read_RepeatedElement_FirstWins()
    {
        CorePropertiesData data = Read(Doc("<dc:title>first</dc:title><dc:title>second</dc:title>"));

        Assert.AreEqual("first", data.Title);
        Assert.IsEmpty(data.PreservedElements);
    }

    [TestMethod]
    public void Read_XmlLang_IsKeptPerElement()
    {
        CorePropertiesData data = Read(Doc("<dc:title xml:lang=\"de-DE\">Quartalsbericht</dc:title><dc:subject>Finanzen</dc:subject><cp:category xml:lang=\"fr\">Rapports</cp:category>"));

        Assert.AreEqual("Quartalsbericht", data.Title);
        Assert.HasCount(2, data.ElementLanguages);
        Assert.AreEqual("de-DE", data.ElementLanguages["title"]);
        Assert.AreEqual("fr", data.ElementLanguages["category"]);
        Assert.IsFalse(data.ElementLanguages.ContainsKey("subject"));
    }

    [TestMethod]
    public void Read_WrongRoot_GivesNoPropertiesAndReadsNothingMore()
    {
        var sink = new CollectingDiagnosticsSink();

        CorePropertiesData data = Read("<cp:properties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\"><dc:title>x</dc:title></cp:properties>", sink);

        Assert.IsNull(data.Title);
        Assert.IsEmpty(data.PreservedElements);
    }

    [TestMethod]
    public void Read_MalformedXml_Throws()
    {
        Assert.ThrowsExactly<XmlException>(static () => Read(Doc("<dc:title>open")));
    }

    [TestMethod]
    [DataRow("<xmlns:y>1</xmlns:y>", DisplayName = "an element of the reserved prefix with text")]
    [DataRow("<xmlns:y/>", DisplayName = "an empty element of the reserved prefix")]
    [DataRow("<x:a xmlns:x=\"urn:x\"><xmlns:y/></x:a>", DisplayName = "an element of the reserved prefix inside an unknown element")]
    public void Read_PreservedElementWithTheReservedPrefix_FailsAsACorruptDocumentWithPs0610(string element)
    {
        // The XML reader accepts the name and the writer that copies an unknown element for PreservedElements refuses it with an ArgumentException:
        // damaged input is a corrupt document, never a raw framework exception.
        var sink = new CollectingDiagnosticsSink();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Doc("<dc:title>x</dc:title>\n" + element), sink));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual("/docProps/core.xml", exception.Location?.PartName);
        Assert.AreEqual(3, exception.Location?.Line);
        Assert.IsNotNull(exception.Location?.Column);
        Assert.IsNotNull(exception.InnerException, "The refusal of the writer is kept as the cause.");
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0610", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual("/docProps/core.xml", diagnostic.Location?.PartName);
    }

    // ------------------------------------------------------------------ W3CDTF dates

    [TestMethod]
    [DataRow("2020", W3cPrecision.Year)]
    [DataRow("2020-07", W3cPrecision.YearMonth)]
    [DataRow("2020-07-09", W3cPrecision.Date)]
    [DataRow("2020-07-09T10:11Z", W3cPrecision.Minutes)]
    [DataRow("2020-07-09T10:11:12Z", W3cPrecision.Seconds)]
    [DataRow("2020-07-09T10:11:12.345Z", W3cPrecision.FractionalSeconds)]
    [DataRow("2020-07-09T10:11:12+05:30", W3cPrecision.Seconds)]
    [DataRow("2020-07-09T10:11:12", W3cPrecision.Seconds)]
    public void Read_DatePrecisionAndOffset_AreKeptAndWrittenBackUnchanged(string text, W3cPrecision precision)
    {
        var sink = new CollectingDiagnosticsSink();

        CorePropertiesData data = Read(Doc("<dcterms:created xsi:type=\"dcterms:W3CDTF\">" + text + "</dcterms:created><dcterms:modified>" + text + "</dcterms:modified>"), sink);

        Assert.AreEqual(precision, data.Created!.Value.Precision);
        Assert.AreEqual(precision, data.Modified!.Value.Precision);
        Assert.IsEmpty(sink.Diagnostics);
        Assert.AreEqual(
            Declaration + RootOpen + "<dcterms:created xsi:type=\"dcterms:W3CDTF\">" + text + "</dcterms:created><dcterms:modified xsi:type=\"dcterms:W3CDTF\">" + text + "</dcterms:modified></cp:coreProperties>",
            Written(data));
    }

    [TestMethod]
    public void Read_OffsetDate_KeepsItsOffset()
    {
        CorePropertiesData data = Read(Doc("<dcterms:created>2020-07-09T10:11:12+05:30</dcterms:created>"));

        Assert.AreEqual(new DateTimeOffset(2020, 7, 9, 10, 11, 12, new TimeSpan(5, 30, 0)), data.Created!.Value.Value);
        Assert.IsTrue(data.Created.Value.HasOffset);
    }

    [TestMethod]
    public void Read_LastPrintedAsDateTime_IsReadWithoutXsiType()
    {
        CorePropertiesData data = Read(Doc("<cp:lastPrinted>2011-11-11T11:11:11Z</cp:lastPrinted>"));

        Assert.AreEqual(new DateTimeOffset(2011, 11, 11, 11, 11, 11, TimeSpan.Zero), data.LastPrinted!.Value.Value);
    }

    [TestMethod]
    public void Read_DateThatIsNotADateTime_IsDroppedWithPS0416()
    {
        var sink = new CollectingDiagnosticsSink();

        CorePropertiesData data = Read(Doc("<dcterms:created>yesterday</dcterms:created><dcterms:modified>2021-02-30T00:00:00Z</dcterms:modified><cp:lastPrinted>2020-01-01 10:00:00</cp:lastPrinted>"), sink);

        Assert.IsNull(data.Created);
        Assert.IsNull(data.Modified);
        Assert.IsNull(data.LastPrinted);
        AssertCodes(sink, "PS0416", "PS0416", "PS0416");
    }

    [TestMethod]
    public void Read_EmptyDate_IsAbsentWithoutADiagnostic()
    {
        var sink = new CollectingDiagnosticsSink();

        CorePropertiesData data = Read(Doc("<dcterms:created> </dcterms:created><dcterms:modified/>"), sink);

        Assert.IsNull(data.Created);
        Assert.IsNull(data.Modified);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_DateWithMoreThanSevenFractionDigits_IsRoundedWithPS0413()
    {
        var sink = new CollectingDiagnosticsSink();

        CorePropertiesData data = Read(Doc("<dcterms:created>2020-07-09T10:11:12.123456789Z</dcterms:created>"), sink);

        Assert.AreEqual(new DateTimeOffset(2020, 7, 9, 10, 11, 12, TimeSpan.Zero).AddTicks(1234568), data.Created!.Value.Value);
        AssertCodes(sink, "PS0413");
    }

    // ------------------------------------------------------------------ FR-PKG-203: unknown elements

    [TestMethod]
    public void Read_UnknownElement_IsKeptAsASelfContainedFragment()
    {
        CorePropertiesData data = Read(Doc(
            "<dc:title>T</dc:title>"
            + "<dc:rights>All rights reserved</dc:rights>"
            + "<x:custom xmlns:x=\"urn:example:x\" x:flag=\"1\"><x:inner>text &amp; more</x:inner><!--note--></x:custom>"
            + "<dcmitype:Collection/>"));

        Assert.AreEqual("T", data.Title);
        Assert.HasCount(3, data.PreservedElements);
        Assert.AreEqual("<dc:rights xmlns:dc=\"" + Dc + "\">All rights reserved</dc:rights>", data.PreservedElements[0]);
        Assert.AreEqual("<x:custom xmlns:x=\"urn:example:x\" x:flag=\"1\"><x:inner>text &amp; more</x:inner><!--note--></x:custom>", data.PreservedElements[1]);
        Assert.AreEqual("<dcmitype:Collection xmlns:dcmitype=\"" + DcType + "\" />", data.PreservedElements[2]);
    }

    [TestMethod]
    public void Write_PreservedElements_AreWrittenAfterTheKnownOnesInDocumentOrder()
    {
        string xml = Doc(
            "<dc:rights>All rights reserved</dc:rights>"
            + "<dc:title>T</dc:title>"
            + "<x:custom xmlns:x=\"urn:example:x\" x:flag=\"1\"><x:inner>text &amp; more</x:inner></x:custom>"
            + "<cp:version>2</cp:version>");

        string written = Written(Read(xml));

        Assert.AreEqual(
            Declaration + RootOpen
            + "<dc:title>T</dc:title><cp:version>2</cp:version>"
            + "<dc:rights>All rights reserved</dc:rights>"
            + "<x:custom xmlns:x=\"urn:example:x\" x:flag=\"1\"><x:inner>text &amp; more</x:inner></x:custom>"
            + "</cp:coreProperties>",
            written);
    }

    [TestMethod]
    public void Write_PreservedElementThatRedeclaresAPrefix_KeepsItsOwnBinding()
    {
        var data = new CorePropertiesData { PreservedElements = ["<dc:thing xmlns:dc=\"urn:other\">v</dc:thing>"] };

        string written = Written(data);

        Assert.IsTrue(written.EndsWith("<dc:thing xmlns:dc=\"urn:other\">v</dc:thing></cp:coreProperties>", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void Write_PreservedElementThatIsNotXml_ThrowsAndWritesNothing()
    {
        using var output = new MemoryStream();
        var broken = new CorePropertiesData { Title = "T", PreservedElements = ["<a><b></a>"] };
        var text = new CorePropertiesData { Title = "T", PreservedElements = ["just text"] };
        var dtd = new CorePropertiesData { Title = "T", PreservedElements = ["<!DOCTYPE a [<!ENTITY e \"x\">]><a>&e;</a>"] };

        Assert.ThrowsExactly<ArgumentException>(() => CorePropertiesCodec.Write(broken, output));
        Assert.ThrowsExactly<ArgumentException>(() => CorePropertiesCodec.Write(text, output));
        Assert.ThrowsExactly<ArgumentException>(() => CorePropertiesCodec.Write(dtd, output));
        Assert.AreEqual(0, output.Length);
    }

    // ------------------------------------------------------------------ FR-PKG-204: forbidden markup

    [TestMethod]
    public void Read_MarkupCompatibilityAttributes_AreReportedIgnoredAndNotWritten()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = "<?xml version=\"1.0\"?><cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"foo\">"
            + "<dc:title mc:MustUnderstand=\"x\">T</dc:title>"
            + "<z:extra xmlns:z=\"urn:z\" mc:ProcessContent=\"y\" z:keep=\"1\"/></cp:coreProperties>";

        CorePropertiesData data = Read(xml, sink);

        Assert.AreEqual("T", data.Title);
        AssertCodes(sink, "PS0640", "PS0640", "PS0640");
        Assert.AreEqual("<z:extra xmlns:z=\"urn:z\" z:keep=\"1\" />", data.PreservedElements.Single());
        string written = Written(data);
        Assert.IsFalse(written.Contains("mc:", StringComparison.Ordinal), written);
        Assert.IsFalse(written.Contains(Mc, StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void Read_MarkupCompatibilityElement_IsReportedAndDroppedWithItsContent()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = "<?xml version=\"1.0\"?><cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:mc=\"" + Mc + "\">"
            + "<mc:AlternateContent><mc:Choice Requires=\"x\"><dc:title>inside</dc:title></mc:Choice></mc:AlternateContent>"
            + "<dc:subject>S</dc:subject></cp:coreProperties>";

        CorePropertiesData data = Read(xml, sink);

        Assert.IsNull(data.Title);
        Assert.AreEqual("S", data.Subject);
        Assert.IsEmpty(data.PreservedElements);
        AssertCodes(sink, "PS0640");
    }

    [TestMethod]
    public void Write_PreservedElementWithMarkupCompatibility_IsStripped()
    {
        var data = new CorePropertiesData
        {
            PreservedElements =
            [
                "<x:a xmlns:x=\"urn:x\" xmlns:mc=\"" + Mc + "\" mc:Ignorable=\"x\"><mc:AlternateContent/></x:a>",
                "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"/>",
            ],
        };

        string written = Written(data);

        Assert.IsTrue(written.EndsWith("<x:a xmlns:x=\"urn:x\" xmlns:mc=\"" + Mc + "\"><mc:AlternateContent /></x:a></cp:coreProperties>", StringComparison.Ordinal), written);
        Assert.IsFalse(written.Contains("Ignorable", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void Read_DocumentTypeDeclaration_IsReportedAndIgnored()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = "<?xml version=\"1.0\"?><!DOCTYPE cp:coreProperties SYSTEM \"http://127.0.0.1:1/never-fetched.dtd\">"
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\"><dc:title>T</dc:title></cp:coreProperties>";

        CorePropertiesData data = Read(xml, sink);

        Assert.AreEqual("T", data.Title);
        AssertCodes(sink, "PS0640");
        Assert.IsFalse(Written(data).Contains("DOCTYPE", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Read_InternalEntityDeclaration_IsNotExpanded()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = "<?xml version=\"1.0\"?><!DOCTYPE cp:coreProperties [<!ENTITY big \"AAAAAAAAAA\">]>"
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\"><dc:title>&big;</dc:title></cp:coreProperties>";

        Assert.ThrowsExactly<XmlException>(() => Read(xml, sink));
        AssertCodes(sink, "PS0640");
    }

    // ------------------------------------------------------------------ FR-PKG-205, SR-PKG-006, SR-PKG-007: writing

    [TestMethod]
    public void Write_AllProperties_GivesTheGoldenPart()
    {
        string expected = Declaration + RootOpen + FullBody + "</cp:coreProperties>";

        Assert.AreEqual(expected, Written(Full()));
    }

    [TestMethod]
    public void Write_NoProperties_GivesTheRootWithTheFivePrefixesInOrder()
    {
        string expected = Declaration
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:dcterms=\"" + DcTerms + "\" xmlns:dcmitype=\"" + DcType + "\" xmlns:xsi=\"" + Xsi + "\" />";

        Assert.AreEqual(expected, Written(new CorePropertiesData()));
    }

    [TestMethod]
    public void Write_OmitsAbsentProperties_AndKeepsTheSchemaOrder()
    {
        var data = new CorePropertiesData { Version = "3", Created = Utc(2000, 1, 1, 0, 0, 0), Title = "T", Keywords = "k" };

        string expected = Declaration + RootOpen
            + "<dc:title>T</dc:title><cp:keywords>k</cp:keywords>"
            + "<dcterms:created xsi:type=\"dcterms:W3CDTF\">2000-01-01T00:00:00Z</dcterms:created>"
            + "<cp:version>3</cp:version></cp:coreProperties>";
        Assert.AreEqual(expected, Written(data));
    }

    [TestMethod]
    public void Write_EmptyString_IsAnEmptyElementAndNullIsNone()
    {
        string written = Written(new CorePropertiesData { Title = string.Empty, Subject = null });

        Assert.AreEqual(Declaration + RootOpen + "<dc:title></dc:title></cp:coreProperties>", written);
    }

    [TestMethod]
    public void Write_TextIsEscaped_AndLineBreaksSurvive()
    {
        CorePropertiesData data = new() { Title = "a < b & \"c\" > d\r\ne\tf" };

        CorePropertiesData back = Read(Written(data));

        Assert.AreEqual(data.Title, back.Title);
        Assert.IsTrue(Written(data).Contains("a &lt; b &amp; \"c\" &gt; d&#xD;", StringComparison.Ordinal), Written(data));
    }

    [TestMethod]
    public void Write_XmlLang_IsWrittenOnThePresentElements()
    {
        var data = new CorePropertiesData
        {
            Title = "Quartalsbericht",
            Category = "Berichte",
            ElementLanguages = new Dictionary<string, string> { ["title"] = "de-DE", ["category"] = "de", ["keywords"] = "de" },
        };

        string expected = Declaration + RootOpen
            + "<dc:title xml:lang=\"de-DE\">Quartalsbericht</dc:title><cp:category xml:lang=\"de\">Berichte</cp:category></cp:coreProperties>";
        Assert.AreEqual(expected, Written(data));
    }

    [TestMethod]
    public void Write_ValueWithAnInvalidXmlCharacter_Throws()
    {
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => CorePropertiesCodec.Write(new CorePropertiesData { Title = "bad \u0001 char" }, output));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    public void Write_Arguments_AreChecked()
    {
        using var output = new MemoryStream();
        using var readOnly = new MemoryStream(new byte[1], writable: false);

        Assert.ThrowsExactly<ArgumentNullException>(() => CorePropertiesCodec.Write(null!, output));
        Assert.ThrowsExactly<ArgumentNullException>(static () => CorePropertiesCodec.Write(new CorePropertiesData(), null!));
        Assert.ThrowsExactly<ArgumentException>(() => CorePropertiesCodec.Write(new CorePropertiesData(), readOnly));
    }

    [TestMethod]
    public void Read_Arguments_AreChecked()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var input = new MemoryStream();

        Assert.ThrowsExactly<ArgumentNullException>(() => CorePropertiesCodec.Read(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => CorePropertiesCodec.Read(input, null!));
    }

    [TestMethod]
    public void ReadThenWrite_ValuesAsLoaded_GiveTheSameBytes()
    {
        // The part as PowerPoint writes it, with lastPrinted, an offset date and xml:lang: nothing is changed, so nothing differs (FR-PKG-205).
        string original = Declaration + RootOpen
            + "<dc:title xml:lang=\"en\">Deck</dc:title><dc:creator>A</dc:creator><cp:lastModifiedBy>B</cp:lastModifiedBy><cp:revision>12</cp:revision>"
            + "<cp:lastPrinted>2020-01-02T03:04:05.5Z</cp:lastPrinted>"
            + "<dcterms:created xsi:type=\"dcterms:W3CDTF\">2019-12-31T23:30:00+01:00</dcterms:created>"
            + "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">2021-02</dcterms:modified></cp:coreProperties>";

        Assert.AreEqual(original, Written(Read(original)));
    }

    [TestMethod]
    public void ReadThenWrite_ChangingOneValue_ChangesOnlyIt()
    {
        string original = Declaration + RootOpen
            + "<dc:title>Old</dc:title><dcterms:created xsi:type=\"dcterms:W3CDTF\">2019-12-31T23:30:00+01:00</dcterms:created>"
            + "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">2021-02-03T04:05:06Z</dcterms:modified></cp:coreProperties>";

        CorePropertiesData changed = Read(original) with { Title = "New" };

        string expected = original.Replace("Old", "New", StringComparison.Ordinal);
        Assert.AreEqual(expected, Written(changed));
    }

    [TestMethod]
    [DataRow("th-TH")]
    [DataRow("ar-SA")]
    [DataRow("fa-IR")]
    public void Write_IsTheSameInOtherCultures(string cultureName)
    {
        TestGlobalization.RequireCultureData();

        AssertSameOutputIn(CultureInfo.GetCultureInfo(cultureName));
    }

    [TestMethod]
    public void Write_IsTheSameUnderACultureWithOtherSymbols()
    {
        // Runs in the invariant-globalization configuration too: a modified clone of the invariant culture needs no culture data.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NegativeSign = "\u2212";
        culture.DateTimeFormat.DateSeparator = ".";
        culture.DateTimeFormat.TimeSeparator = "h";

        AssertSameOutputIn(culture);
    }

    private static void AssertSameOutputIn(CultureInfo culture)
    {
        CorePropertiesData data = Full() with { Created = Read(Doc("<dcterms:created>2020-07-09T10:11:12.5+05:30</dcterms:created>")).Created };
        CultureInfo before = CultureInfo.CurrentCulture;
        string expected = Written(data);
        try
        {
            CultureInfo.CurrentCulture = culture;
            Assert.AreEqual(expected, Written(data));
            Assert.AreEqual(expected, Written(Read(expected)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
    [TestMethod]
    public void Read_PartLongerThanTheXmlLimit_FailsWithTheLimitException()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = 200 };
        using var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(Doc(FullBody)));

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => CorePropertiesCodec.Read(input, scope, s_core));
    }
}
