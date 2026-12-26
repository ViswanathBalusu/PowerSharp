// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using PowerSharp.AgentInterface;
using PowerSharp.Charts;
using PowerSharp.Diffing;
using PowerSharp.Enhancements;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>Tests of <see cref="Presentation.Diff"/> (T40.01.06): the order of the changes, that the decks stay as they are, and the limits (FR-ENH-008, FR-ENH-405).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-008")]
[Requirement("FR-ENH-405")]
public sealed class DiffEngineTests
{
    private static readonly Rect2D s_box = new(new Length(100), new Length(200), new Length(300_000), new Length(400_000));

    [TestMethod]
    public void EqualDecks_HaveNoChanges()
    {
        using Presentation before = Deck("One", "Two");
        using Presentation after = Deck("One", "Two");

        Assert.IsTrue(Presentation.Diff(before, after).IsEmpty);
        Assert.IsTrue(Presentation.Diff(before, before).IsEmpty);
    }

    [TestMethod]
    public void Changes_StandInTheOrderOfTheAfterDeck_ThenTheRemovedInTheOrderOfTheBeforeDeck()
    {
        using Presentation before = Deck("Apples are red", "Pears are green", "Plums are blue");
        using Presentation after = Copy(before);
        before.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Star5, s_box).Name = "Gone";
        after.Slides[1].Remove();
        TextOf(after.Slides[1]).SetText("Plums are dark blue");
        TextOf(after.Slides[0]).SetText("Apples are green");
        Slide added = after.Slides.Add(after.Masters[0].Layouts[6]);
        added.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, s_box).EnsureTextBody().SetText("Something else that no slide has");
        after.Properties.Core.Title = "Fruit";

        DeckDiff diff = Presentation.Diff(before, after);

        Assert.AreEqual(
            "Changed Properties, Changed Text, Changed Text, Added Slide, Removed Shape, Removed Slide",
            string.Join(", ", diff.Changes.Select(static change => change.Kind + " " + change.ElementKind)),
            string.Join(Environment.NewLine, diff.Changes));
        Assert.AreEqual("red", diff.Changes[1].BeforeValue!.Value.GetString());
        Assert.AreEqual("green", diff.Changes[1].AfterValue!.Value.GetString());
        Assert.AreEqual(new RefRange(11, 14), diff.Changes[1].BeforeRef!.Range);
        Assert.AreEqual(ElementRef.Of(added), diff.Changes[3].AfterRef);
        Assert.AreEqual(ElementRef.Of(before.Slides[1]), diff.Changes[5].BeforeRef);
    }

    [TestMethod]
    public void TwoRuns_AreEqual_AndTheDecksStayAsTheyWere()
    {
        using Presentation before = Deck("Apples are red", "Pears are green");
        using Presentation after = Deck("Apples are green", "Pears", "More");
        long versionBefore = before.Version;
        long versionAfter = after.Version;

        DeckDiff first = Presentation.Diff(before, after);
        DeckDiff second = Presentation.Diff(before, after);

        Assert.IsFalse(first.IsEmpty);
        Assert.AreEqual(first, second);
        Assert.AreEqual(string.Join('\n', first.Changes), string.Join('\n', second.Changes));
        Assert.AreEqual(versionBefore, before.Version);
        Assert.AreEqual(versionAfter, after.Version);
    }

    [TestMethod]
    public void TextChanges_AreWords_AndFormattingIsAnEntryOfItsOwn()
    {
        using Presentation before = Deck("Apples are red");
        using Presentation after = Copy(before);
        TextBody body = TextOf(after.Slides[0]);
        body.Paragraphs[0].Runs.First().Properties.Bold = true;
        _ = body.AddParagraph();

        DeckDiff diff = Presentation.Diff(before, after);
        DeckDiff plain = Presentation.Diff(before, after, DiffOptions.Default with { IncludeFormatting = false });

        Assert.HasCount(2, diff.Changes, string.Join(Environment.NewLine, diff.Changes));
        Assert.AreEqual("format", diff.Changes[0].PropertyPath);
        Assert.AreEqual("""{"bold":null}""", diff.Changes[0].BeforeValue!.Value.GetRawText());
        Assert.AreEqual("""{"bold":"true"}""", diff.Changes[0].AfterValue!.Value.GetRawText());
        Assert.AreEqual(DiffChangeKind.Added, diff.Changes[1].Kind);
        Assert.HasCount(1, plain.Changes);
    }

    [TestMethod]
    public void AChart_IsComparedByItsSeries()
    {
        using var before = Presentation.Create();
        ChartFrame frame = before.Slides.Add(before.Masters[0].Layouts[6]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, s_box);
        using Presentation after = Copy(before);
        var changed = (ChartFrame)after.Slides[0].Shapes.Shapes[0];
        changed.Chart.SetTitle("Sales");

        DeckDiff diff = Presentation.Diff(before, after);

        Assert.AreEqual("chart/title", string.Join(' ', diff.Changes.Select(static change => change.PropertyPath)));
        Assert.AreEqual(ElementRef.Of(frame), diff.Changes[0].BeforeRef);
        Assert.AreEqual(DiffElementKind.Chart, diff.Changes[0].ElementKind);
    }

    [TestMethod]
    public void Scopes_LimitWhatIsReported()
    {
        using Presentation before = Deck("Apples");
        using Presentation after = Copy(before);
        TextOf(after.Slides[0]).SetText("Pears");
        after.Slides[0].EnsureNotes().Text = "Say it slowly";
        after.Properties.Core.Title = "Fruit";

        Assert.AreEqual("Properties", Kinds(DiffScopes.Properties));
        Assert.AreEqual("Notes", Kinds(DiffScopes.Notes));
        Assert.AreEqual("Text", Kinds(DiffScopes.Slides));
        Assert.AreEqual(string.Empty, Kinds(DiffScopes.Media));

        string Kinds(DiffScopes scopes)
        {
            return string.Join(' ', Presentation.Diff(before, after, new DiffOptions { Scopes = scopes }).Changes.Select(static change => change.ElementKind));
        }
    }

    [TestMethod]
    public void ThreeThousandSlides_AreMatchedByIdOnly_AndTheLimitIsReportedOnce()
    {
        using Presentation before = Slides(3_000);
        using Presentation after = Copy(before);
        after.Slides[17].Name = "Changed";
        var sink = new CollectingDiagnosticsSink();

        DeckDiff diff = Presentation.Diff(before, after, new DiffOptions { Diagnostics = sink });

        Assert.HasCount(1, diff.Changes, string.Join(Environment.NewLine, diff.Changes.Take(5)));
        Assert.AreEqual("name", diff.Changes[0].PropertyPath);
        Diagnostic warning = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS4001", warning.Code.ToString());
        Assert.Contains(nameof(EnhancementLimits.MaxDiffSlides), warning.Message);
    }

    [TestMethod]
    public void TheOtherLimits_AreReportedByTheirNames()
    {
        using Presentation before = Deck("Apples are red and round");
        using Presentation after = Deck("Pears");
        before.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, s_box);

        Assert.AreEqual(nameof(EnhancementLimits.MaxDiffShapesPerSlidePair), Reported(new EnhancementLimits { MaxDiffShapesPerSlidePair = 1 }));

        using var other = Presentation.Create();
        for (int i = 0; i < 3; i++)
        {
            Slide slide = other.Slides.Add(other.Masters[0].Layouts[6]);
            slide.Remove();
        }

        _ = other.Slides.Add(other.Masters[0].Layouts[6]);
        _ = other.Slides.Add(other.Masters[0].Layouts[6]);
        _ = before.Slides.Add(before.Masters[0].Layouts[6]);
        var sink = new CollectingDiagnosticsSink();
        _ = Presentation.Diff(before, other, new DiffOptions { Diagnostics = sink, Limits = new EnhancementLimits { MaxDiffSimilarityCells = 1 } });
        Assert.Contains(nameof(EnhancementLimits.MaxDiffSimilarityCells), Assert.ContainsSingle(sink.Diagnostics).Message);

        string Reported(EnhancementLimits limits)
        {
            var found = new CollectingDiagnosticsSink();
            _ = Presentation.Diff(before, after, new DiffOptions { Diagnostics = found, Limits = limits });
            string message = Assert.ContainsSingle(found.Diagnostics).Message;
            return message.Contains(nameof(EnhancementLimits.MaxDiffShapesPerSlidePair), StringComparison.Ordinal) ? nameof(EnhancementLimits.MaxDiffShapesPerSlidePair) : message;
        }
    }

    private static Presentation Deck(params string[] texts)
    {
        var deck = Presentation.Create();
        foreach (string text in texts)
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
            slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, s_box).EnsureTextBody().SetText(text);
        }

        return deck;
    }

    private static Presentation Slides(int count)
    {
        var deck = Presentation.Create();
        for (int i = 0; i < count; i++)
        {
            deck.Slides.Add(deck.Masters[0].Layouts[6]).Name = i.ToString(CultureInfo.InvariantCulture);
        }

        return deck;
    }

    private static Presentation Copy(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return Presentation.Load(stream.ToArray());
    }

    private static TextBody TextOf(Slide slide)
    {
        return ((AutoShape)slide.Shapes.Shapes[0]).TextBody!;
    }
}
