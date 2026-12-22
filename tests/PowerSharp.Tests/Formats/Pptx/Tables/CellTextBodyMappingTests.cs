// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Tables.TableHarness;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>
/// Tests of the mapping of the <c>a:txBody</c> of a table cell to <see cref="TableCell.TextBody"/> and back (<see cref="CellTextBodyMapping"/>, T13.19.01, SR-TBL-008, SR-TBL-009,
/// FR-TBL-007): what is read, what is written, and that a table that was not edited is written as it was read, also for text with hyperlinks and unknown content. The markup is
/// written out here from <c>CT_TableCell</c> and <c>CT_TextBody</c> of ECMA-376 Part 1.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-008")]
[Requirement("SR-TBL-009")]
[Requirement("FR-TBL-007")]
[Requirement("FR-TBL-101")]
public sealed class CellTextBodyMappingTests
{
    private const string Url = "https://example.com/report";
    private const string Plain = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>Revenue</a:t></a:r></a:p></a:txBody>";
    private const string TwoParagraphs = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr lvl=\"1\" algn=\"r\"/><a:r><a:rPr lang=\"en-US\"/><a:t>Costs</a:t></a:r></a:p><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Net</a:t></a:r></a:p></a:txBody>";
    private const string Linked = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"><a:hlinkClick r:id=\"rId5\" tooltip=\"Open\"/></a:rPr><a:t>the report</a:t></a:r></a:p></a:txBody>";
    private const string ListStyled = "<a:txBody><a:bodyPr/><a:lstStyle><a:lvl1pPr marL=\"0\"><a:defRPr sz=\"2000\"/></a:lvl1pPr></a:lstStyle><a:p/></a:txBody>";

    private const string Unknown = "<a:txBody x:k=\"1\"><a:bodyPr/><a:lstStyle/><x:before/><a:p x:p=\"2\"><a:pPr algn=\"ctr\"/><a:r><a:rPr/><x:inRun/><a:t>a</a:t></a:r><a:br/>"
        + "<a:fld id=\"{11111111-2222-3333-4444-555555555555}\" type=\"slidenum\"><a:rPr lang=\"en-US\"/><a:t>1</a:t></a:fld><x:item/><a:endParaRPr lang=\"en-US\"/></a:p><x:after/></a:txBody>";

    private static CellTextBodyMapping NewMapping()
    {
        var relationships = new RelationshipCollection(PartName.Parse("/ppt/slides/slide1.xml"));
        _ = relationships.Add(HyperlinkMapper.HyperlinkRelationshipType, Url, TargetMode.External, "rId5");
        var host = new RelationshipHyperlinkHost(relationships);
        return new CellTextBodyMapping(host, host);
    }

    private static string Text(TextBody? body)
    {
        return TextBodyOwner.GetSummary(body) ?? string.Empty;
    }

    private static int BodiesIn(XElement frame)
    {
        return frame.Descendants(XName.Get("txBody", A)).Count();
    }

    // ---- Read ----

    [TestMethod]
    public void Read_GivesTheCellItsBody_AndKeepsNoPayload()
    {
        CellTextBodyMapping mapping = NewMapping();

        Reading reading = Read(Tbl(Grid(150, 150) + Row("<a:tc>" + Plain + "<a:tcPr/></a:tc>", "<a:tc>" + TwoParagraphs + "</a:tc>")), textBodies: mapping.Read);

        AssertCodes(reading);
        TableCell first = reading.Table[0, 0];
        Assert.IsNull(first.PreservedTextBody, "The body is in the model, not in preserved XML.");
        Assert.IsNotNull(first.TextBody);
        Assert.AreSame(first, first.TextBody.Owner);
        Assert.IsFalse(first.TextBody.IsLayoutDirty, "A body that was read is clean.");
        Assert.AreEqual("Revenue", Text(first.TextBody));
        var run = (Run)first.TextBody.Paragraphs[0].Items[0];
        Assert.AreEqual(true, run.Properties.Bold);
        TextBody second = reading.Table[0, 1].TextBody!;
        Assert.HasCount(2, second.Paragraphs);
        Assert.AreEqual(1, second.Paragraphs[0].Level);
        Assert.AreEqual("Costs Net", Text(second));
    }

    [TestMethod]
    public void Read_KeepsTheTextOfContinuationCells()
    {
        string merged = "<a:tc gridSpan=\"2\">" + Plain + "</a:tc><a:tc hMerge=\"1\">" + TwoParagraphs + "</a:tc>";

        Reading reading = Read(Tbl(Grid(150, 150) + Row(merged)), textBodies: NewMapping().Read);

        AssertCodes(reading);
        Assert.IsTrue(reading.Table[0, 1].MergeState.IsContinuation);
        Assert.AreEqual("Revenue", Text(reading.Table[0, 0].TextBody));
        Assert.AreEqual("Costs Net", Text(reading.Table[0, 1].TextBody));
    }

    [TestMethod]
    public void Read_Hyperlink_IsResolvedThroughTheRelationshipsOfThePart()
    {
        Reading reading = Read(Tbl(Grid(300) + Row("<a:tc>" + Linked + "</a:tc>")), textBodies: NewMapping().Read);

        var run = (Run)reading.Table[0, 0].TextBody!.Paragraphs[0].Items[0];
        Assert.AreEqual(Url, run.Properties.ClickHyperlink!.Url);
        Assert.AreEqual("Open", run.Properties.ClickHyperlink.Tooltip);
    }

    [TestMethod]
    public void Read_MissingBody_IsAnEmptyBodyInTheModel_AndRaisesPs1307()
    {
        Reading reading = Read(Tbl(Grid(2, 2) + Row("<a:tc/>", "<a:tc><a:tcPr/></a:tc>") + "<a:tr h=\"1\"/>"), textBodies: NewMapping().Read);

        Assert.IsGreaterThan(0, reading.CountOf("PS1307"));
        foreach (TableCell cell in reading.Table.Rows.SelectMany(static row => row.Cells))
        {
            Assert.IsNull(cell.PreservedTextBody);
            Assert.IsNotNull(cell.TextBody);
            Assert.HasCount(1, cell.TextBody.Paragraphs);
            Assert.IsEmpty(cell.TextBody.Paragraphs[0].Items);
            Assert.IsFalse(cell.TextBody.IsLayoutDirty);
        }
    }

    [TestMethod]
    public void Read_WithoutAHyperlinkHost_DeclinesTheBody_AndTheElementIsKept()
    {
        var mapping = new CellTextBodyMapping(readHost: null);
        string frame = Tbl(Grid(300) + Row("<a:tc>" + Plain + "</a:tc>"));

        Reading reading = Read(frame, textBodies: mapping.Read);

        Assert.IsNull(reading.Table[0, 0].TextBody);
        Assert.IsNotNull(reading.Table[0, 0].PreservedTextBody);
        AssertXml(Element(frame), Write(reading, mapping), "The declined body goes back verbatim.");
    }

    // ---- Write ----

    [TestMethod]
    [DataRow("plain", Plain)]
    [DataRow("two paragraphs", TwoParagraphs)]
    [DataRow("hyperlink", Linked)]
    [DataRow("list style", ListStyled)]
    [DataRow("unknown content", Unknown)]
    public void RoundTrip_AnUneditedTable_IsWrittenAsItWasRead(string name, string body)
    {
        CellTextBodyMapping mapping = NewMapping();
        string frame = Tbl(Grid(150, 150) + Row("<a:tc>" + body + "<a:tcPr marL=\"9\"/></a:tc>", "<a:tc>" + body + "</a:tc>"));
        Reading first = Read(frame, textBodies: mapping.Read);

        AssertXml(Element(frame), Write(first, mapping), name);

        Reading second = ReadPart(WritePart(first, out _, mapping), textBodies: NewMapping().Read);
        Assert.AreEqual(Text(first.Table[0, 0].TextBody), Text(second.Table[0, 0].TextBody), name);
        Assert.AreEqual(Text(first.Table[0, 1].TextBody), Text(second.Table[0, 1].TextBody), name);
    }

    [TestMethod]
    public void RoundTrip_MergedTable_KeepsTheTextOfEveryCell()
    {
        string frame = Tbl(
            Grid(1, 2)
            + "<a:tr h=\"2\"><a:tc rowSpan=\"2\" gridSpan=\"2\">" + Plain + "</a:tc><a:tc rowSpan=\"2\" hMerge=\"1\">" + TwoParagraphs + "</a:tc></a:tr>"
            + "<a:tr h=\"2\"><a:tc gridSpan=\"2\" vMerge=\"1\">" + Linked + "</a:tc><a:tc hMerge=\"1\" vMerge=\"1\">" + Unknown + "</a:tc></a:tr>");
        CellTextBodyMapping mapping = NewMapping();

        AssertXml(Element(frame), Write(Read(frame, textBodies: mapping.Read), mapping), "merged");
    }

    [TestMethod]
    public void RoundTrip_CellWithoutABody_IsWrittenWithOneEmptyParagraph()
    {
        CellTextBodyMapping mapping = NewMapping();

        XElement frame = Write(Read(Tbl(Grid(150, 150) + Row("<a:tc/>", "<a:tc><a:tcPr/></a:tc>")), textBodies: mapping.Read), mapping);

        AssertXml(Element(Row("<a:tc>" + EmptyBody + "</a:tc>", "<a:tc>" + EmptyBody + "<a:tcPr/></a:tc>")), Child(frame, "tr"), "FR-TBL-007");
    }

    [TestMethod]
    public void Write_AnEditedCell_ChangesOnlyThatCell()
    {
        CellTextBodyMapping mapping = NewMapping();
        Reading reading = Read(Tbl(Grid(150, 150) + Row("<a:tc>" + Plain + "</a:tc>", "<a:tc>" + Linked + "</a:tc>")), textBodies: mapping.Read);

        ((Run)reading.Table[0, 0].TextBody!.Paragraphs[0].Items[0]).Text = "Turnover";
        XElement frame = Write(reading, mapping);

        const string Edited = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>Turnover</a:t></a:r></a:p></a:txBody>";
        AssertXml(Element(Row("<a:tc>" + Edited + "</a:tc>", "<a:tc>" + Linked + "</a:tc>")), Child(frame, "tr"), "Only the first cell changed");
    }

    [TestMethod]
    public void Write_ABodyMadeInTheModel_IsWritten()
    {
        var table = new Table([new Length(100)], [new Length(50)]);
        _ = table[0, 0].EnsureTextBody().Paragraphs[0].AppendRun("Made");

        XElement frame = Write(Attach(table), NewMapping());

        Assert.AreEqual(1, BodiesIn(frame));
        Assert.AreEqual("Made", string.Concat(frame.Descendants(XName.Get("t", A)).Select(static t => t.Value)));
    }

    [TestMethod]
    public void Write_ALinkWithoutAHyperlinkHost_IsRefused_AndAnUnlinkedBodyIsNot()
    {
        var table = new Table([new Length(100)], [new Length(50), new Length(50)]);
        _ = table[0, 0].EnsureTextBody().Paragraphs[0].AppendRun("plain");
        Run link = table[1, 0].EnsureTextBody().Paragraphs[0].AppendRun("link");
        link.Properties.ClickHyperlink = Hyperlink.ToUrl(Url);
        var mapping = new CellTextBodyMapping(readHost: null);

        Reading linked = Attach(table);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => WritePart(linked, out _, mapping));

        link.Properties.ClickHyperlink = null;
        XElement frame = Write(linked, mapping);
        Assert.AreEqual(2, BodiesIn(frame));
    }

    [TestMethod]
    public void Write_ABodyOfTheModel_TakesThePlaceOfTheKeptElement()
    {
        var mapping = new CellTextBodyMapping(readHost: null);
        Reading reading = Read(Tbl(Grid(300) + Row("<a:tc>" + Plain + "<a:tcPr/></a:tc>")), textBodies: mapping.Read);

        _ = reading.Table[0, 0].EnsureTextBody().Paragraphs[0].AppendRun("Own");
        XElement frame = Write(reading, new CellTextBodyMapping(readHost: null));

        Assert.AreEqual(1, BodiesIn(frame), "The body of the model replaced the kept element.");
        Assert.AreEqual("Own", string.Concat(frame.Descendants(XName.Get("t", A)).Select(static t => t.Value)));
    }
}
