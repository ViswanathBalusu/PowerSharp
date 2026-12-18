// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the mapper of the core properties part (<see cref="CorePropertiesMapper"/>, T07.17.01, SR-DOM-060, SR-DOM-061): every element is read and written,
/// the dates accept every W3CDTF precision and offset and are written in UTC to whole seconds with <c>xsi:type</c>, absent elements stay absent, unknown elements
/// are kept. The expected dates are written out from the text of the vectors, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-060")]
[Requirement("SR-DOM-061")]
public sealed class CorePropertiesMapperTests
{
    private const string Cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string Dc = "http://purl.org/dc/elements/1.1/";
    private const string DcTerms = "http://purl.org/dc/terms/";
    private const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    private static readonly XNamespace s_cp = Cp;
    private static readonly XNamespace s_dc = Dc;
    private static readonly XNamespace s_dcTerms = DcTerms;
    private static readonly XNamespace s_xsi = Xsi;

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Part(string children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:dcterms=\"" + DcTerms
            + "\" xmlns:dcmitype=\"http://purl.org/dc/dcmitype/\" xmlns:xsi=\"" + Xsi + "\">" + children + "</cp:coreProperties>";
    }

    private static CoreProperties Read(string xml, RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        CoreProperties target = new DocumentProperties().Core;
        CorePropertiesMapper.Read(stream, scope, null, target);
        return target;
    }

    private static CoreProperties ReadDate(string element, string text)
    {
        return Read(Part("<dcterms:" + element + " xsi:type=\"dcterms:W3CDTF\">" + text + "</dcterms:" + element + ">"));
    }

    private static string Write(CoreProperties source)
    {
        using var stream = new MemoryStream();
        CorePropertiesMapper.Write(source, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static XElement Root(CoreProperties source)
    {
        return XDocument.Parse(Write(source)).Root!;
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_EveryElementOfThePart_FillsItsProperty()
    {
        CoreProperties core = Read(Part(
            "<dc:title>Quarterly review</dc:title><dc:subject>Finance</dc:subject><dc:creator>Ada</dc:creator><cp:keywords>q3, plan</cp:keywords>"
            + "<dc:description>Draft for the board</dc:description><cp:lastModifiedBy>Grace</cp:lastModifiedBy><cp:revision>7</cp:revision>"
            + "<cp:lastPrinted>2020-05-06T07:08:09Z</cp:lastPrinted>"
            + "<dcterms:created xsi:type=\"dcterms:W3CDTF\">2019-01-02T03:04:05Z</dcterms:created>"
            + "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">2021-12-13T14:15:16Z</dcterms:modified>"
            + "<cp:category>Reports</cp:category><cp:contentStatus>Final</cp:contentStatus><cp:contentType>Presentation</cp:contentType>"
            + "<dc:identifier>id-42</dc:identifier><dc:language>en-US</dc:language><cp:version>1.2</cp:version>"));

        Assert.AreEqual("Quarterly review", core.Title);
        Assert.AreEqual("Finance", core.Subject);
        Assert.AreEqual("Ada", core.Creator);
        Assert.AreEqual("q3, plan", core.Keywords);
        Assert.AreEqual("Draft for the board", core.Description);
        Assert.AreEqual("Grace", core.LastModifiedBy);
        Assert.AreEqual("7", core.Revision);
        Assert.AreEqual(new DateTimeOffset(2020, 5, 6, 7, 8, 9, TimeSpan.Zero), core.LastPrinted);
        Assert.AreEqual(new DateTimeOffset(2019, 1, 2, 3, 4, 5, TimeSpan.Zero), core.Created);
        Assert.AreEqual(new DateTimeOffset(2021, 12, 13, 14, 15, 16, TimeSpan.Zero), core.Modified);
        Assert.AreEqual("Reports", core.Category);
        Assert.AreEqual("Final", core.ContentStatus);
        Assert.AreEqual("Presentation", core.ContentType);
        Assert.AreEqual("id-42", core.Identifier);
        Assert.AreEqual("en-US", core.Language);
        Assert.AreEqual("1.2", core.Version);
        Assert.AreEqual(0, core.Preserved.Count, "Every element of the part is known, so nothing is preserved.");
    }

    [TestMethod]
    public void Read_AbsentElements_LeaveThePropertiesNull()
    {
        CoreProperties core = Read(Part("<dc:title>Only a title</dc:title>"));

        Assert.AreEqual("Only a title", core.Title);
        Assert.IsNull(core.Subject);
        Assert.IsNull(core.Creator);
        Assert.IsNull(core.Keywords);
        Assert.IsNull(core.Description);
        Assert.IsNull(core.LastModifiedBy);
        Assert.IsNull(core.Revision);
        Assert.IsNull(core.LastPrinted);
        Assert.IsNull(core.Created);
        Assert.IsNull(core.Modified);
        Assert.IsNull(core.Category);
        Assert.IsNull(core.ContentStatus);
        Assert.IsNull(core.ContentType);
        Assert.IsNull(core.Identifier);
        Assert.IsNull(core.Language);
        Assert.IsNull(core.Version);
    }

    [TestMethod]
    public void Read_EmptyElement_IsTheEmptyString()
    {
        CoreProperties core = Read(Part("<dc:title/><cp:keywords></cp:keywords>"));

        Assert.AreEqual(string.Empty, core.Title);
        Assert.AreEqual(string.Empty, core.Keywords);
        Assert.IsNull(core.Subject);
    }

    [TestMethod]
    public void Read_PartWithoutChildren_ChangesNothing()
    {
        CoreProperties core = Read(Part(string.Empty));

        Assert.IsNull(core.Title);
        Assert.IsNull(core.Created);
    }

    // The precision of the text does not matter to the model: the missing parts are the first of the period, and a text without a designator is read as UTC.
    [TestMethod]
    [DataRow("2021", 2021, 1, 1, 0, 0, 0, 0, 0L)]
    [DataRow("2021-03", 2021, 3, 1, 0, 0, 0, 0, 0L)]
    [DataRow("2021-03-04", 2021, 3, 4, 0, 0, 0, 0, 0L)]
    [DataRow("2021-03-04T05:06", 2021, 3, 4, 5, 6, 0, 0, 0L)]
    [DataRow("2021-03-04T05:06:07", 2021, 3, 4, 5, 6, 7, 0, 0L)]
    [DataRow("2021-03-04T05:06:07Z", 2021, 3, 4, 5, 6, 7, 0, 0L)]
    [DataRow("2021-03-04T05:06Z", 2021, 3, 4, 5, 6, 0, 0, 0L)]
    [DataRow("2021-03-04T05:06:07.5Z", 2021, 3, 4, 5, 6, 7, 0, 5_000_000L)]
    [DataRow("2021-03-04T05:06:07.1234567Z", 2021, 3, 4, 5, 6, 7, 0, 1_234_567L)]
    [DataRow("2021-03-04T05:06:07+02:00", 2021, 3, 4, 5, 6, 7, 120, 0L)]
    [DataRow("2021-03-04T05:06:07-05:30", 2021, 3, 4, 5, 6, 7, -330, 0L)]
    [DataRow("2021-03-04T05:06+01:00", 2021, 3, 4, 5, 6, 0, 60, 0L)]
    [DataRow("2021-03-04+01:00", 2021, 3, 4, 0, 0, 0, 60, 0L)]
    public void Read_W3cdtfPrecisionAndOffset_GivesTheDate(string text, int year, int month, int day, int hour, int minute, int second, int offsetMinutes, long fractionTicks)
    {
        DateTimeOffset expected = new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.FromMinutes(offsetMinutes)).AddTicks(fractionTicks);

        Assert.AreEqual(expected, ReadDate("created", text).Created);
        Assert.AreEqual(expected, ReadDate("modified", text).Modified);
        Assert.AreEqual(TimeSpan.FromMinutes(offsetMinutes), ReadDate("created", text).Created!.Value.Offset);
    }

    [TestMethod]
    public void Read_LastPrintedWithoutType_IsADate()
    {
        CoreProperties core = Read(Part("<cp:lastPrinted>2018-02-03T04:05:06Z</cp:lastPrinted>"));

        Assert.AreEqual(new DateTimeOffset(2018, 2, 3, 4, 5, 6, TimeSpan.Zero), core.LastPrinted);
    }

    [TestMethod]
    public void Read_DateThatIsNotW3cdtf_IsDroppedAndTheRestIsRead()
    {
        CoreProperties core = Read(Part("<dcterms:created xsi:type=\"dcterms:W3CDTF\">yesterday</dcterms:created><dc:title>Kept</dc:title>"));

        Assert.IsNull(core.Created);
        Assert.AreEqual("Kept", core.Title);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_EveryProperty_GivesTheElementsInSchemaOrder()
    {
        CoreProperties core = new DocumentProperties().Core;
        core.Title = "T";
        core.Subject = "S";
        core.Creator = "C";
        core.Keywords = "K";
        core.Description = "D";
        core.LastModifiedBy = "M";
        core.Revision = "3";
        core.LastPrinted = new DateTimeOffset(2020, 5, 6, 7, 8, 9, TimeSpan.Zero);
        core.Created = new DateTimeOffset(2019, 1, 2, 3, 4, 5, TimeSpan.Zero);
        core.Modified = new DateTimeOffset(2021, 12, 13, 14, 15, 16, TimeSpan.Zero);
        core.Category = "Cat";
        core.ContentStatus = "Draft";
        core.ContentType = "Deck";
        core.Identifier = "ID";
        core.Language = "de-DE";
        core.Version = "9";

        XElement root = Root(core);

        Assert.AreEqual(s_cp + "coreProperties", root.Name);
        string[] names = [.. root.Elements().Select(static element => element.Name.LocalName)];
        string[] expected = ["title", "subject", "creator", "keywords", "description", "lastModifiedBy", "revision", "lastPrinted", "created", "modified", "category", "contentStatus", "identifier", "language", "version", "contentType"];
        CollectionAssert.AreEqual(expected, names);
        Assert.AreEqual("T", (string?)root.Element(s_dc + "title"));
        Assert.AreEqual("Cat", (string?)root.Element(s_cp + "category"));
        Assert.AreEqual("Deck", (string?)root.Element(s_cp + "contentType"));
        Assert.AreEqual("2020-05-06T07:08:09Z", (string?)root.Element(s_cp + "lastPrinted"));
    }

    [TestMethod]
    public void Write_CreatedAndModified_AreTypedW3cdtfInUtcWholeSeconds()
    {
        CoreProperties core = new DocumentProperties().Core;
        core.Created = new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)).AddTicks(1_234_567);
        core.Modified = new DateTimeOffset(2021, 3, 4, 23, 30, 0, TimeSpan.FromHours(-5));
        core.LastPrinted = new DateTimeOffset(2021, 3, 4, 1, 0, 0, TimeSpan.FromHours(3));

        XElement root = Root(core);

        XElement created = root.Element(s_dcTerms + "created")!;
        Assert.AreEqual("2021-03-04T03:06:07Z", created.Value);
        Assert.AreEqual("dcterms:W3CDTF", (string?)created.Attribute(s_xsi + "type"));
        XElement modified = root.Element(s_dcTerms + "modified")!;
        Assert.AreEqual("2021-03-05T04:30:00Z", modified.Value);
        Assert.AreEqual("dcterms:W3CDTF", (string?)modified.Attribute(s_xsi + "type"));
        XElement printed = root.Element(s_cp + "lastPrinted")!;
        Assert.AreEqual("2021-03-03T22:00:00Z", printed.Value);
        Assert.IsNull(printed.Attribute(s_xsi + "type"));
    }

    [TestMethod]
    public void Write_NullProperties_AreNotWritten()
    {
        CoreProperties core = new DocumentProperties().Core;
        core.Title = "Only";
        core.Subject = string.Empty;

        XElement root = Root(core);

        Assert.AreEqual(2, root.Elements().Count());
        Assert.AreEqual("Only", (string?)root.Element(s_dc + "title"));
        Assert.IsNotNull(root.Element(s_dc + "subject"));
        Assert.AreEqual(string.Empty, root.Element(s_dc + "subject")!.Value);
    }

    [TestMethod]
    public void Write_NothingSet_GivesAnEmptyRoot()
    {
        XElement root = Root(new DocumentProperties().Core);

        Assert.AreEqual(s_cp + "coreProperties", root.Name);
        Assert.IsFalse(root.HasElements);
    }

    // ---- round trips ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_ReadThenWriteThenRead_KeepsEveryValue()
    {
        CoreProperties first = Read(Part(
            "<dc:title>Round &amp; trip</dc:title><dc:creator>Ada</dc:creator><cp:revision>12</cp:revision>"
            + "<dcterms:created xsi:type=\"dcterms:W3CDTF\">2019-01-02T03:04:05+01:00</dcterms:created>"
            + "<dcterms:modified xsi:type=\"dcterms:W3CDTF\">2021-12-13T14:15:16Z</dcterms:modified><cp:contentType>Deck</cp:contentType>"));

        CoreProperties second = Read(Write(first));

        Assert.AreEqual("Round & trip", second.Title);
        Assert.AreEqual("Ada", second.Creator);
        Assert.AreEqual("12", second.Revision);
        Assert.AreEqual("Deck", second.ContentType);
        Assert.AreEqual(first.Created!.Value.UtcDateTime, second.Created!.Value.UtcDateTime, "The instant is kept; the offset is written as UTC.");
        Assert.AreEqual(TimeSpan.Zero, second.Created.Value.Offset);
        Assert.AreEqual(first.Modified, second.Modified);
    }

    [TestMethod]
    public void RoundTrip_UnknownElements_AreKeptAndWrittenBack()
    {
        string xml = Part("<dc:title>T</dc:title><x:custom xmlns:x=\"urn:example:x\" flag=\"1\"><x:inner>text</x:inner></x:custom><y:other xmlns:y=\"urn:example:y\"/>");

        CoreProperties core = Read(xml);

        Assert.AreEqual("T", core.Title);
        PreservedPayload[] kept = [.. core.Preserved];
        Assert.HasCount(2, kept);
        Assert.AreEqual("urn:example:x", kept[0].NamespaceUri);
        Assert.AreEqual("custom", kept[0].LocalName);
        Assert.AreEqual(PreservedAnchorKind.PartLevel, kept[0].Anchor.Kind);
        Assert.AreEqual("urn:example:y", kept[1].NamespaceUri);

        XElement root = Root(core);
        XNamespace x = "urn:example:x";
        XNamespace y = "urn:example:y";
        XElement custom = root.Element(x + "custom")!;
        Assert.AreEqual("1", (string?)custom.Attribute("flag"));
        Assert.AreEqual("text", (string?)custom.Element(x + "inner"));
        Assert.IsNotNull(root.Element(y + "other"));
        Assert.AreEqual("title", root.Elements().First().Name.LocalName, "Known elements come first, preserved ones after.");
    }

    [TestMethod]
    public void RoundTrip_CharactersThatXmlForbidsAndLookLikeEscapes_AreKept()
    {
        CoreProperties core = new DocumentProperties().Core;
        core.Title = "bell\u0007 and _x0041_ and tab\t";
        core.Keywords = "plain";

        CoreProperties again = Read(Write(core));

        Assert.AreEqual(core.Title, again.Title);
        Assert.AreEqual("plain", again.Keywords);
    }

    [TestMethod]
    public void Write_TwiceFromTheSameModel_GivesTheSameBytes()
    {
        CoreProperties core = new DocumentProperties().Core;
        core.Title = "Deterministic";
        core.Created = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);

        Assert.AreEqual(Write(core), Write(core));
    }

    [TestMethod]
    public void Read_TextOnTheCoreElementsIsNotTrimmed()
    {
        CoreProperties core = Read(Part("<dc:title>  spaced  </dc:title>"));

        Assert.AreEqual("  spaced  ", core.Title);
    }
}
