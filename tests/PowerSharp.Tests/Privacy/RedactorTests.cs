// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Privacy;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.SmartArt;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.Privacy;

/// <summary>The masking (T40.13.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-084")]
[Requirement("TR-ENH-005")]
public sealed class RedactorTests
{
    [TestMethod]
    public void SavedFile_HoldsNothingOfWhatWasFound()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());

        PiiReport report = Redactor.Redact(deck);

        byte[] file = ObjectDecks.Save(deck);
        Assert.AreEqual(string.Empty, string.Join(", ", PiiDeck.Search(file)));
        Assert.IsTrue(report.IsRedacted);
        Assert.IsTrue(report.IsVerified);
        Assert.AreEqual(string.Empty, string.Join("; ", report.NotCovered.Where(static place => place.Reason is PiiNotCoveredReason.StillInSavedFile or PiiNotCoveredReason.NotWritable && place.PartNames.Any(static part => !part.Contains("chart", StringComparison.Ordinal) && !part.Contains("xlsx", StringComparison.Ordinal)))));

        // A second look at the saved file finds the card number that is a value of the chart, and nothing else.
        using Presentation again = ObjectDecks.Load(file);
        Assert.AreEqual(0, Redactor.Find(again).Findings.Count(static finding => finding.Category == PiiCategories.EmailAddress));
        Assert.AreEqual(ChartType.ClusteredColumn, again.Slides[0].Shapes.Descendants().OfType<ChartFrame>().Single().Chart.Type);
    }

    [TestMethod]
    public void NumbersAndPictures_AreReported()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());

        PiiReport report = Redactor.Redact(deck);

        Assert.IsFalse(report.IsClean);
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.ChartData, Reason: PiiNotCoveredReason.Number, Count: 1 }));
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.ChartWorkbook, Reason: PiiNotCoveredReason.Number, Count: 1 }));
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.PackagePart, Reason: PiiNotCoveredReason.StillInSavedFile }));
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.Image, Reason: PiiNotCoveredReason.NotExamined }));
    }

    [TestMethod]
    public void MatchOverRuns_KeepsTheFormatOfEach()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());
        AutoShape box = deck.Slides[0].Shapes.Shapes.OfType<AutoShape>().First();

        _ = Redactor.Redact(deck);

        Run[] runs = [.. box.TextBody!.Paragraphs[0].Items.Cast<Run>()];
        CollectionAssert.AreEqual(new[] { "Call " + Mask(2), Mask(12), Mask(7) + " now" }, runs.Select(static run => run.Text).ToArray());
        Assert.AreEqual((true, true), (runs[0].Properties.Bold == true, runs[1].Properties.Italic == true));
        Assert.AreEqual("mailto:redacted?subject=Hi", runs[2].Properties.ClickHyperlink!.Url);
        Assert.AreEqual(Mask(PiiDeck.At("tooltip").Length), runs[2].Properties.ClickHyperlink!.Tooltip);
    }

    [TestMethod]
    public void FixedMask_IsWrittenOnceForAMatch()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());
        AutoShape box = deck.Slides[0].Shapes.Shapes.OfType<AutoShape>().First();

        PiiReport report = Redactor.Redact(deck, new RedactionOptions { Mask = "<gone & \"done\">" });

        CollectionAssert.AreEqual(new[] { "Call <gone & \"done\">", string.Empty, " now" }, box.TextBody!.Paragraphs[0].Items.Cast<Run>().Select(static run => run.Text).ToArray());
        byte[] file = ObjectDecks.Save(deck);
        Assert.AreEqual(string.Empty, string.Join(", ", PiiDeck.Search(file)));
        StringAssert.Contains(ObjectDecks.Text(file, "ppt/custom/item1.xml"), "<x:e>&lt;gone &amp; &quot;done&quot;&gt;</x:e>");
        Assert.IsTrue(report.IsVerified);
    }

    [TestMethod]
    public void SmartArtDrawing_IsRemovedWithoutTheLayoutService()
    {
        byte[] seeded = PiiDeck.Build();
        Assert.IsTrue(ObjectDecks.PartNames(seeded).Any(static name => name.StartsWith("ppt/diagrams/drawing", StringComparison.Ordinal)));
        using Presentation deck = ObjectDecks.Load(seeded);

        _ = Redactor.Redact(deck);

        // Even a save that would keep an old drawing has none to keep.
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { SmartArtDrawing = SmartArtSavePolicy.KeepStale } });
        Assert.IsFalse(ObjectDecks.PartNames(output.ToArray()).Any(static name => name.StartsWith("ppt/diagrams/drawing", StringComparison.Ordinal)));
        Assert.AreEqual(SmartArtDrawingState.Absent, SmartArtDeck.FrameOf(deck).Diagram.DrawingState);
        Assert.AreEqual(2, SmartArtDeck.FrameOf(deck).Diagram.Nodes[0].Point.TextBody!.Paragraphs[0].Items.Count);
    }

    [TestMethod]
    public void SmartArtDrawing_IsMadeAnewWithTheLayoutService()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());

        _ = Redactor.Redact(deck, new RedactionOptions { SmartArtLayout = new FakeLayoutService() });

        SmartArtDiagram diagram = SmartArtDeck.FrameOf(deck).Diagram;
        Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        Assert.IsEmpty(diagram.Drawing!.Shapes);
        Assert.AreEqual(string.Empty, string.Join(", ", PiiDeck.Search(ObjectDecks.Save(deck))));
    }

    [TestMethod]
    public void AMatchInTheDrawingOnly_RemovesTheDrawing()
    {
        byte[] file = new SmartArtDeck { Shapes = "<dsp:sp modelId=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"diagramdrawing@pii.example.com\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr/></dsp:sp>" }.Build();
        Assert.AreEqual("diagramdrawing", PiiDeck.Search(file).Single());
        using Presentation deck = ObjectDecks.Load(file);

        PiiReport report = Redactor.Redact(deck);

        Assert.AreEqual(PiiPlace.SmartArt, report.Findings.Single().Place);
        Assert.IsEmpty(PiiDeck.Search(ObjectDecks.Save(deck)));
    }

    [TestMethod]
    public void Thumbnail_IsRemovedOnlyWhenSomethingWasMasked()
    {
        const string Thumbnail = "docProps/thumbnail.jpeg";
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());
        _ = Redactor.Redact(deck, new RedactionOptions { Kinds = [PowerSharp.Sanitization.PiiKind.Iban] });
        CollectionAssert.Contains(ObjectDecks.PartNames(ObjectDecks.Save(deck)), Thumbnail);

        _ = Redactor.Redact(deck);

        byte[] file = ObjectDecks.Save(deck);
        CollectionAssert.DoesNotContain(ObjectDecks.PartNames(file), Thumbnail);
        Assert.DoesNotContain("thumbnail", ObjectDecks.Text(file, "_rels/.rels"));
    }

    [TestMethod]
    public void Rollback_BringsEverythingBack()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());
        byte[] before = ObjectDecks.Save(deck);
        using (var transaction = DeckTransaction.Begin(deck))
        {
            _ = Redactor.Redact(deck);
            Assert.IsTrue(transaction.IsReversible, string.Join("; ", transaction.IrreversibleChanges));
            transaction.Rollback();
        }

        Assert.AreEqual(string.Join(", ", PiiDeck.Places.Order(StringComparer.Ordinal)), string.Join(", ", PiiDeck.Search(ObjectDecks.Save(deck))));
        CollectionAssert.AreEqual(ObjectDecks.PartNames(before), ObjectDecks.PartNames(ObjectDecks.Save(deck)));
    }

    [TestMethod]
    public void Failure_LeavesThePresentationAsItWas()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());
        var detector = new FailingDetector();

        Assert.ThrowsExactly<NotSupportedException>(() => Redactor.Redact(deck, new RedactionOptions { Detectors = [detector] }));

        Assert.AreEqual(string.Join(", ", PiiDeck.Places.Order(StringComparer.Ordinal)), string.Join(", ", PiiDeck.Search(ObjectDecks.Save(deck))));
    }

    [TestMethod]
    public void NamesThatBecomeEqual_StayDifferent()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        slide.CustomData.Tags.Add("a@pii.example.com", "1");
        slide.CustomData.Tags.Add("b@pii.example.com", "2");
        _ = deck.Properties.Custom.Set("a@pii.example.com", PropertyValue.From(1));
        _ = deck.Properties.Custom.Set("b@pii.example.com", PropertyValue.From(2));

        PiiReport report = Redactor.Redact(deck);

        Assert.AreEqual(2, slide.CustomData.Tags.Count);
        Assert.AreEqual(2, deck.Properties.Custom.Count);
        Assert.IsFalse(report.NotCovered.Any(static place => place.Reason != PiiNotCoveredReason.NotExamined));
    }

    [TestMethod]
    public void WithoutTheCheckOfTheFile_TheReportSaysSo()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());

        PiiReport report = Redactor.Redact(deck, new RedactionOptions { VerifySavedFile = false });

        Assert.IsFalse(report.IsVerified);
        Assert.IsFalse(report.IsClean);
        Assert.IsTrue(report.NotCovered.Any(static place => place.Reason == PiiNotCoveredReason.NotVerified));
        Assert.IsTrue(report.NotCovered.Any(static place => place is { Place: PiiPlace.Image, Reason: PiiNotCoveredReason.NotExamined }));
    }

    [TestMethod]
    public void SlidesImportedAfterwards_TakeTheMaskedParts()
    {
        using Presentation source = ObjectDecks.Load(PiiDeck.Build());
        _ = Redactor.Redact(source);
        using var target = Presentation.Create();

        _ = target.Slides.AddClone(source.Slides[0]);

        Assert.AreEqual(string.Empty, string.Join(", ", PiiDeck.Search(ObjectDecks.Save(target))));
    }

    private static string Mask(int length)
    {
        return new string(RedactionOptions.DefaultMaskCharacter, length);
    }

    // Finds until the masking has begun, then fails in the check of the saved file.
    private sealed class FailingDetector : IPiiDetector
    {
        public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
        {
            return text.Contains("Call " + RedactionOptions.DefaultMaskCharacter, StringComparison.Ordinal) ? throw new NotSupportedException() : [];
        }
    }
}
