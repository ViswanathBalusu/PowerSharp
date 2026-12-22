// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Diffing;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diff;

/// <summary>
/// Shape matching within matched slides (T40.01.03, FR-ENH-002): shape ID, then creation ID, then similarity, over the whole shape tree;
/// z-order and group changes are moves.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-002")]
public sealed class ShapeMatcherTests
{
    private static readonly Guid s_seed = new("5b8e2c71-0f4d-4a63-9e1a-7c2d84b6f309");

    // A slide of its own deck with one text box per text, side by side. Equal calls give equal shape IDs and creation IDs.
    private static Slide NewSlide(params string[] texts)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new Slide(presentation) { PageId = 256 };
        Assert.IsTrue(presentation.PageIds.TryReserve(PageKind.Slide, 256));
        presentation.Slides.AttachLast(slide);
        for (int i = 0; i < texts.Length; i++)
        {
            _ = slide.Shapes.Shapes.AddTextBox(Box(i), texts[i]);
        }

        return slide;
    }

    private static Rect2D Box(int column, long shift = 0)
    {
        return new Rect2D(new Length((column * 2_000_000L) + shift), new Length(1_000_000), new Length(1_000_000), new Length(500_000));
    }

    private static ShapeMatchResult Match(Slide before, Slide after)
    {
        return ShapeMatcher.Match(before, after, DiffOptions.Default);
    }

    private static string Describe(ShapeMatchResult result)
    {
        return string.Join("; ", result.Changes.Select(c => c.ToString()));
    }

    [TestMethod]
    public void SameIds_MatchByIdWithoutChanges()
    {
        ShapeMatchResult result = Match(NewSlide("Alpha", "Beta"), NewSlide("Alpha changed", "Something else"));

        CollectionAssert.AreEqual(
            new[] { new ShapeMatch(0, 0, ShapeMatchMethod.Id, 1.0), new ShapeMatch(1, 1, ShapeMatchMethod.Id, 1.0) },
            result.Matches.ToArray());
        Assert.AreEqual(0, result.Changes.Count, Describe(result));
    }

    [TestMethod]
    public void RepairedIds_MatchByCreationId()
    {
        Slide before = NewSlide("Alpha", "Beta");
        Slide after = NewSlide("New words", "Other words");
        after.Shapes.Shapes[0].Id = 40;
        after.Shapes.Shapes[1].Id = before.Shapes.Shapes[0].Id;

        ShapeMatchResult result = Match(before, after);

        CollectionAssert.AreEqual(
            new[] { new ShapeMatch(0, 0, ShapeMatchMethod.CreationId, 1.0), new ShapeMatch(1, 1, ShapeMatchMethod.CreationId, 1.0) },
            result.Matches.ToArray());
        Assert.AreEqual(0, result.Changes.Count, Describe(result));
    }

    [TestMethod]
    public void NewIdsAndNoCreationIds_MatchBySimilarity()
    {
        Slide before = NewSlide("Quarterly revenue grew strongly", "Questions and answers");
        Slide after = NewSlide("Questions and answers", "Quarterly revenue grew strongly");
        foreach (Slide slide in new[] { before, after })
        {
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                shape.CreationId = null;
            }
        }

        // The after shapes trade places, so each text keeps its box.
        ((AutoShape)after.Shapes.Shapes[0]).DeclaredTransform = ((AutoShape)before.Shapes.Shapes[1]).DeclaredTransform;
        ((AutoShape)after.Shapes.Shapes[1]).DeclaredTransform = ((AutoShape)before.Shapes.Shapes[0]).DeclaredTransform;
        after.Shapes.Shapes[0].Id = 40;
        after.Shapes.Shapes[1].Id = 41;

        ShapeMatchResult result = Match(before, after);

        Assert.AreEqual(2, result.Matches.Count, Describe(result));
        Assert.AreEqual(new ShapeMatch(1, 0, ShapeMatchMethod.Similarity, result.Matches[0].Score), result.Matches[0]);
        Assert.AreEqual(new ShapeMatch(0, 1, ShapeMatchMethod.Similarity, result.Matches[1].Score), result.Matches[1]);
        Assert.AreEqual(1.0, result.Matches[0].Score, 1e-12);
        Assert.AreEqual(1, result.Changes.Count, Describe(result));
        Assert.AreEqual(DiffChangeKind.Moved, result.Changes[0].Kind);
    }

    [TestMethod]
    public void DifferentTextElsewhere_IsRemovedAndAdded()
    {
        Slide before = NewSlide("Quarterly revenue grew strongly");
        Slide after = NewSlide("An unrelated welcome message");
        after.Shapes.Shapes[0].Id = 40;
        after.Shapes.Shapes[0].CreationId = null;

        ShapeMatchResult result = Match(before, after);

        Assert.AreEqual(0, result.Matches.Count);
        CollectionAssert.AreEqual(
            new[] { DiffChangeKind.Added, DiffChangeKind.Removed },
            result.Changes.Select(c => c.Kind).ToArray());
    }

    [TestMethod]
    public void BroughtToFront_IsOneMove()
    {
        Slide before = NewSlide("One", "Two", "Three");
        Slide after = NewSlide("One", "Two", "Three");
        after.Shapes.Shapes.BringToFront(after.Shapes.Shapes[0]);

        ShapeMatchResult result = Match(before, after);

        Assert.AreEqual(3, result.Matches.Count);
        DiffChange change = result.Changes.Single();
        Assert.AreEqual(DiffChangeKind.Moved, change.Kind);
        Assert.AreEqual("{\"parent\":null,\"index\":0}", change.BeforeValue!.Value.GetRawText());
        Assert.AreEqual("{\"parent\":null,\"index\":2}", change.AfterValue!.Value.GetRawText());
    }

    [TestMethod]
    public void MovedIntoAGroup_IsOneMove()
    {
        Slide before = NewSlide("One", "Two", "Three");
        GroupShape oldGroup = before.Shapes.Group([before.Shapes.Shapes[0], before.Shapes.Shapes[1]]);
        Slide after = NewSlide("One", "Two", "Three");
        GroupShape newGroup = after.Shapes.Group([after.Shapes.Shapes[0], after.Shapes.Shapes[1]]);
        Shape third = after.Shapes.Shapes.Single(s => s != newGroup);
        third.MoveTo(newGroup.Shapes, 2);

        ShapeMatchResult result = Match(before, after);

        Assert.AreEqual(4, result.Matches.Count, Describe(result));
        Assert.AreEqual(oldGroup.Id, newGroup.Id);
        DiffChange change = result.Changes.Single();
        Assert.AreEqual(DiffChangeKind.Moved, change.Kind);
        Assert.AreEqual("{\"parent\":null,\"index\":1}", change.BeforeValue!.Value.GetRawText());
        Assert.AreEqual(
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{{\"parent\":{newGroup.Id},\"index\":2}}"),
            change.AfterValue!.Value.GetRawText());
    }

    [TestMethod]
    public void Grouping_AddsTheGroupAndMovesItsMembers()
    {
        Slide before = NewSlide("One", "Two");
        Slide after = NewSlide("One", "Two");
        _ = after.Shapes.Group([after.Shapes.Shapes[0], after.Shapes.Shapes[1]]);

        ShapeMatchResult result = Match(before, after);

        CollectionAssert.AreEqual(
            new[] { DiffChangeKind.Added, DiffChangeKind.Moved, DiffChangeKind.Moved },
            result.Changes.Select(c => c.Kind).ToArray(),
            Describe(result));
    }

    [TestMethod]
    public void BeyondTheLimits_OnlyIdsMatch()
    {
        Slide before = NewSlide("Same words here");
        Slide after = NewSlide("Same words here");
        after.Shapes.Shapes[0].Id = 40;
        after.Shapes.Shapes[0].CreationId = null;

        ShapeMatchResult bySlide = ShapeMatcher.Match(before, after, DiffOptions.Default, 0, 100);
        ShapeMatchResult byCells = ShapeMatcher.Match(before, after, DiffOptions.Default, 100, 0);

        Assert.AreEqual(ShapeMatchLimit.ShapesPerSlide, bySlide.Limit);
        Assert.AreEqual(ShapeMatchLimit.SimilarityCells, byCells.Limit);
        Assert.AreEqual(0, bySlide.Matches.Count + byCells.Matches.Count);
        Assert.AreEqual(1, Match(before, after).Matches.Count);
    }
}
