// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;
using static PowerSharp.Tests.Import.ImportDecks;

namespace PowerSharp.Tests.Import;

/// <summary>Tests of the copy of a slide within its presentation (T07.14.01, FR-DOM-280, FR-DOM-288).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-280")]
[Requirement("FR-DOM-288")]
public sealed class SlideClonerTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AddClone_CopiesTheSlideWithEverythingThatBelongsToIt(bool isLoaded)
    {
        using Presentation built = Create();
        using Presentation? loaded = isLoaded ? Reload(built) : null;
        Presentation deck = loaded ?? built;
        Slide source = deck.Slides[0];

        Slide copy = deck.Slides.AddClone(source);

        Assert.AreEqual(3, copy.Index);
        AssertCopy(source, copy);
        using Presentation again = Reload(deck);
        AssertCopy(again.Slides[0], again.Slides[3]);
        Assert.HasCount(1, again.Images);
        Assert.AreEqual("Slide A|Slide B|Slide C|Slide A", string.Join('|', Titles(again)));
    }

    [TestMethod]
    public void InsertClone_HasNewIdentities_AndKeepsTheIdsOfTheShapes()
    {
        using Presentation deck = Create();
        Slide source = deck.Slides[0];

        Slide copy = deck.Slides.InsertClone(1, source);

        Assert.AreEqual(1, copy.Index);
        Assert.AreEqual(1, deck.Slides.Count(slide => slide.Id == copy.Id));
        Assert.AreEqual(deck.Slides.Max(static slide => slide.Id), copy.Id);
        Assert.AreNotEqual(source.CreationId, copy.CreationId);
        Assert.AreNotEqual(source.Notes!.CreationId, copy.Notes!.CreationId);
        CollectionAssert.AreEqual(source.Shapes.Descendants().Select(static shape => shape.Id).ToArray(), copy.Shapes.Descendants().Select(static shape => shape.Id).ToArray());
        CollectionAssert.AreEqual(source.Shapes.Descendants().Select(static shape => shape.CreationId).ToArray(), copy.Shapes.Descendants().Select(static shape => shape.CreationId).ToArray());
        Assert.AreNotEqual(source.Comments[0].RefNumber, copy.Comments[0].RefNumber);
    }

    [TestMethod]
    public void AnEditOfTheCopy_DoesNotReachTheOriginal()
    {
        using Presentation deck = Create();
        Slide source = deck.Slides[0];
        Slide copy = deck.Slides.AddClone(source);

        SetText(copy, 0, "Changed");
        copy.Notes!.Text = "Changed";
        copy.Comments[0].Text = "Changed";
        copy.Transition!.Set(TransitionKind.Push);
        copy.CustomData.Tags.Add("NEW", "x");
        copy.Shapes.Shapes.RemoveAt(copy.Shapes.Shapes.Count - 1);

        Assert.AreEqual("Slide A", TitleOf(source));
        Assert.AreEqual("Notes of A", source.Notes!.Text);
        Assert.AreEqual("Look", source.Comments[0].Text);
        Assert.AreEqual(TransitionKind.Fade, source.Transition!.Kind);
        Assert.HasCount(1, source.CustomData.Tags);
        Assert.HasCount(5, source.Shapes.Shapes);
    }

    [TestMethod]
    public void TheOptions_LeaveOutCommentsAndNotes()
    {
        using Presentation deck = Create();

        Slide copy = deck.Slides.AddClone(deck.Slides[0], new CloneOptions { IncludeComments = false, IncludeNotes = false });

        Assert.IsEmpty(copy.Comments);
        Assert.IsNull(copy.Notes);
        Assert.HasCount(1, deck.CommentAuthors[0].Comments);
    }

    [TestMethod]
    [DataRow(0, "D,A|B,C")]
    [DataRow(1, "A,D|B,C")]
    [DataRow(2, "A|B,D,C")]
    [DataRow(3, "A|B,C,D")]
    public void WithoutASection_TheCopyJoinsTheSectionOfTheSlideBefore(int index, string expected)
    {
        using Presentation deck = Create();
        _ = deck.Sections.Add("One", deck.Slides[0]);
        _ = deck.Sections.Add("Two", deck.Slides[1]);

        Slide copy = deck.Slides.InsertClone(index, deck.Slides[0]);

        SetText(copy, 0, "Slide D");
        Assert.AreEqual(expected, Sections(deck));
    }

    [TestMethod]
    [DataRow(0, "A|D,B,C")]
    [DataRow(2, "A|B,D,C")]
    [DataRow(3, "A|B,C,D")]
    public void WithASection_TheCopyJoinsIt(int index, string expected)
    {
        using Presentation deck = Create();
        _ = deck.Sections.Add("One", deck.Slides[0]);
        Section two = deck.Sections.Add("Two", deck.Slides[1]);

        Slide copy = deck.Slides.InsertClone(index, deck.Slides[0], new CloneOptions { TargetSection = two });

        SetText(copy, 0, "Slide D");
        Assert.AreEqual(expected, Sections(deck));
    }

    [TestMethod]
    public void AddClone_IsOneStepForUndoAndRedo()
    {
        using Presentation deck = Create();
        _ = Save(deck);
        PresentationHistory history = History(deck);
        long version = deck.Version;

        Slide copy = deck.Slides.AddClone(deck.Slides[0]);
        Assert.AreEqual(version + 1, deck.Version);
        byte[] saved = Save(deck);
        _ = history.Undo();

        Assert.HasCount(3, deck.Slides);
        Assert.HasCount(1, deck.CommentAuthors[0].Comments);
        Assert.IsFalse(history.CanUndo);
        _ = history.Redo();
        Assert.AreSame(copy, deck.Slides[3]);
        Assert.HasCount(2, deck.CommentAuthors[0].Comments);
        CollectionAssert.AreEqual(saved, Save(deck));
    }

    [TestMethod]
    [Requirement("FR-DOM-283")]
    public void TheCopyOfAnAnimatedSlide_KeepsTimingAndSounds()
    {
        const string Timing = "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"/></p:par></p:tnLst></p:timing>";
        using Presentation deck = AnimationDeck.Load(AnimationDeck.Build(Timing));

        Slide copy = deck.Slides.AddClone(deck.Slides[0]);

        Assert.IsNotNull(copy.Timing);
        using Presentation again = Reload(deck);
        Assert.IsNotNull(again.Slides[^1].Timing);
    }

    [TestMethod]
    public void AControl_IsCopiedWithItsProperties()
    {
        using Presentation deck = Create();
        _ = deck.Slides[1].Controls.AddWindowsMediaPlayer(Box(1), new Uri("https://example.com/a.wmv"));
        using Presentation loaded = Reload(deck);

        _ = loaded.Slides.AddClone(loaded.Slides[1]);

        using Presentation again = Reload(loaded);
        ActiveXControl original = again.Slides[1].Controls.Single();
        ActiveXControl control = again.Slides[3].Controls.Single();
        Assert.AreEqual(original.Name, control.Name);
        Assert.AreEqual(original.ClassId, control.ClassId);
        Assert.AreEqual(original.Frame, control.Frame);
        Assert.AreEqual(original.Properties.Count, control.Properties.Count);
    }

    [TestMethod]
    public void WrongArguments_AreRefused_AndNothingChanges()
    {
        using Presentation deck = Create();
        using Presentation other = Create();
        Slide removed = deck.Slides[2];
        deck.Slides.RemoveAt(2);
        Section foreign = other.Sections.Append("Elsewhere");
        long version = deck.Version;

        Assert.ThrowsExactly<ArgumentNullException>(() => deck.Slides.AddClone(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Slides.InsertClone(3, deck.Slides[0]));
        Assert.ThrowsExactly<ArgumentException>(() => deck.Slides.AddClone(removed));
        Assert.ThrowsExactly<ArgumentException>(() => deck.Slides.AddClone(deck.Slides[0], new CloneOptions { TargetSection = foreign }));
        Assert.AreEqual(version, deck.Version);
    }

    private static void AssertCopy(Slide source, Slide copy)
    {
        Assert.AreSame(source.Layout, copy.Layout);
        Assert.AreEqual(source.Name, copy.Name);
        Assert.IsTrue(copy.Hidden);
        Assert.AreEqual("Slide A", TitleOf(copy));
        Assert.AreEqual(source.Shapes.Shapes.OfType<PictureFrame>().Single().Fill, copy.Shapes.Shapes.OfType<PictureFrame>().Single().Fill);
        Assert.AreSame(source.HomePresentation.Slides[1], RunLink(copy).TargetSlide);
        Assert.AreSame(source.HomePresentation.Slides[2], ShapeLink(copy).TargetSlide);
        Assert.AreNotSame(source.Notes, copy.Notes);
        Assert.AreEqual("Notes of A", copy.Notes!.Text);
        Comment comment = copy.Comments.Single();
        Assert.AreEqual("Look", comment.Text);
        Assert.AreEqual(Written, comment.Created);
        Assert.AreEqual("Ada", comment.Author.Name);
        Assert.AreEqual("Done", comment.Replies.Single().Text);
        Assert.AreEqual("opening", copy.CustomData.Tags["KIND"]);
        Assert.AreSame(source.CustomData.Parts.Single(), copy.CustomData.Parts.Single());
        Assert.AreEqual(TransitionKind.Fade, copy.Transition!.Kind);
        Assert.AreEqual("chime.wav", ((StartTransitionSound)copy.Transition.Sound!).Name);
    }

    private static string Sections(Presentation deck)
    {
        return string.Join('|', deck.Sections.Select(static section => string.Join(',', section.Slides.Select(static slide => TitleOf(slide)[^1]))));
    }
}
