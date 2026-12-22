// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Diagnostics;
using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>T07.09.05: each invariant is broken behind the back of the model, and only its finding is reported.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-008")]
public sealed class ModelValidatorTests
{
    [TestMethod]
    public void ConsistentModel_HasNoFinding()
    {
        Assert.IsEmpty(Deck().ValidateModel());
    }

    [TestMethod]
    public void SlideWithoutLayout_BreaksInvariant1()
    {
        Presentation presentation = Deck();
        presentation.Slides[1].Layout = null;

        AssertFinding(presentation, "INV-DOM-1", "slide:257");
    }

    [TestMethod]
    public void DuplicateSlideId_BreaksInvariant2()
    {
        Presentation presentation = Deck();
        Set(typeof(SlideBase), presentation.Slides[1], "_pageId", 256u);

        AssertFinding(presentation, "INV-DOM-2", "deck");
    }

    [TestMethod]
    public void MasterWithoutLayout_AndNoMaster_BreakInvariant3()
    {
        Presentation presentation = Deck();
        var master = new SlideMaster(presentation);
        _ = presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);

        AssertFinding(presentation, "INV-DOM-3", ElementRef.Of(master).ToString());
        AssertFinding(Presentation.Create(), "INV-DOM-3", "deck");
    }

    [TestMethod]
    public void NotesWithoutNotesMaster_BreakInvariant4()
    {
        Presentation presentation = Deck();
        presentation.Slides[0].Notes = new NotesSlide(presentation);

        AssertFinding(presentation, "INV-DOM-4", "slide:256");
    }

    [TestMethod]
    public void SectionsThatDoNotCoverTheSlides_BreakInvariant5()
    {
        Presentation presentation = Deck();
        presentation.Sections.Add("All", presentation.Slides[0]).SetRun(0, 1);

        AssertFinding(presentation, "INV-DOM-5", "deck");
    }

    [TestMethod]
    public void CommentOfAnUnknownAuthor_BreaksInvariant6()
    {
        Presentation presentation = Deck();
        CommentAuthor author = presentation.CommentAuthors.Add("Ann", "A");
        _ = presentation.Slides[0].Comments.Add(author, "Text");
        Items(presentation.CommentAuthors).Clear();

        ModelFinding finding = presentation.ValidateModel().Single();
        Assert.AreEqual("INV-DOM-6", finding.Invariant);
        StringAssert.StartsWith(finding.Refs[0].ToString(), "slide:256", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LinkShowAndOutlineOfAMissingSlide_BreakInvariant7()
    {
        Presentation presentation = Deck();
        Slide gone = presentation.Slides[2];
        presentation.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(gone);
        _ = presentation.CustomShows.Add("Show", [gone]);
        presentation.ViewProperties.Outline = new OutlineViewProperties();
        presentation.ViewProperties.Outline.SetCollapsed(gone, collapsed: true);
        Items(presentation.Slides).RemoveAt(2);

        IReadOnlyList<ModelFinding> findings = presentation.ValidateModel();

        Assert.HasCount(3, findings);
        Assert.IsTrue(findings.All(static finding => finding.Invariant == "INV-DOM-7"));
        StringAssert.StartsWith(findings[0].Refs[0].ToString(), "slide:256", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DuplicateTag_BreaksInvariant8()
    {
        Presentation presentation = Deck();
        TagCollection tags = presentation.Slides[1].CustomData.Tags;
        tags.Add("ONE", "1");
        tags.Add("TWO", "2");
        ((List<Tag>)typeof(TagCollection).GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tags)!)[1] = tags[0];

        AssertFinding(presentation, "INV-DOM-8", "slide:257");
    }

    [TestMethod]
    public void FiveHundredSlides_AreCheckedInUnderFiveMilliseconds()
    {
        Presentation presentation = SlideEditDeck.New();
        _ = SlideEditDeck.AddSlides(presentation, 500);
        TimeSpan best = TimeSpan.MaxValue;
        for (int i = 0; i < 200; i++)
        {
            long start = Stopwatch.GetTimestamp();
            Assert.IsEmpty(presentation.ValidateModel());
            TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
            best = elapsed < best ? elapsed : best;
        }

        Assert.IsLessThan(5.0, best.TotalMilliseconds);
    }

    private static Presentation Deck()
    {
        Presentation presentation = SlideEditDeck.New();
        _ = SlideEditDeck.AddSlides(presentation, 3);
        return presentation;
    }

    private static void AssertFinding(Presentation presentation, string invariant, string reference)
    {
        ModelFinding finding = presentation.ValidateModel().Single();
        Assert.AreEqual(invariant, finding.Invariant);
        Assert.AreEqual(reference, finding.Refs.Single().ToString());
        Assert.AreNotEqual(string.Empty, finding.SuggestedFix);
        StringAssert.StartsWith(finding.ToString(), invariant + " (" + reference + "): ", StringComparison.Ordinal);
    }

    private static void Set(Type type, object target, string field, object value)
    {
        type.GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
    }

    private static IList Items<T>(ModelCollection<T> collection)
        where T : ModelNode
    {
        return (IList)typeof(ModelCollection<T>).GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(collection)!;
    }
}
