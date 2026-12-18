// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Diffing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>
/// Slide matching of the deck diff (T40.01.02, FR-ENH-002): slide ID, then creation ID, then the weighted similarity of spec 40 section 6
/// with a Hungarian assignment; added, removed and moved slides; the fallback to IDs beyond the limits of FR-ENH-405; and the Hungarian
/// method against a brute-force search.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-002")]
public sealed class SlideMatcherTests
{
    private static readonly Guid s_seed = new("5b8e2c71-0f4d-4a63-9e1a-7c2d84b6f309");

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // Adds a slide with the given slide ID and creation ID and one text box per text.
    private static Slide AddSlide(Presentation presentation, uint id, uint? creationId, params string[] texts)
    {
        var slide = new Slide(presentation) { PageId = id };
        Assert.IsTrue(presentation.PageIds.TryReserve(PageKind.Slide, id), "The test gives each slide of a deck its own ID.");
        slide.CreationId = creationId;
        presentation.Slides.AttachLast(slide);
        foreach (string text in texts)
        {
            var shape = new TextShape();
            slide.Shapes.Shapes.Add(shape);
            _ = shape.EnsureTextBody().Paragraphs[0].AppendRun(text);
        }

        return slide;
    }

    private static string Describe(SlideMatchResult result)
    {
        return string.Join("; ", result.Changes.Select(c => c.ToString()));
    }

    // ------------------------------------------------------------------ IDs and creation IDs

    [TestMethod]
    public void SameIds_MatchByIdWithoutChanges()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 10, "Agenda");
        AddSlide(before, 257, 11, "Results");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 10, "Agenda for today");
        AddSlide(after, 257, 11, "Something else entirely");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        CollectionAssert.AreEqual(
            new[] { new SlideMatch(0, 0, SlideMatchMethod.Id, 1.0), new SlideMatch(1, 1, SlideMatchMethod.Id, 1.0) },
            result.Matches.ToArray());
        Assert.AreEqual(0, result.Changes.Count);
        Assert.AreEqual(SlideMatchLimit.None, result.Limit);
    }

    [TestMethod]
    public void RenumberedIds_MatchByCreationId()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 1001, "Title slide");
        AddSlide(before, 257, 1002, "Second slide");
        Presentation after = NewPresentation();
        AddSlide(after, 300, 1001, "Completely new words");
        AddSlide(after, 301, 1002, "Other new words");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        CollectionAssert.AreEqual(
            new[] { new SlideMatch(0, 0, SlideMatchMethod.CreationId, 1.0), new SlideMatch(1, 1, SlideMatchMethod.CreationId, 1.0) },
            result.Matches.ToArray());
        Assert.AreEqual(0, result.Changes.Count, Describe(result));
    }

    [TestMethod]
    public void SameIdWithDifferentCreationIds_IsNotAnIdMatch()
    {
        // Two decks built independently both number their first slide 256; the creation IDs tell the slides apart.
        Presentation before = NewPresentation();
        AddSlide(before, 256, 1, "Quarterly revenue grew strongly");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 2, "An unrelated welcome message");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(0, result.Matches.Count);
        Assert.AreEqual("Added Slide slide:256; Removed Slide slide:256", Describe(result));
    }

    [TestMethod]
    public void SameIdWithDifferentCreationIds_CanStillMatchBySimilarity()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 1, "Quarterly revenue grew strongly");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 2, "Quarterly revenue grew strongly");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(1, result.Matches.Count);
        Assert.AreEqual(SlideMatchMethod.Similarity, result.Matches[0].Method);
        Assert.AreEqual(1.0, result.Matches[0].Score, 1e-12);
        Assert.AreEqual(0, result.Changes.Count);
    }

    [TestMethod]
    public void IdWithoutCreationIdOnOneSide_MatchesById()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "One");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 5, "Two");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(new SlideMatch(0, 0, SlideMatchMethod.Id, 1.0), result.Matches.Single());
    }

    // ------------------------------------------------------------------ Duplicated slides

    [TestMethod]
    public void DuplicatedSlide_TheCopyIsAdded()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 7, "Roadmap for the next quarter");
        AddSlide(before, 257, 8, "Questions");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 7, "Roadmap for the next quarter");
        AddSlide(after, 258, 9, "Roadmap for the next quarter");
        AddSlide(after, 257, 8, "Questions");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual("Added Slide slide:258", Describe(result));
        CollectionAssert.AreEqual(new[] { 0, -1, 1 }, result.BeforeOfAfter.ToArray());
    }

    [TestMethod]
    public void DuplicatedSlideThatKeptTheCreationId_TheCopyIsAdded()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 7, "Roadmap for the next quarter");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 7, "Roadmap for the next quarter");
        AddSlide(after, 300, 7, "Roadmap for the next quarter");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(SlideMatchMethod.Id, result.Matches.Single().Method);
        Assert.AreEqual("Added Slide slide:300", Describe(result));
    }

    [TestMethod]
    public void SharedCreationId_IdentifiesNoSlideAndSimilarityDecides()
    {
        // Both after slides carry creation ID 9, so it identifies neither; the slide with the same text wins.
        Presentation before = NewPresentation();
        AddSlide(before, 256, 9, "Budget overview for the board");
        Presentation after = NewPresentation();
        AddSlide(after, 300, 9, "Team photos from the offsite");
        AddSlide(after, 301, 9, "Budget overview for the board");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(new SlideMatch(0, 1, SlideMatchMethod.Similarity, 1.0), result.Matches.Single());
        Assert.AreEqual("Added Slide slide:300", Describe(result));
    }

    // ------------------------------------------------------------------ Moves

    [TestMethod]
    public void Reorder_OnlyTheSlideThatLeftTheOrderIsMoved()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "A");
        AddSlide(before, 257, null, "B");
        AddSlide(before, 258, null, "C");
        AddSlide(before, 259, null, "D");
        Presentation after = NewPresentation();
        AddSlide(after, 256, null, "A");
        AddSlide(after, 258, null, "C");
        AddSlide(after, 259, null, "D");
        AddSlide(after, 257, null, "B");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        DiffChange moved = result.Changes.Single();
        Assert.AreEqual("Moved Slide slide:257", moved.ToString());
        Assert.AreEqual(1, moved.BeforeValue!.Value.GetInt32());
        Assert.AreEqual(3, moved.AfterValue!.Value.GetInt32());
        bool[] expectedMoves = [false, false, false, true];
        CollectionAssert.AreEqual(expectedMoves, result.MovedAfter.ToArray());
    }

    [TestMethod]
    public void SwapOfNeighbours_TheSlideThatWentDownIsMoved()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "A");
        AddSlide(before, 257, null, "B");
        Presentation after = NewPresentation();
        AddSlide(after, 257, null, "B");
        AddSlide(after, 256, null, "A");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        DiffChange moved = result.Changes.Single();
        Assert.AreEqual("Moved Slide slide:256", moved.ToString());
        Assert.AreEqual(0, moved.BeforeValue!.Value.GetInt32());
        Assert.AreEqual(1, moved.AfterValue!.Value.GetInt32());
    }

    [TestMethod]
    public void InsertAndRemove_ShiftTheOthersWithoutMoves()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "A");
        AddSlide(before, 257, null, "B");
        AddSlide(before, 258, null, "C");
        Presentation after = NewPresentation();
        AddSlide(after, 260, null, "New opening slide with fresh words");
        AddSlide(after, 256, null, "A");
        AddSlide(after, 258, null, "C");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual("Added Slide slide:260; Removed Slide slide:257", Describe(result));
    }

    // ------------------------------------------------------------------ Similarity threshold

    [TestMethod]
    public void SimilarityAtTheThreshold_IsAccepted()
    {
        // Same kinds (one text box each, kind part 1), no frames (geometry part 1), so score = 0.5 * J + 0.5.
        // Shingles: {w1 w2 w3, w2 w3 w4, w3 w4 w5, w4 w5 w6} and {w1 w2 w3, w2 w3 w4, w3 w4 w5, w4 w5 x}: J = 3 / 5, score = 0.8.
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "w1 w2 w3 w4 w5 w6");
        Presentation after = NewPresentation();
        AddSlide(after, 300, null, "w1 w2 w3 w4 w5 x");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        SlideMatch match = result.Matches.Single();
        Assert.AreEqual(SlideMatchMethod.Similarity, match.Method);
        Assert.AreEqual(0.8, match.Score, 1e-12);
        Assert.AreEqual(0, result.Changes.Count);
    }

    [TestMethod]
    public void SimilarityJustBelowTheThreshold_IsRejected()
    {
        // {w1 w2 w3, w2 w3 w4, w3 w4 w5, w4 w5 w6} and the same four plus {w5 w6 x, w6 x y, x y z}: J = 4 / 7, score = 0.7857.
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "w1 w2 w3 w4 w5 w6");
        Presentation after = NewPresentation();
        AddSlide(after, 300, null, "w1 w2 w3 w4 w5 w6 x y z");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(0, result.Matches.Count);
        Assert.AreEqual("Added Slide slide:300; Removed Slide slide:256", Describe(result));

        // A threshold just under the score accepts the same pair.
        SlideMatchResult lower = SlideMatcher.Match(before, after, DiffOptions.Default with { SimilarityThreshold = 0.78 });
        Assert.AreEqual((0.5 * 4 / 7) + 0.5, lower.Matches.Single().Score, 1e-12);
    }

    [TestMethod]
    public void CaseInsensitiveOption_IgnoresLetterCaseInSimilarity()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "Quarterly Results Summary");
        Presentation after = NewPresentation();
        AddSlide(after, 300, null, "QUARTERLY results summary");

        Assert.AreEqual(0, SlideMatcher.Match(before, after, DiffOptions.Default).Matches.Count, "J = 0, score 0.5");
        SlideMatch match = SlideMatcher.Match(before, after, DiffOptions.Default with { CaseSensitive = false }).Matches.Single();
        Assert.AreEqual(1.0, match.Score, 1e-12);
    }

    [TestMethod]
    public void Assignment_TakesTheBetterOfTwoCandidates()
    {
        // Kind parts 1 and empty grids, so score = 0.5 * J + 0.5; threshold 0.7 needs J >= 0.4.
        // b0 = "p q r s t" {pqr, qrs, rst}; b1 = "p q r x" {pqr, qrx}.
        // a0 = "p q r s t u" {pqr, qrs, rst, stu}: J(b0) = 3/4 (0.875), J(b1) = 1/5 (below).
        // a1 = "p q r s x" {pqr, qrs, rsx}: J(b0) = 2/4 (0.75), J(b1) = 1/4 (below).
        // Only b0 has candidates; it takes a0, and b1 and a1 are left.
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "p q r s t");
        AddSlide(before, 257, null, "p q r x");
        Presentation after = NewPresentation();
        AddSlide(after, 300, null, "p q r s t u");
        AddSlide(after, 301, null, "p q r s x");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default with { SimilarityThreshold = 0.7 });

        Assert.AreEqual(new SlideMatch(0, 0, SlideMatchMethod.Similarity, 0.875), result.Matches.Single());
        Assert.AreEqual("Added Slide slide:301; Removed Slide slide:257", Describe(result));
    }

    [TestMethod]
    public void Assignment_MaximizesTheTotalScoreWhereGreedyWouldNot()
    {
        // Default threshold 0.8 (J >= 0.6). b0 = "a b c d" {abc, bcd}; b1 = "x a b c d" {xab, abc, bcd}.
        // a0 = "a b c d": J(b0) = 1 (1.0), J(b1) = 2/3 (0.8333).
        // a1 = "a b c d e" {abc, bcd, cde}: J(b0) = 2/3 (0.8333), J(b1) = 2/4 (0.75, below).
        // Taking the best pair first (b0-a0) leaves b1 without a candidate; the assignment b0-a1 + b1-a0 = 1.6667 matches both.
        Presentation before = NewPresentation();
        AddSlide(before, 256, null, "a b c d");
        AddSlide(before, 257, null, "x a b c d");
        Presentation after = NewPresentation();
        AddSlide(after, 300, null, "a b c d");
        AddSlide(after, 301, null, "a b c d e");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default);

        int[] crossed = [1, 0];
        CollectionAssert.AreEqual(crossed, result.AfterOfBefore.ToArray());
        Assert.AreEqual((0.5 * 2 / 3) + 0.5, result.Matches[0].Score, 1e-12);
        Assert.AreEqual((0.5 * 2 / 3) + 0.5, result.Matches[1].Score, 1e-12);

        // The pairs cross (b0 before b1, but b0's partner after b1's), so one of them is moved: b1 -> a0 stays, b0 -> a1 is moved.
        Assert.AreEqual("Moved Slide slide:256 -> slide:301", Describe(result));
    }

    // ------------------------------------------------------------------ Limits, inputs and determinism

    [TestMethod]
    public void BeyondTheCellLimit_FallsBackToIds()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 1, "Kept slide");
        AddSlide(before, 257, null, "Same words on both sides");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 1, "Kept slide");
        AddSlide(after, 300, null, "Same words on both sides");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default, SlideMatcher.DefaultMaxSlidesPerDeck, maxSimilarityCells: 0);

        Assert.AreEqual(SlideMatchLimit.SimilarityCells, result.Limit);
        Assert.AreEqual(SlideMatchMethod.Id, result.Matches.Single().Method);
        Assert.AreEqual("Added Slide slide:300; Removed Slide slide:257", Describe(result));

        SlideMatchResult unlimited = SlideMatcher.Match(before, after, DiffOptions.Default);
        Assert.AreEqual(SlideMatchLimit.None, unlimited.Limit);
        Assert.AreEqual(2, unlimited.Matches.Count);
    }

    [TestMethod]
    public void BeyondTheSlideLimit_FallsBackToIdsAndCreationIds()
    {
        Presentation before = NewPresentation();
        AddSlide(before, 256, 1, "One");
        AddSlide(before, 257, 2, "Two");
        AddSlide(before, 258, null, "Three words here");
        Presentation after = NewPresentation();
        AddSlide(after, 256, 1, "One");
        AddSlide(after, 301, 2, "Two");
        AddSlide(after, 302, null, "Three words here");

        SlideMatchResult result = SlideMatcher.Match(before, after, DiffOptions.Default, maxSlidesPerDeck: 2, SlideMatcher.DefaultMaxSimilarityCells);

        Assert.AreEqual(SlideMatchLimit.SlidesPerDeck, result.Limit);
        CollectionAssert.AreEqual(
            new[] { SlideMatchMethod.Id, SlideMatchMethod.CreationId },
            result.Matches.Select(m => m.Method).ToArray());
        Assert.AreEqual("Added Slide slide:302; Removed Slide slide:258", Describe(result));
    }

    [TestMethod]
    public void Matching_DoesNotChangeTheDecksAndGivesTheSameResultEveryRun()
    {
        Presentation before = NewPresentation();
        Presentation after = NewPresentation();
        for (uint k = 0; k < 12; k++)
        {
            // Every slide is like every other, so ties decide the pairs.
            AddSlide(before, 256 + k, null, "Same template text " + (k % 3).ToString(CultureInfo.InvariantCulture));
            AddSlide(after, 600 - k, null, "Same template text " + ((k + 1) % 3).ToString(CultureInfo.InvariantCulture));
        }

        long beforeVersion = before.Version;
        long afterVersion = after.Version;

        SlideMatchResult first = SlideMatcher.Match(before, after, DiffOptions.Default);
        SlideMatchResult second = SlideMatcher.Match(before, after, DiffOptions.Default);

        Assert.AreEqual(beforeVersion, before.Version);
        Assert.AreEqual(afterVersion, after.Version);
        CollectionAssert.AreEqual(first.Matches.ToArray(), second.Matches.ToArray());
        CollectionAssert.AreEqual(first.Changes.ToArray(), second.Changes.ToArray());
        Assert.AreEqual(12, first.Matches.Count);
        Assert.IsTrue(first.Matches.All(m => m.Method == SlideMatchMethod.Similarity && m.Score == 1.0));
    }

    [TestMethod]
    public void EmptyDecks_GiveNoMatchesAndNoChanges()
    {
        SlideMatchResult result = SlideMatcher.Match(NewPresentation(), NewPresentation(), DiffOptions.Default);

        Assert.AreEqual(0, result.Matches.Count);
        Assert.AreEqual(0, result.Changes.Count);
    }

    // ------------------------------------------------------------------ Similarity parts

    [TestMethod]
    public void Similarity_EqualFeaturesScoreOne()
    {
        Similarity.Features a = Features("Hello, world! A title", kinds: [1, 2, 2]);

        Assert.AreEqual(1.0, Similarity.Score(a, a), 1e-12);
    }

    [TestMethod]
    public void Similarity_IdeographsAndKanaAreWordsOfTheirOwn()
    {
        // 今日は良い天気 and 今日は悪い天気 are seven words each; their 3-shingles share 今日は and い天気 of eight in all: J = 2 / 8.
        Similarity.Features a = Features("今日は良い天気");
        Similarity.Features b = Features("今日は悪い天気");

        Assert.AreEqual((0.5 * 2 / 8) + 0.3 + 0.2, Similarity.Score(a, b), 1e-12);
    }

    [TestMethod]
    public void Similarity_PunctuationAndSpacingDoNotMakeWords()
    {
        Similarity.Features a = Features("alpha, beta;  gamma!");
        Similarity.Features b = Features("alpha beta gamma");

        Assert.AreEqual(1.0, Similarity.Score(a, b), 1e-12);
    }

    [TestMethod]
    public void Similarity_KindTokensCompareAsMultisets()
    {
        // {1, 2, 2} and {2, 2, 3}: smaller counts 0 + 2 + 0 = 2, larger counts 1 + 2 + 1 = 4.
        Similarity.Features a = Features(string.Empty, kinds: [2, 1, 2]);
        Similarity.Features b = Features(string.Empty, kinds: [3, 2, 2]);

        Assert.AreEqual(0.5 + 0.3 + (0.2 * 2 / 4), Similarity.Score(a, b), 1e-12);
    }

    [TestMethod]
    public void Similarity_GeometryIsTheIoUOfTheCoveredCells()
    {
        // A 3,200 x 3,200 area gives cells of 100; centres at 50 + 100k. The left half [0, 1600) covers columns 0..15 and the band
        // [800, 2400) columns 8..23, both over every row: 8 shared columns of 24 covered, IoU = 1 / 3.
        var left = new Similarity.FeatureBuilder(caseSensitive: true, 3200, 3200);
        left.AddBox(0, 0, 1600, 3200);
        var band = new Similarity.FeatureBuilder(caseSensitive: true, 3200, 3200);
        band.AddBox(800, 0, 1600, 3200);

        Assert.AreEqual(1.0 / 3, Similarity.GridIoU(left.Build().Grid, band.Build().Grid), 1e-12);
        Assert.AreEqual(0.5 + (0.3 / 3) + 0.2, Similarity.Score(left.Build(), band.Build()), 1e-12);
    }

    [TestMethod]
    public void Similarity_BoxesOutsideTheAreaOrEmptyCoverNothing()
    {
        var builder = new Similarity.FeatureBuilder(caseSensitive: true, 3200, 3200);
        builder.AddBox(-5000, 0, 1000, 3200);
        builder.AddBox(100, 100, 0, 500);
        builder.AddBox(long.MaxValue - 10, long.MaxValue - 10, 5, 5);

        Assert.IsTrue(builder.Build().Grid.ToArray().All(word => word == 0));
    }

    [TestMethod]
    public void TryScore_AgreesWithScoreAndPrunesBelowTheThreshold()
    {
        Similarity.Features a = Features("one two three four five six seven eight");
        Similarity.Features b = Features("one two three");
        double score = Similarity.Score(a, b);

        Assert.IsTrue(Similarity.TryScore(a, b, score, out double accepted));
        Assert.AreEqual(score, accepted);
        Assert.IsFalse(Similarity.TryScore(a, b, score + 0.01, out double rejected));
        Assert.AreEqual(0.0, rejected);
    }

    private static Similarity.Features Features(string text, int[]? kinds = null)
    {
        var builder = new Similarity.FeatureBuilder(caseSensitive: true, 0, 0);
        builder.AddText(text);
        foreach (int kind in kinds ?? [])
        {
            builder.AddKindToken(kind);
        }

        return builder.Build();
    }

    // ------------------------------------------------------------------ Hungarian method against brute force

    [TestMethod]
    public void Hungarian_MatchesBruteForceOnSquareMatrices()
    {
        var random = new Random(4001);
        for (int trial = 0; trial < 300; trial++)
        {
            // Small ranges make many ties; larger ones make unique optima.
            int range = trial % 3 == 0 ? 4 : 1000;
            long[] weights = RandomWeights(random, 6, 6, range);

            int[] assignment = HungarianAssignment.Maximize(weights, 6, 6);

            AssertValidAssignment(assignment, 6, 6, allRowsAssigned: true);
            Assert.AreEqual(BruteForceBest(weights, 6, 6), Total(weights, 6, assignment), "trial " + trial.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Hungarian_MatchesBruteForceOnRectangularMatrices()
    {
        var random = new Random(4002);
        foreach ((int rows, int columns) in new[] { (4, 6), (6, 4), (1, 6), (6, 1), (3, 5) })
        {
            for (int trial = 0; trial < 60; trial++)
            {
                long[] weights = RandomWeights(random, rows, columns, trial % 2 == 0 ? 3 : 500);

                int[] assignment = HungarianAssignment.Maximize(weights, rows, columns);

                AssertValidAssignment(assignment, rows, columns, allRowsAssigned: rows <= columns);
                Assert.AreEqual(BruteForceBest(weights, rows, columns), Total(weights, columns, assignment));
            }
        }
    }

    [TestMethod]
    public void Hungarian_HandlesNegativeWeightsAndEmptyMatrices()
    {
        long[] weights = [-5, -1, -2, -8];
        int[] assignment = HungarianAssignment.Maximize(weights, 2, 2);

        // Row 0 to column 1 (-1) and row 1 to column 0 (-2): -3 beats -5 + -8.
        int[] expected = [1, 0];
        CollectionAssert.AreEqual(expected, assignment);
        Assert.AreEqual(0, HungarianAssignment.Maximize([], 0, 4).Length);
        CollectionAssert.AreEqual(new[] { -1, -1 }, HungarianAssignment.Maximize([], 2, 0));
    }

    [TestMethod]
    public void Hungarian_EqualWeightsGiveTheDiagonal()
    {
        long[] weights = new long[25];
        weights.AsSpan().Fill(7);

        int[] diagonal = [0, 1, 2, 3, 4];
        CollectionAssert.AreEqual(diagonal, HungarianAssignment.Maximize(weights, 5, 5));
    }

    [TestMethod]
    public void Hungarian_RejectsBadArguments()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HungarianAssignment.Maximize(new long[5], 2, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HungarianAssignment.Maximize([HungarianAssignment.MaxWeight + 1], 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => HungarianAssignment.Maximize([], -1, 0));
    }

    private static long[] RandomWeights(Random random, int rows, int columns, int range)
    {
        long[] weights = new long[rows * columns];
        for (int k = 0; k < weights.Length; k++)
        {
            weights[k] = random.Next(range);
        }

        return weights;
    }

    private static void AssertValidAssignment(int[] assignment, int rows, int columns, bool allRowsAssigned)
    {
        Assert.AreEqual(rows, assignment.Length);
        var used = new HashSet<int>();
        int assigned = 0;
        foreach (int column in assignment)
        {
            if (column < 0)
            {
                Assert.IsFalse(allRowsAssigned, "Every row is assigned when there are at least as many columns.");
                continue;
            }

            Assert.IsTrue(column < columns);
            Assert.IsTrue(used.Add(column), "A column is assigned twice.");
            assigned++;
        }

        Assert.AreEqual(Math.Min(rows, columns), assigned);
    }

    private static long Total(long[] weights, int columns, int[] assignment)
    {
        long total = 0;
        for (int row = 0; row < assignment.Length; row++)
        {
            if (assignment[row] >= 0)
            {
                total += weights[(row * columns) + assignment[row]];
            }
        }

        return total;
    }

    // The best total over every one-to-one map of min(rows, columns) rows to columns, by exhaustive search.
    private static long BruteForceBest(long[] weights, int rows, int columns)
    {
        long best = long.MinValue;
        Search(0, new bool[columns], 0, 0);
        return best;

        void Search(int row, bool[] used, long total, int assigned)
        {
            if (row == rows)
            {
                if (assigned == Math.Min(rows, columns))
                {
                    best = Math.Max(best, total);
                }

                return;
            }

            // A row may stay unassigned only when there are more rows than columns.
            if (rows > columns)
            {
                Search(row + 1, used, total, assigned);
            }

            for (int column = 0; column < columns; column++)
            {
                if (!used[column])
                {
                    used[column] = true;
                    Search(row + 1, used, total + weights[(row * columns) + column], assigned + 1);
                    used[column] = false;
                }
            }
        }
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
