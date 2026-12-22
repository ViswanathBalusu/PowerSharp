// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Diffing;
using PowerSharp.Enhancements;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formats.Ppt.Writer.Losses;
using PowerSharp.Formatting;
using PowerSharp.Localization;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>
/// The text body of table cells (T13.19.01, FR-TBL-007, FR-TBL-101, FR-TXT-009): creation through <c>EnsureTextBody</c>, ownership, undo, cloning, the
/// ref step <c>cell:r{row}c{column}</c> with <c>/text</c> in both directions, merged areas, and one test per piece of code that looks for the text of a
/// page shape by shape, driven with real tables. Expected values are written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-007")]
[Requirement("FR-TBL-029")]
[Requirement("FR-TBL-101")]
[Requirement("FR-TXT-009")]
[Requirement("FR-TXT-010")]
public sealed class TableCellTextBodyTests
{
    private static readonly string[] s_expectedTexts = ["Quarterly results", "Second line", "Q3", "Revenue grew"];

    private static readonly Guid s_seed = new("3b9e1d57-c40a-4e82-8f16-a27d5c0e9b43");

    // ---- Fixtures ----

    private static Length[] Lengths(int count, long first)
    {
        var lengths = new Length[count];
        for (int i = 0; i < count; i++)
        {
            lengths[i] = new Length(first + i);
        }

        return lengths;
    }

    private static Table NewTable(int rows, int columns)
    {
        return new Table(Lengths(columns, 1000), Lengths(rows, 500));
    }

    private static Table AddTable(SlideBase page, int rows, int columns)
    {
        Table table = NewTable(rows, columns);
        page.Shapes.Shapes.Add(table);
        return table;
    }

    private static Run SetText(TableCell cell, string text)
    {
        return cell.EnsureTextBody().Paragraphs[0].AppendRun(text);
    }

    private static string CellRef(Slide slide, Table table, int row, int column)
    {
        return "slide:" + Id(slide.Id) + "/shape:" + Id(table.Id) + "/cell:r" + row.ToString(CultureInfo.InvariantCulture) + "c" + column.ToString(CultureInfo.InvariantCulture);
    }

    private static void DeleteColumn(Table table, int index)
    {
        using var batch = ChangeBatch.Begin(table);
        _ = table.Columns.DetachAt(index);
        foreach (TableRow row in table.Rows)
        {
            _ = row.CellList.DetachAt(index);
        }
    }

    // A 2 by 2 table whose second row is one merged area; the continuation cell holds text of its own.
    private static Table AddMergedTable(Slide slide)
    {
        Table table = AddTable(slide, 2, 2);
        SetText(table[0, 0], "Quarterly results");
        SetText(table[0, 1], "Q3");
        SetText(table[1, 0], "Revenue grew");
        SetText(table[1, 1], "hidden words here");
        MergeMap.SetArea(table, new TableRange(1, 0, 1, 2));
        return table;
    }

    // ---- The members ----

    [TestMethod]
    public void TextBody_IsNullForANewCell_AndReadingItCreatesNothing()
    {
        Presentation presentation = NewPresentation();
        Table table = AddTable(AddSlide(presentation), 1, 2);
        long version = presentation.Version;

        Assert.IsNull(table[0, 0].TextBody);
        Assert.IsNull(table[0, 0].TextBody);
        Assert.IsNull(((ITextBodyOwner)table[0, 1]).TextBody);

        Assert.AreEqual(version, presentation.Version);
        Assert.IsNull(table[0, 0].TextBody);
    }

    [TestMethod]
    public void EnsureTextBody_CreatesABodyWithOneEmptyParagraph_OwnedByTheCell_WithOneVersionIncrement()
    {
        Presentation presentation = NewPresentation();
        Table table = AddTable(AddSlide(presentation), 2, 2);
        TableCell cell = table[1, 1];
        long version = presentation.Version;

        TextBody body = cell.EnsureTextBody();

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreSame(body, cell.TextBody);
        Assert.AreSame(cell, body.Parent);
        Assert.AreSame(cell, body.Owner);
        Assert.AreSame(presentation, body.Presentation);
        Assert.HasCount(1, body.Paragraphs);
        Assert.IsEmpty(body.Paragraphs[0].Items);
        Assert.AreSame(body, cell.EnsureTextBody(), "A second call returns the same body.");
        Assert.AreEqual(version + 1, presentation.Version, "A second call changes nothing.");
        Assert.IsNull(table[0, 0].TextBody, "The other cells are not touched.");
    }

    [TestMethod]
    public void EnsureTextBody_WorksOnATableOutsideAPresentation_AndTheBodyJoinsThePresentationWithTheTable()
    {
        Table table = NewTable(1, 1);
        TextBody body = table[0, 0].EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("kept");

        Assert.IsNull(body.Presentation);

        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        slide.Shapes.Shapes.Add(table);

        Assert.AreSame(presentation, body.Presentation);
        Assert.AreEqual("kept", TextBodyOwner.GetSummary(table[0, 0].TextBody));
    }

    [TestMethod]
    public void EditingTheBody_IsVersionedThroughTheCell()
    {
        Presentation presentation = NewPresentation();
        TableCell cell = AddTable(AddSlide(presentation), 1, 1)[0, 0];
        TextBody body = cell.EnsureTextBody();
        long version = presentation.Version;

        _ = body.Paragraphs[0].AppendRun("Hello");

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsTrue(body.IsLayoutDirty);
    }

    // ---- Ownership ----

    [TestMethod]
    public void TheBodyOfOneCell_CannotBeGivenToAnotherCell()
    {
        Table table = AddTable(AddSlide(NewPresentation()), 1, 2);
        _ = SetText(table[0, 0], "one");
        TextBody body = table[0, 0].TextBody!;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => ((ITextBodyOwner)table[0, 1]).SetTextBody(body));

        StringAssert.Contains(exception.Message, "TextBody");
        Assert.IsNull(table[0, 1].TextBody);
        Assert.AreSame(table[0, 0], body.Owner);
    }

    [TestMethod]
    public void RemovingTheBody_DetachesIt_AndEnsureTextBodyCreatesANewOne()
    {
        TableCell cell = AddTable(AddSlide(NewPresentation()), 1, 1)[0, 0];
        _ = SetText(cell, "gone");
        TextBody old = cell.TextBody!;

        ((ITextBodyOwner)cell).SetTextBody(null);
        TextBody fresh = cell.EnsureTextBody();

        Assert.IsNull(old.Owner);
        Assert.AreNotSame(old, fresh);
        Assert.AreSame(cell, fresh.Owner);
        Assert.IsNull(TextBodyOwner.GetSummary(fresh));
    }

    [TestMethod]
    public void TheBodyOfACell_BelongsToTheCellWhereverTheTableGoes()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 1, 1);
        _ = SetText(table[0, 0], "moved");
        TextBody body = table[0, 0].TextBody!;

        Assert.IsTrue(slide.Shapes.Shapes.Remove(table));
        Assert.IsNull(body.Presentation);
        slide.Shapes.Shapes.Add(table);

        Assert.AreSame(body, table[0, 0].TextBody);
        Assert.AreSame(presentation, body.Presentation);
    }

    [TestMethod]
    public void EnsureTextBody_ReplacesTheKeptPayloadOfTheElement_InTheSameChange()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TableCell cell = AddTable(slide, 1, 1)[0, 0];
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "http://schemas.openxmlformats.org/drawingml/2006/main",
            "txBody",
            "<a:txBody xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:p/></a:txBody>",
            "a");
        cell.PreservedTextBody = payload;
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        TextBody body = cell.EnsureTextBody();

        Assert.IsNull(cell.PreservedTextBody, "The element would otherwise be written twice.");
        Assert.HasCount(1, history.ChangeSets);
        Assert.IsNotNull(history.Undo());
        Assert.IsNull(cell.TextBody);
        Assert.AreSame(payload, cell.PreservedTextBody);
        Assert.IsNotNull(history.Redo());
        Assert.AreSame(body, cell.TextBody);
        Assert.IsNull(cell.PreservedTextBody);
    }

    // ---- Undo ----

    [TestMethod]
    public void EnsureTextBody_IsOneUndoStep_AndRedoBringsBackTheSameBody()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TableCell cell = AddTable(slide, 1, 1)[0, 0];
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        var dump = new ModelStateDump();
        string before = dump.Dump(presentation);

        TextBody body = cell.EnsureTextBody();

        Assert.HasCount(1, history.ChangeSets);
        Assert.IsNotNull(history.Undo());
        Assert.IsNull(cell.TextBody, "One undo step removes the body that EnsureTextBody created.");
        Assert.IsNull(body.Owner);
        Assert.IsFalse(history.CanUndo);
        ModelStateDump.AssertSame(before, dump.Dump(presentation));
        Assert.IsNotNull(history.Redo());
        Assert.AreSame(body, cell.TextBody);
        Assert.AreSame(cell, body.Owner);
    }

    [TestMethod]
    public void DeletingAColumnAndUndoingIt_BringsTheSameTextBack()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 2, 3);
        Run run = SetText(table[1, 1], "Quarterly results");
        TextBody body = table[1, 1].TextBody!;
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        DeleteColumn(table, 1);
        Assert.IsNull(body.Presentation, "The body goes with its cell.");
        Assert.IsNotNull(history.Undo());

        Assert.AreSame(body, table[1, 1].TextBody);
        Assert.AreSame(run, body.Paragraphs[0].Items[0]);
        Assert.AreEqual("Quarterly results", run.Text);
        Assert.AreSame(presentation, body.Presentation);
    }

    [TestMethod]
    public void RemovingTheTableAndUndoingIt_BringsTheSameTextBack()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 1, 1);
        _ = SetText(table[0, 0], "Budget");
        TextBody body = table[0, 0].TextBody!;
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        Assert.IsTrue(slide.Shapes.Shapes.Remove(table));
        Assert.IsNotNull(history.Undo());

        Assert.AreSame(table, slide.Shapes.Shapes[0]);
        Assert.AreSame(body, table[0, 0].TextBody);
        Assert.AreEqual("Budget", TextBodyOwner.GetSummary(body));
    }

    [TestMethod]
    public void EditingTheText_IsUndoneWithoutLosingTheBody()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TableCell cell = AddTable(slide, 1, 1)[0, 0];
        _ = SetText(cell, "First");
        _ = slide.Comments;
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        _ = cell.TextBody!.AddParagraph("Second");
        Assert.HasCount(2, cell.TextBody.Paragraphs);
        Assert.IsNotNull(history.Undo());

        Assert.HasCount(1, cell.TextBody.Paragraphs);
        Assert.AreEqual("First", TextBodyOwner.GetSummary(cell.TextBody));
    }

    // ---- Clone ----

    [TestMethod]
    public void CloneOfACellBody_IsADetachedDeepCopy_ThatAnotherCellCanTake()
    {
        Presentation presentation = NewPresentation();
        Table table = AddTable(AddSlide(presentation), 1, 2);
        Run source = SetText(table[0, 0], "Total");
        source.Properties.Bold = true;
        _ = table[0, 0].TextBody!.AddParagraph("Net").Level = 1;

        TextBody copy = table[0, 0].TextBody!.Clone();
        ((ITextBodyOwner)table[0, 1]).SetTextBody(copy);
        source.Text = "Changed";

        Assert.AreSame(copy, table[0, 1].TextBody);
        Assert.AreSame(table[0, 1], copy.Owner);
        Assert.HasCount(2, copy.Paragraphs);
        var run = (Run)copy.Paragraphs[0].Items[0];
        Assert.AreNotSame(source, run);
        Assert.AreEqual("Total", run.Text, "Editing the source does not change the copy.");
        Assert.AreEqual(true, run.Properties.Bold);
        Assert.AreEqual(1, copy.Paragraphs[1].Level);
        Assert.AreEqual("Changed Net", TextBodyOwner.GetSummary(table[0, 0].TextBody));
        Assert.AreEqual("Total Net", TextBodyOwner.GetSummary(copy));
    }

    // ---- Merged areas ----

    [TestMethod]
    public void MergedArea_KeepsTheTextOfEveryCell_AndTheOriginIsTheOneThatShows()
    {
        Table table = AddMergedTable(AddSlide(NewPresentation()));

        Assert.AreSame(table[1, 0], table[1, 1].MergeOrigin);
        Assert.AreEqual("Revenue grew", TextBodyOwner.GetSummary(table[1, 0].TextBody));
        Assert.AreEqual("hidden words here", TextBodyOwner.GetSummary(table[1, 1].TextBody), "The text of a continuation cell is kept.");
        Assert.AreNotSame(table[1, 0].TextBody, table[1, 1].TextBody);
    }

    // ---- Refs ----

    [TestMethod]
    public void Refs_CellStep_ResolvesTheCellAndItsText_AndGivesTheRefBack()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 2, 3);
        _ = SetText(table[1, 2], "Total");
        _ = table[1, 2].TextBody!.AddParagraph("Net");
        string cellPath = CellRef(slide, table, 1, 2);

        RefResolution cell = ElementRef.Parse(cellPath).Resolve(presentation);
        RefResolution body = ElementRef.Parse(cellPath + "/text").Resolve(presentation);
        RefResolution run = ElementRef.Parse(cellPath + "/text/para:0/run:0").Resolve(presentation);

        Assert.IsTrue(cell.Succeeded, cell.Error?.Message);
        Assert.AreSame(table[1, 2], cell.Node);
        Assert.IsTrue(body.Succeeded, body.Error?.Message);
        Assert.AreSame(table[1, 2].TextBody, body.Node);
        Assert.IsTrue(run.Succeeded, run.Error?.Message);
        Assert.AreSame(table[1, 2].TextBody!.Paragraphs[0].Items[0], run.Node);
        Assert.AreEqual(cellPath, RefResolver.Default.Of(table[1, 2]).ToString());
        Assert.AreEqual(cellPath + "/text", RefResolver.Default.Of(table[1, 2].TextBody!).ToString());
        Assert.AreEqual(cellPath + "/text/para:1", RefResolver.Default.Of(table[1, 2].TextBody!.Paragraphs[1]).ToString());
        Assert.AreEqual(cellPath + "/text/para:0/run:0", RefResolver.Default.Of(table[1, 2].TextBody!.Paragraphs[0].Items[0]).ToString());
    }

    [TestMethod]
    public void Refs_TextRange_InACell_ResolvesToTheParagraphAndItsOffsets()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 1, 2);
        _ = SetText(table[0, 1], "Quarterly results");

        bool resolved = TextRefResolver.TryResolve(presentation, ElementRef.Parse(CellRef(slide, table, 0, 1) + "/text/para:0@10..17"), out TextRefTarget? target, out RefError? error);

        Assert.IsTrue(resolved, error?.Message);
        Assert.AreSame(table[0, 1].TextBody, target!.Body);
        Assert.AreSame(table[0, 1].TextBody!.Paragraphs[0], target.Paragraph);
    }

    [TestMethod]
    public void Refs_CellStep_OutOfRange_FailsWithTheSizeOfTheTable()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 2, 3);

        RefResolution row = ElementRef.Parse(CellRef(slide, table, 2, 0)).Resolve(presentation);
        RefResolution column = ElementRef.Parse(CellRef(slide, table, 0, 3)).Resolve(presentation);

        Assert.IsFalse(row.Succeeded);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, row.Error!.Reason);
        StringAssert.Contains(row.Error.Message, "The table has 2 rows; indices are 0 to 1.");
        Assert.IsFalse(column.Succeeded);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, column.Error!.Reason);
        StringAssert.Contains(column.Error.Message, "The table has 3 columns; indices are 0 to 2.");
    }

    [TestMethod]
    public void Refs_CellStep_UnderAShapeThatIsNotATable_IsNotApplicable()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);

        RefResolution result = ElementRef.Parse("slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/cell:r0c0").Resolve(presentation);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(RefErrorReason.StepNotApplicable, result.Error!.Reason);
    }

    [TestMethod]
    public void Refs_TextStep_OfACellWithoutABody_FailsAsNotFound_AndNeverCreatesOne()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddTable(slide, 1, 1);
        long version = presentation.Version;
        var reference = ElementRef.Parse(CellRef(slide, table, 0, 0) + "/text");

        bool resolved = RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? error);

        Assert.IsFalse(resolved);
        Assert.IsNull(node);
        Assert.AreEqual(RefErrorReason.NotFound, error!.Reason);
        StringAssert.Contains(error.Message, "TableCell has no text body");
        Assert.IsNull(table[0, 0].TextBody);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Refs_AContinuationCell_ResolvesToTheOriginOfItsArea_AndHasNoRefOfItsOwn()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Table table = AddMergedTable(slide);

        RefResolution viaContinuation = ElementRef.Parse(CellRef(slide, table, 1, 1)).Resolve(presentation);
        RefResolution textViaContinuation = ElementRef.Parse(CellRef(slide, table, 1, 1) + "/text").Resolve(presentation);

        Assert.IsTrue(viaContinuation.Succeeded, viaContinuation.Error?.Message);
        Assert.AreSame(table[1, 0], viaContinuation.Node, "The ref to a continuation cell names the origin of its area (spec 13 section 12.2).");
        Assert.AreSame(table[1, 0].TextBody, textViaContinuation.Node);
        Assert.AreEqual(CellRef(slide, table, 1, 0), RefResolver.Default.Of(table[1, 0]).ToString(), "The ref of the origin reports the origin's position.");
        Assert.IsFalse(RefResolver.Default.TryOf(table[1, 1], out _), "A ref that resolves to another cell would not be the ref of this one.");
        Assert.IsFalse(RefResolver.Default.TryOf(table[1, 1].TextBody, out _), "The hidden text of a continuation cell is not addressable.");
        Assert.IsTrue(RefResolver.Default.TryOf(table[0, 1].TextBody, out ElementRef? other));
        Assert.AreEqual(CellRef(slide, table, 0, 1) + "/text", other.ToString());
    }

    // ---- Consumers: statistics ----

    [TestMethod]
    public void DocumentStatistics_CountTheParagraphsAndWordsOfTheCellsThatShowText()
    {
        Presentation presentation = NewPresentation();
        _ = AddMergedTable(AddSlide(presentation));

        var statistics = DocumentStatistics.Compute(presentation);

        Assert.AreEqual(1, statistics.Slides);
        Assert.AreEqual(3, statistics.Paragraphs, "The three cells that show text; the hidden cell of the merged area is not counted.");
        Assert.AreEqual(2 + 1 + 2, statistics.Words);
    }

    // ---- Consumers: hyperlinks ----

    [TestMethod]
    public void Hyperlinks_OfAPage_ListTheLinksInTheTextOfCells_RowByRow()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        Table table = AddMergedTable(slide);
        var link = Hyperlink.ToSlide(target);
        var visible = (Run)table[0, 1].TextBody!.Paragraphs[0].Items[0];
        var hidden = (Run)table[1, 1].TextBody!.Paragraphs[0].Items[0];
        visible.Properties.ClickHyperlink = link;
        hidden.Properties.ClickHyperlink = link;

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        Assert.HasCount(2, uses);
        Assert.AreEqual(new HyperlinkUse(visible, HyperlinkTrigger.Click, link), uses[0]);
        Assert.AreEqual(CellRef(slide, table, 0, 1) + "/text/para:0/run:0", uses[0].ContainerRef);
        Assert.AreEqual(new HyperlinkUse(hidden, HyperlinkTrigger.Click, link), uses[1], "The link in the hidden text is a link of the model.");
        Assert.IsNull(uses[1].ContainerRef);
    }

    [TestMethod]
    public void Hyperlinks_ATableWhoseCellLinksToAForeignSlide_IsRefused()
    {
        Presentation presentation = NewPresentation();
        Presentation other = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide foreign = AddSlide(other);
        Table table = NewTable(1, 2);
        SetText(table[0, 1], "link").Properties.ClickHyperlink = Hyperlink.ToSlide(foreign);
        long version = presentation.Version;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.Add(table));

        StringAssert.Contains(exception.Message, "FR-DOM-225");
        Assert.AreEqual(0, slide.Shapes.Shapes.Count);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Hyperlinks_RemovingThem_ResetsTheLinksInTheTextOfCells()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        Table table = AddTable(slide, 1, 1);
        Run run = SetText(table[0, 0], "go");
        run.Properties.ClickHyperlink = Hyperlink.ToSlide(target);

        Assert.AreEqual(1, slide.Hyperlinks.RemoveAll());

        Assert.IsNull(run.Properties.ClickHyperlink);
    }

    // ---- Consumers: translation ----

    private static Presentation NewDeckWithSlide(uint pageId, out Slide slide)
    {
        var deck = Presentation.Create(new CreateOptions { IdSeed = s_seed, EnableHistory = true });
        slide = new Slide(deck) { PageId = pageId };
        Assert.IsTrue(deck.PageIds.TryReserve(PageKind.Slide, pageId));
        deck.Slides.AttachLast(slide);
        return deck;
    }

    [TestMethod]
    public void Xliff_SegmentsTheCellsThatShowText_ByTableRowColumnAndParagraph()
    {
        Presentation deck = NewDeckWithSlide(257, out Slide slide);
        Table table = AddMergedTable(slide);
        _ = table[0, 0].TextBody!.AddParagraph("Second line");

        XliffSegmentation result = XliffSegmenter.Segment(deck, XliffOptions.Default);

        string prefix = "s257-sh" + table.Id.ToString(CultureInfo.InvariantCulture);
        CollectionAssert.AreEqual(
            new[] { prefix + "-r0c0-p0", prefix + "-r0c0-p1", prefix + "-r0c1-p0", prefix + "-r1c0-p0" },
            result.EnumerateUnits().Select(static unit => unit.Id).ToArray());
        CollectionAssert.AreEqual(
            s_expectedTexts,
            result.EnumerateUnits().Select(static unit => unit.Text).ToArray());
        XliffUnit unit = result.EnumerateUnits().First();
        Assert.AreEqual(XliffUnitKind.TableCellText, unit.Kind);
        Assert.AreSame(table, unit.Node);
        Assert.AreSame(table[0, 0].TextBody, unit.Body);
    }

    [TestMethod]
    public void Xliff_ImportingATranslation_ReplacesTheTextOfTheCell()
    {
        Presentation deck = NewDeckWithSlide(256, out Slide slide);
        Table table = AddTable(slide, 1, 2);
        _ = SetText(table[0, 0], "Revenue");
        _ = SetText(table[0, 1], "Costs");
        string id = "s256-sh" + table.Id.ToString(CultureInfo.InvariantCulture) + "-r0c1-p0";
        string document = "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\" trgLang=\"de-DE\"><file id=\"f1\"><unit id=\"" + id
            + "\"><segment><source>Costs</source><target>Kosten</target></segment></unit></file></xliff>";

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(document));
        XliffImportResult result = deck.ImportXliff(stream);

        Assert.AreEqual(1, result.UpdatedUnitCount);
        Assert.AreEqual("Kosten", TextBodyOwner.GetSummary(table[0, 1].TextBody));
        Assert.AreEqual("Revenue", TextBodyOwner.GetSummary(table[0, 0].TextBody));
    }

    // ---- Consumers: slide matching ----

    private static Presentation NewDiffDeck(params (string Text, uint CreationId)[] slides)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        foreach ((string text, uint creationId) in slides)
        {
            Slide slide = AddSlide(presentation);
            slide.CreationId = creationId;
            _ = SetText(AddTable(slide, 1, 1)[0, 0], text);
        }

        return presentation;
    }

    [TestMethod]
    public void SlideMatcher_MatchesSlidesByTheTextOfTheirTables()
    {
        Presentation before = NewDiffDeck(("Quarterly revenue grew strongly in every region", 10u), ("Hiring plan for the engineering organization", 11u));
        Presentation after = NewDiffDeck(("Hiring plan for the engineering organization", 21u), ("Quarterly revenue grew strongly in every region", 20u));

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.HasCount(2, result.Matches);
        SlideMatch[] matches = [.. result.Matches.OrderBy(static match => match.BeforeIndex)];
        Assert.AreEqual(new SlideMatch(0, 1, SlideMatchMethod.Similarity, 1.0), matches[0]);
        Assert.AreEqual(new SlideMatch(1, 0, SlideMatchMethod.Similarity, 1.0), matches[1]);
    }

    // ---- Consumers: PPT losses ----

    [TestMethod]
    public void PptLossRules_PlanBody_FindsTheParagraphLevelsOfACell()
    {
        Presentation presentation = NewPresentation();
        TableCell cell = AddTable(AddSlide(presentation), 1, 1)[0, 0];
        TextBody body = cell.EnsureTextBody();
        body.Paragraphs[0].Level = 7;
        _ = body.AddParagraph("deeper").Level = 8;
        _ = body.AddParagraph("shallow").Level = 1;
        var recorder = new PptLossRecorder(presentation, new PptSaveOptions(), DocumentFormat.Ppt);
        recorder.Begin(cell);

        new TextLossRules().PlanBody(body, recorder);

        Assert.AreEqual(1, recorder.Count);
    }
}
