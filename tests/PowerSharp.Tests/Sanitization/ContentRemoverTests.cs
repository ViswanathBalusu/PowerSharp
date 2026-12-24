// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Inspection;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Sanitizing;

/// <summary>Tests of the removal of hidden and review content (T40.14.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-082")]
public sealed class ContentRemoverTests
{
    [TestMethod]
    public void HiddenSlides_Go_AndTheOthersKeepTheirIdsAndSections()
    {
        using Presentation deck = ScanDecks.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]);
        _ = deck.Slides.Add(deck.Layouts[^1]);
        deck.Slides[1].Hidden = true;
        Section section = deck.Sections.Add("All", deck.Slides[0]);
        uint[] ids = [deck.Slides[0].PageId, deck.Slides[2].PageId];
        string hidden = ElementRef.Of(deck.Slides[1]).ToString();

        SanitizeResult result = deck.Sanitize(SanitizeCategory.HiddenSlides);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.AreEqual(hidden, result.Removals.Single().Refs.Single().ToString());
        Assert.IsEmpty(result.NotRemoved);
        foreach (Presentation each in new[] { deck, loaded })
        {
            CollectionAssert.AreEqual(ids, each.Slides.Select(static slide => slide.PageId).ToArray());
            Assert.HasCount(2, each.Sections.Single().Slides);
        }

        Assert.AreEqual("All", section.Name);
    }

    [TestMethod]
    public void Comments_GoWithTheirReplies_AndTheAuthors()
    {
        using Presentation deck = ScanDecks.Create();
        CommentAuthor author = deck.CommentAuthors.Add("Reviewer", "R");
        Comment comment = deck.Slides[0].Comments.Add(author, "First");
        _ = comment.AddReply(author, "Second");
        _ = deck.CommentAuthors.Add("Nobody", "N");

        _ = deck.Sanitize(SanitizeCategory.Comments);
        using Presentation loaded = deck.SaveAndLoad();

        Assert.IsEmpty(loaded.CommentAuthors);
        Assert.IsEmpty(loaded.Slides[0].Comments);
        Assert.IsFalse(Formats.Pptx.Objects.ObjectDecks.PartNames(deck.Bytes()).Any(static name => name.Contains("omment", StringComparison.Ordinal) || name.Contains("authors", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void SpeakerNotes_GoWithTheirPages()
    {
        using Presentation deck = ScanDecks.Create();
        deck.Slides[0].EnsureNotes().Text = "Remember";

        SanitizeResult result = deck.Sanitize(SanitizeCategory.SpeakerNotes);

        Assert.HasCount(1, result.Removals);
        Assert.IsNull(deck.Slides[0].Notes);
        Assert.IsFalse(Formats.Pptx.Objects.ObjectDecks.PartNames(deck.Bytes()).Any(static name => name.Contains("notesSlide", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void HiddenShapes_GoFromGroupsAndLayoutsToo()
    {
        using Presentation deck = ScanDecks.Create();
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        AutoShape first = shapes.AddTextBox(ScanDecks.Box, "first");
        AutoShape second = shapes.AddTextBox(ScanDecks.Box, "second");
        _ = deck.Slides[0].Shapes.Group([first, second]);
        second.IsHidden = true;
        deck.Layouts[^1].Shapes.Shapes.AddTextBox(ScanDecks.Box, "layout").IsHidden = true;

        SanitizeResult result = deck.Sanitize(SanitizeCategory.HiddenShapes);

        Assert.HasCount(2, result.Removals);
        Assert.IsNull(second.Presentation);
        Assert.IsNotNull(first.Presentation);
        Assert.IsFalse(deck.Counts().ContainsKey(InspectionCategory.HiddenShapes));
        deck.SaveAndLoad().Dispose();
    }

    [TestMethod]
    [DataRow(SanitizeCategory.OffSlideContent, InspectionCategory.OffSlideContent)]
    [DataRow(SanitizeCategory.CoveredShapes, InspectionCategory.CoveredShapes)]
    [DataRow(SanitizeCategory.TinyOrTransparentText, InspectionCategory.TinyOrTransparentText)]
    public void WhatNobodySees_Goes_AndNothingElse(SanitizeCategory category, InspectionCategory inspected)
    {
        using Presentation deck = SanitizeAssert.Seeded();
        int shapes = deck.Slides[0].Shapes.Shapes.Count;

        SanitizeResult result = deck.Sanitize(category);

        Assert.HasCount(1, result.Removals);
        Assert.IsFalse(deck.Counts().ContainsKey(inspected));
        Assert.AreEqual(category == SanitizeCategory.TinyOrTransparentText ? shapes : shapes - 1, deck.Slides[0].Shapes.Shapes.Count);
        deck.SaveAndLoad().Dispose();
    }

    [TestMethod]
    public void UnreadableText_GoesFromItsParagraph_AndTheReadableTextStays()
    {
        using Presentation deck = ScanDecks.Create();
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Shown ");
        Run small = box.TextBody!.Paragraphs[0].AppendRun("small");
        small.Properties.Size = Length.FromPoints(1);

        _ = deck.Sanitize(SanitizeCategory.TinyOrTransparentText);

        Assert.AreEqual("Shown ", box.TextBody.GetPlainText());
    }
}
