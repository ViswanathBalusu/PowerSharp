// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the hyperlink slots of a shape: <c>ClickAction</c> and <c>HoverAction</c> and the remapping of their targets
/// when a shape is copied (T09.01.04, FR-SHP-025, SR-SHP-020, FR-DOM-224, FR-DOM-225).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-025")]
[Requirement("FR-DOM-224")]
[Requirement("FR-DOM-225")]
public sealed class ShapeHyperlinkTests
{
    private static readonly Guid s_seed = new("7a1c4e92-3b6d-4f08-9e55-1d2c3b4a5f60");

    // ---- Fixtures ----

    // A presentation with two slides; the shape is a child of the first slide's tree, so its mutations are versioned.
    private static (Presentation Presentation, Slide First, Slide Second, GroupShape Shape) NewDeck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        var shape = new GroupShape { Id = 2 };
        first.Shapes.Shapes.AttachLast(shape);
        return (presentation, first, second, shape);
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static GroupShape NewCopyIn(Slide slide)
    {
        var copy = new GroupShape { Id = 5 };
        slide.Shapes.Shapes.AttachLast(copy);
        return copy;
    }

    // ---- Defaults, set and clear ----

    [TestMethod]
    public void NewShape_HasNoClickAndNoHoverAction()
    {
        var shape = new GroupShape();

        Assert.IsNull(shape.ClickAction);
        Assert.IsNull(shape.HoverAction);
    }

    [TestMethod]
    public void ClickAndHoverAction_HoldTheValuesAssignedIndependently()
    {
        var shape = new GroupShape();
        Hyperlink url = Hyperlink.ToUrl("https://example.com/a?b=c") with { Tooltip = "go", TargetFrame = "_blank", HighlightClick = true };
        Hyperlink next = Hyperlink.NextSlide;

        shape.ClickAction = url;
        shape.HoverAction = next;

        Assert.AreSame(url, shape.ClickAction);
        Assert.AreSame(next, shape.HoverAction);
        Assert.AreEqual("go", shape.ClickAction!.Tooltip);
        Assert.AreEqual("https://example.com/a?b=c", shape.ClickAction.Url);
    }

    [TestMethod]
    public void ClickAndHoverAction_AcceptEveryKindOfActionWithoutAPresentation()
    {
        var shape = new GroupShape();
        Hyperlink[] links =
        [
            Hyperlink.None, Hyperlink.NextSlide, Hyperlink.PreviousSlide, Hyperlink.FirstSlide, Hyperlink.LastSlide,
            Hyperlink.LastViewedSlide, Hyperlink.EndShow, Hyperlink.StartStopMedia, Hyperlink.ToUrl("mailto:a@example.com"),
            Hyperlink.OpenFile("c:/a.txt"), Hyperlink.OpenPresentation("b.pptx", 3), Hyperlink.RunMacro("M"),
            Hyperlink.RunProgram("p.exe"), Hyperlink.InvokeOleVerb(-1), Hyperlink.Unknown("ppaction://x", "t"),
        ];

        foreach (Hyperlink link in links)
        {
            shape.ClickAction = link;
            shape.HoverAction = link;

            Assert.AreSame(link, shape.ClickAction);
            Assert.AreSame(link, shape.HoverAction);
        }
    }

    [TestMethod]
    public void Clearing_SetsNull_AndLeavesTheOtherSlotAlone()
    {
        var shape = new GroupShape
        {
            ClickAction = Hyperlink.ToUrl("https://example.com"),
            HoverAction = Hyperlink.EndShow,
        };

        shape.ClickAction = null;

        Assert.IsNull(shape.ClickAction);
        Assert.AreSame(Hyperlink.EndShow, shape.HoverAction);

        shape.HoverAction = null;

        Assert.IsNull(shape.HoverAction);
    }

    [TestMethod]
    public void None_IsAStoredActionDistinctFromNull()
    {
        var shape = new GroupShape { ClickAction = Hyperlink.None };

        Assert.IsNotNull(shape.ClickAction);
        Assert.AreEqual(HyperlinkActionType.NoAction, shape.ClickAction.ActionType);

        shape.ClickAction = null;

        Assert.IsNull(shape.ClickAction);
    }

    [TestMethod]
    public void Replacing_UsesWithToChangeOnePropertyOfTheLink()
    {
        var shape = new GroupShape { ClickAction = Hyperlink.ToUrl("https://example.com") };

        shape.ClickAction = shape.ClickAction with { Tooltip = "new" };

        Assert.AreEqual("new", shape.ClickAction.Tooltip);
        Assert.AreEqual("https://example.com", shape.ClickAction.Url);
    }

    // ---- Versioning ----

    [TestMethod]
    public void Setters_BumpTheVersionOncePerRealChangeAndNotForEqualValues()
    {
        (Presentation presentation, _, _, GroupShape shape) = NewDeck();
        using (presentation)
        {
            long version = presentation.Version;

            shape.ClickAction = Hyperlink.ToUrl("https://example.com");
            Assert.AreEqual(version + 1, presentation.Version);

            shape.ClickAction = Hyperlink.ToUrl("https://example.com");
            Assert.AreEqual(version + 1, presentation.Version, "An equal link changes nothing.");

            shape.ClickAction = Hyperlink.ToUrl("https://example.com") with { Tooltip = "t" };
            Assert.AreEqual(version + 2, presentation.Version);

            shape.HoverAction = Hyperlink.NextSlide;
            Assert.AreEqual(version + 3, presentation.Version);

            shape.ClickAction = null;
            Assert.AreEqual(version + 4, presentation.Version);

            shape.ClickAction = null;
            shape.HoverAction = Hyperlink.NextSlide;
            Assert.AreEqual(version + 4, presentation.Version);
        }
    }

    // ---- Slide targets (FR-DOM-225) ----

    [TestMethod]
    public void SlideTarget_OfTheSamePresentation_IsAccepted()
    {
        (Presentation presentation, _, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        {
            shape.ClickAction = Hyperlink.ToSlide(second);

            Assert.AreSame(second, shape.ClickAction!.TargetSlide);
        }
    }

    [TestMethod]
    public void SlideTarget_OfAnotherPresentation_ThrowsAndChangesNothing()
    {
        (Presentation presentation, _, _, GroupShape shape) = NewDeck();
        using (presentation)
        using (var other = Presentation.Create(new CreateOptions { IdSeed = s_seed }))
        {
            Slide foreign = AddSlide(other);
            shape.ClickAction = Hyperlink.FirstSlide;
            long version = presentation.Version;

            Assert.ThrowsExactly<ArgumentException>(() => shape.ClickAction = Hyperlink.ToSlide(foreign));
            Assert.ThrowsExactly<ArgumentException>(() => shape.HoverAction = Hyperlink.ToSlide(foreign));

            Assert.AreSame(Hyperlink.FirstSlide, shape.ClickAction);
            Assert.IsNull(shape.HoverAction);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void SlideTarget_ThatIsNotInAnyPresentation_IsRefusedByAShapeOfAPresentation()
    {
        (Presentation presentation, _, _, GroupShape shape) = NewDeck();
        using (presentation)
        {
            var detached = new Slide(presentation);

            Assert.ThrowsExactly<ArgumentException>(() => shape.ClickAction = Hyperlink.ToSlide(detached));
            Assert.IsNull(shape.ClickAction);
        }
    }

    [TestMethod]
    public void SlideTarget_OnADetachedShape_IsAccepted()
    {
        (Presentation presentation, _, Slide second, _) = NewDeck();
        using (presentation)
        {
            var detached = new GroupShape { ClickAction = Hyperlink.ToSlide(second) };

            Assert.AreSame(second, detached.ClickAction!.TargetSlide);
        }
    }

    // ---- Copying a shape remaps the targets ----

    [TestMethod]
    public void CopyHyperlinksFrom_WithoutAMap_KeepsEveryLinkAsItIs()
    {
        (Presentation presentation, Slide first, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        {
            shape.ClickAction = Hyperlink.ToSlide(second) with { Tooltip = "to second" };
            shape.HoverAction = Hyperlink.ToUrl("https://example.com");
            GroupShape copy = NewCopyIn(first);

            copy.CopyHyperlinksFrom(shape);

            Assert.AreSame(shape.ClickAction, copy.ClickAction);
            Assert.AreSame(shape.HoverAction, copy.HoverAction);
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_MapsSlideTargetsAndKeepsEveryOtherPropertyOfTheLink()
    {
        (Presentation presentation, Slide first, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        {
            Slide third = AddSlide(presentation);
            shape.ClickAction = Hyperlink.ToSlide(second) with
            {
                Tooltip = "tip",
                TargetFrame = "_top",
                History = false,
                HighlightClick = true,
                EndSounds = true,
                ColorSource = HyperlinkColorSource.Text,
            };
            shape.HoverAction = Hyperlink.ToSlide(first);
            GroupShape copy = NewCopyIn(first);

            copy.CopyHyperlinksFrom(shape, node => ReferenceEquals(node, second) ? third : node);

            Hyperlink click = copy.ClickAction!;
            Assert.AreEqual(HyperlinkActionType.Slide, click.ActionType);
            Assert.AreSame(third, click.TargetSlide);
            Assert.AreEqual("tip", click.Tooltip);
            Assert.AreEqual("_top", click.TargetFrame);
            Assert.IsFalse(click.History);
            Assert.IsTrue(click.HighlightClick);
            Assert.IsTrue(click.EndSounds);
            Assert.AreEqual(HyperlinkColorSource.Text, click.ColorSource);
            Assert.AreSame(first, copy.HoverAction!.TargetSlide, "A target the map returns unchanged stays.");
            Assert.AreSame(second, shape.ClickAction.TargetSlide, "The source is not touched.");
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_LeavesLinksWithoutATargetUnchangedAndDoesNotCallTheMap()
    {
        (Presentation presentation, Slide first, _, GroupShape shape) = NewDeck();
        using (presentation)
        {
            shape.ClickAction = Hyperlink.ToUrl("https://example.com");
            shape.HoverAction = Hyperlink.NextSlide;
            GroupShape copy = NewCopyIn(first);
            int calls = 0;

            copy.CopyHyperlinksFrom(shape, node => { calls++; return node; });

            Assert.AreEqual(0, calls);
            Assert.AreSame(shape.ClickAction, copy.ClickAction);
            Assert.AreSame(shape.HoverAction, copy.HoverAction);
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_TargetWithoutACounterpart_BecomesNone()
    {
        (Presentation presentation, Slide first, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        {
            shape.ClickAction = Hyperlink.ToSlide(second);
            GroupShape copy = NewCopyIn(first);

            copy.CopyHyperlinksFrom(shape, static _ => null);

            Assert.AreSame(Hyperlink.None, copy.ClickAction);
            Assert.IsNull(copy.HoverAction);
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_IntoAnotherPresentation_UsesTheDestinationSlideAndRefusesAForeignOne()
    {
        (Presentation presentation, _, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        using (var other = Presentation.Create(new CreateOptions { IdSeed = s_seed }))
        {
            Slide destination = AddSlide(other);
            var copy = new GroupShape { Id = 2 };
            destination.Shapes.Shapes.AttachLast(copy);
            shape.ClickAction = Hyperlink.ToSlide(second);

            Assert.ThrowsExactly<ArgumentException>(() => copy.CopyHyperlinksFrom(shape));
            Assert.IsNull(copy.ClickAction, "A refused copy changes nothing.");

            copy.CopyHyperlinksFrom(shape, node => ReferenceEquals(node, second) ? destination : null);

            Assert.AreSame(destination, copy.ClickAction!.TargetSlide);
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_MapToANonSlide_ThrowsInvalidOperationException()
    {
        (Presentation presentation, Slide first, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        {
            shape.ClickAction = Hyperlink.ToSlide(second);
            GroupShape copy = NewCopyIn(first);

            Assert.ThrowsExactly<InvalidOperationException>(() => copy.CopyHyperlinksFrom(shape, _ => new GroupShape()));
            Assert.IsNull(copy.ClickAction);
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_RecordsOneMutation_AndNoneWhenNothingChanges()
    {
        (Presentation presentation, Slide first, Slide second, GroupShape shape) = NewDeck();
        using (presentation)
        {
            shape.ClickAction = Hyperlink.ToSlide(second);
            shape.HoverAction = Hyperlink.EndShow;
            GroupShape copy = NewCopyIn(first);
            long version = presentation.Version;

            copy.CopyHyperlinksFrom(shape);
            Assert.AreEqual(version + 1, presentation.Version);

            copy.CopyHyperlinksFrom(shape);
            Assert.AreEqual(version + 1, presentation.Version);
        }
    }

    [TestMethod]
    public void CopyHyperlinksFrom_NullSource_Throws()
    {
        var shape = new GroupShape();

        Assert.ThrowsExactly<ArgumentNullException>(() => shape.CopyHyperlinksFrom(null!));
    }
}
