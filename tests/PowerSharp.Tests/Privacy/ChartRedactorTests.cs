// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Privacy;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Charts;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Privacy;

/// <summary>The redaction of the caches, workbooks and fallback pictures of charts (T40.40.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-084")]
public sealed class ChartRedactorTests
{
    private const string FixedMask = "[gone]";
    private static readonly string[] s_maskedSheets = ["_gone_", "_gone_2"];
    private static readonly string[] s_seriesNames = ["seriesname@pii.example.com", "seriesname@pii.example.com2"];
    private static readonly XNamespace s_c = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    [TestMethod]
    [DataRow(null)]
    [DataRow(FixedMask)]
    public void CategoryName_IsMaskedInTheCacheAndTheWorkbook(string? mask)
    {
        using Presentation deck = Deck(["plain", "chartcategory@pii.example.com"], "Sales");

        PiiReport report = Redactor.Redact(deck, new RedactionOptions { Mask = mask });

        byte[] file = Check(deck);
        string expected = mask ?? new string(RedactionOptions.DefaultMaskCharacter, "chartcategory@pii.example.com".Length);
        CollectionAssert.AreEqual(new[] { "plain", expected }, Cache(file, "cat"));
        Assert.AreEqual(expected, Worksheets(file).Single()[2, 0].Value.Text);
        Assert.IsTrue(report.Findings.Any(static finding => finding.Place == PiiPlace.ChartData));
        Assert.IsTrue(report.Findings.Any(static finding => finding.Place == PiiPlace.ChartWorkbook));
    }

    // Two headers of a table with one name make Excel repair the workbook, so the second one gets a number, in the cell, the table and the cache.
    [TestMethod]
    [DataRow(null)]
    [DataRow(FixedMask)]
    [DataRow("")]
    public void SeriesNameThatIsUsedTwice_GivesTwoNamesThatAreTheSameEverywhere(string? mask)
    {
        using Presentation deck = Deck(["a", "b"], "seriesname@pii.example.com", "seriesname@pii.example.com");

        PiiReport report = Redactor.Redact(deck, new RedactionOptions { Mask = mask });

        byte[] file = Check(deck);
        Worksheet sheet = Worksheets(file).Single();
        string[] headers = [sheet[0, 1].Value.Text!, sheet[0, 2].Value.Text!];
        Assert.AreNotEqual(headers[0].ToUpperInvariant(), headers[1].ToUpperInvariant());
        CollectionAssert.AreEqual(headers, sheet.Tables.Single().Columns.Skip(1).ToArray());
        CollectionAssert.AreEqual(headers, Cache(file, "tx"));
        if (mask == FixedMask)
        {
            CollectionAssert.AreEqual(new[] { FixedMask, FixedMask + "2" }, headers);
        }

        Assert.IsTrue(report.Findings.Any(static finding => finding.Place == PiiPlace.ChartData || finding.Place == PiiPlace.ChartText));
        Assert.AreEqual(4, ChartOf(deck).Series.Sum(static series => series.Values.PointCount));
    }

    // The mask holds characters that the name of a worksheet may not have, and two names get the same one.
    [TestMethod]
    public void WorksheetNames_StayValid_AndTheReferencesFollow()
    {
        using Presentation deck = Deck(["a", "b"], "Sales");
        ChartWorkbook workbook = ChartOf(deck).Data.GetWorkbook();
        workbook.Worksheets[0].Name = "sheetone@pii.example.com";
        workbook.AddWorksheet("sheettwo@pii.example.com")[0, 0].SetFormula("'sheetone@pii.example.com'!B2*2");
        using Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(deck));

        PiiReport report = Redactor.Redact(loaded, new RedactionOptions { Mask = FixedMask });

        byte[] file = Check(loaded);
        Worksheet[] sheets = Worksheets(file);
        CollectionAssert.AreEqual(s_maskedSheets, sheets.Select(static sheet => sheet.Name).ToArray());
        Assert.AreEqual("_gone_!B2*2", sheets[1][0, 0].Formula!.TrimStart('=').Replace("'", string.Empty, StringComparison.Ordinal));
        Assert.IsTrue(Formulas(file).All(static formula => formula.Replace("'", string.Empty, StringComparison.Ordinal).StartsWith("_gone_!", StringComparison.Ordinal)), string.Join(", ", Formulas(file)));
        Assert.IsFalse(report.NotCovered.Any(static place => place.Reason is PiiNotCoveredReason.StillInSavedFile or PiiNotCoveredReason.NotWritable));

        // The chart still finds its cells.
        using Presentation again = ObjectDecks.Load(file);
        _ = ChartOf(again).Data.Refresh();
        Assert.AreEqual(2, ChartOf(again).Series.Single().Values.PointCount);
    }

    [TestMethod]
    public void Rollback_BringsTheNamesBack()
    {
        using Presentation deck = Deck(["a", "b"], "seriesname@pii.example.com", "seriesname@pii.example.com");
        ChartOf(deck).Data.GetWorkbook().Worksheets[0].Name = "sheetone@pii.example.com";
        using (var transaction = PowerSharp.AgentInterface.DeckTransaction.Begin(deck))
        {
            _ = Redactor.Redact(deck, new RedactionOptions { Mask = FixedMask });
            Assert.IsTrue(transaction.IsReversible, string.Join("; ", transaction.IrreversibleChanges));
            transaction.Rollback();
        }

        byte[] file = ObjectDecks.Save(deck);
        Assert.AreEqual("sheetone@pii.example.com", Worksheets(file).Single().Name);
        CollectionAssert.AreEqual(s_seriesNames, Worksheets(file).Single().Tables.Single().Columns.Skip(1).ToArray());
        Assert.IsTrue(Formulas(file).All(static formula => formula.StartsWith("'sheetone@pii.example.com'!", StringComparison.Ordinal)), string.Join(", ", Formulas(file)));
    }

    [TestMethod]
    public void WorkbookWithoutSuchNames_IsNotOpenedForAnEdit()
    {
        using Presentation deck = Deck(["a", "b"], "Sales");

        Assert.IsFalse(ChartRedactor.RedactNames(ChartOf(deck), new PiiScanner(new RedactionOptions(), CancellationToken.None), new MaskWriter(null)));
    }

    // The picture for programs that do not know the chart shows its title.
    [TestMethod]
    [DataRow(ExtendedChartFallback.Keep, false)]
    [DataRow(ExtendedChartFallback.SnapshotWhenChanged, false)]
    [DataRow(ExtendedChartFallback.SnapshotWhenChanged, true)]
    [DataRow(ExtendedChartFallback.Placeholder, true)]
    public void FallbackPicture_IsRemovedWhenItWouldShowWhatWasMasked(ExtendedChartFallback policy, bool withService)
    {
        using Presentation deck = Extended("charttitle@pii.example.com").Load();

        _ = Redactor.Redact(deck);

        byte[] file = Save(deck, policy, withService ? new SnapshotService() : null);
        XElement fallback = ChartDeck.Slide(file).Descendants(XName.Get("Fallback", ChartDeck.Mc)).Single().Elements().Single();
        bool isPicture = withService && policy != ExtendedChartFallback.Placeholder;
        Assert.AreEqual(isPicture ? "pic" : "sp", fallback.Name.LocalName);
        Assert.IsEmpty(PiiDeck.Search(file));
        using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
        byte[][] pictures = [.. zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal)).Select(Read)];
        Assert.IsFalse(pictures.Any(static picture => picture.AsSpan().SequenceEqual(ObjectDecks.Png)), "The old picture is still in the file.");
        Assert.HasCount(isPicture ? 1 : 0, pictures);

        // A copy of the slide does not bring it back.
        using var target = Presentation.Create();
        _ = target.Slides.AddClone(deck.Slides[0]);
        byte[] copy = ObjectDecks.Save(target);
        Assert.IsFalse(
            ObjectDecks.PartNames(copy).Any(static name => name.StartsWith("ppt/media/", StringComparison.Ordinal)),
            string.Join(", ", ObjectDecks.PartNames(copy)) + ChartDeck.Slide(copy));
    }

    [TestMethod]
    public void FallbackPicture_StaysWhenNothingOfTheChartWasMasked()
    {
        using Presentation deck = Extended("Sales").Load();
        deck.Slides[0].Shapes.Shapes.AddTextBox(Box(), "alttext@pii.example.com");

        _ = Redactor.Redact(deck);

        byte[] file = ObjectDecks.Save(deck);
        Assert.IsEmpty(PiiDeck.Search(file));
        Assert.IsTrue(ObjectDecks.PartNames(file).Any(static name => name.StartsWith("ppt/media/", StringComparison.Ordinal)));
    }

    private static ChartDeck Extended(string title)
    {
        return ChartDeck.Extended(title: "<cx:title><cx:tx><cx:rich><a:bodyPr/><a:p><a:r><a:t>" + title + "</a:t></a:r></a:p></cx:rich></cx:tx></cx:title>");
    }

    private static Rect2D Box()
    {
        return new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
    }

    // A deck that was saved and loaded, as a user has it.
    private static Presentation Deck(string[] categories, params string[] series)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(), new NewChartData(categories, [.. series.Select(static name => new NewChartSeries(name, [1, 2]))]));
        return ObjectDecks.Load(ObjectDecks.Save(deck));
    }

    private static Chart ChartOf(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
    }

    private static byte[] Check(Presentation deck)
    {
        byte[] file = ObjectDecks.Save(deck);
        Assert.AreEqual(string.Empty, string.Join(", ", PiiDeck.Search(file)));
        return file;
    }

    private static byte[] Save(Presentation deck, ExtendedChartFallback policy, IChartSnapshotService? service)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Charts = new ChartSaveOptions { ExtendedFallback = policy }, Layout = new LayoutServices { ChartSnapshot = service } });
        return output.ToArray();
    }

    private static Worksheet[] Worksheets(byte[] file)
    {
        using Presentation deck = ObjectDecks.Load(file);
        Chart chart = ChartOf(deck);
        Assert.IsFalse(chart.Data.IsWorkbookRecovered);
        return [.. chart.Data.GetWorkbook().Worksheets];
    }

    private static string[] Cache(byte[] file, string element)
    {
        return [.. ChartXml(file).Descendants(s_c + "ser").SelectMany(series => series.Elements(s_c + element)).SelectMany(static data => data.Descendants(s_c + "v")).Select(static value => value.Value)];
    }

    private static string[] Formulas(byte[] file)
    {
        return [.. ChartXml(file).Descendants(s_c + "f").Select(static formula => formula.Value)];
    }

    private static XDocument ChartXml(byte[] file)
    {
        return XDocument.Parse(ObjectDecks.Text(file, ObjectDecks.PartNames(file).Single(static name => name.StartsWith("ppt/charts/chart", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal))));
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class SnapshotService : IChartSnapshotService
    {
        // Another picture than the one of the deck: a byte after the end of a PNG file changes nothing.
        public ReadOnlyMemory<byte> RenderPicture(ChartFrame frame, int dotsPerInch, CancellationToken cancellationToken)
        {
            return (byte[])[.. ObjectDecks.Png, 0];
        }
    }
}
