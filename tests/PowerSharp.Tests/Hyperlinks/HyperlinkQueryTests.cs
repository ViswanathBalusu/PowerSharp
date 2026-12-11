// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Hyperlinks;

/// <summary>
/// Tests of the hyperlink queries of a page and a presentation, <c>RemoveAll</c>, and the reset of links whose slide or custom show
/// is deleted with <c>PS0703</c> (T07.07.04, FR-DOM-224, FR-DOM-225, FR-DOM-024, FR-DOM-263, INV-DOM-7, spec 07 sections 3.4, 4.12
/// and 6.6).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-224")]
[Requirement("FR-DOM-225")]
[Requirement("FR-DOM-024")]
[Requirement("FR-DOM-263")]
public sealed class HyperlinkQueryTests
{
    private static readonly Guid s_seed = new("3e8d1f52-7a4c-4b90-8c26-91d05e7a3b14");

    private static readonly Hyperlink s_web = Hyperlink.ToUrl("https://example.com/");

    private static readonly string[] s_removedShowCodes = ["PS0703", "PS0703", "PS0706"];

    // ---- Fixtures ----

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static CollectingDiagnosticsSink Collect(Presentation presentation)
    {
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        return sink;
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static AutoShape AddShape(SlideBase page, Hyperlink? click = null, Hyperlink? hover = null)
    {
        var shape = new AutoShape { ClickAction = click, HoverAction = hover };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static TextShape AddTextShape(SlideBase page)
    {
        var shape = new TextShape();
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static Run AddRun(Paragraph paragraph, Hyperlink? click = null, Hyperlink? hover = null)
    {
        Run run = paragraph.AppendRun("text");
        run.Properties.ClickHyperlink = click;
        run.Properties.HoverHyperlink = hover;
        return run;
    }

    private static string Id(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    // ---- Enumeration ----

    [TestMethod]
    public void Hyperlinks_OfAPresentationOrPageWithoutLinksIsEmpty()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AddShape(slide);

        Assert.IsEmpty(presentation.Hyperlinks.ToArray());
        Assert.IsEmpty(slide.Hyperlinks.ToArray());
        Assert.IsEmpty(new Presentation().Hyperlinks.ToArray());
    }

    [TestMethod]
    public void Hyperlinks_OfAPage_ListsShapesInPaintOrderClickBeforeHoverAndGroupBeforeChildren()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Hyperlink groupLink = Hyperlink.NextSlide;
        Hyperlink childLink = Hyperlink.EndShow;
        var other = Hyperlink.ToUrl("mailto:a@example.com");
        AutoShape first = AddShape(slide, s_web, other);
        var group = new GroupShape { ClickAction = groupLink };
        slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { HoverAction = childLink };
        group.Shapes.Add(child);
        AutoShape last = AddShape(slide, hover: Hyperlink.FirstSlide);
        AddShape(slide);

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        Assert.AreEqual(5, uses.Length);
        Assert.AreEqual(new HyperlinkUse(first, HyperlinkTrigger.Click, s_web), uses[0]);
        Assert.AreEqual(new HyperlinkUse(first, HyperlinkTrigger.Hover, other), uses[1]);
        Assert.AreEqual(new HyperlinkUse(group, HyperlinkTrigger.Click, groupLink), uses[2]);
        Assert.AreEqual(new HyperlinkUse(child, HyperlinkTrigger.Hover, childLink), uses[3]);
        Assert.AreEqual(new HyperlinkUse(last, HyperlinkTrigger.Hover, Hyperlink.FirstSlide), uses[4]);
        Assert.AreSame(first, uses[0].Container);
    }

    [TestMethod]
    public void Hyperlinks_ANoActionLinkIsAUseButAnEmptySlotIsNot()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, Hyperlink.None);

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        Assert.AreEqual(1, uses.Length);
        Assert.AreEqual(new HyperlinkUse(shape, HyperlinkTrigger.Click, Hyperlink.None), uses[0]);
    }

    [TestMethod]
    public void Hyperlinks_OfAPage_ListsTheLinksOfRunsFieldsLineBreaksAndParagraphEndsInDocumentOrder()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        shape.ClickAction = Hyperlink.LastSlide;
        TextBody body = shape.EnsureTextBody();
        Paragraph first = body.Paragraphs[0];
        Run run = AddRun(first, s_web, Hyperlink.PreviousSlide);
        LineBreak lineBreak = first.AppendLineBreak();
        lineBreak.Properties.HoverHyperlink = Hyperlink.FirstSlide;
        TextField field = first.AppendField(FieldType.SlideNumber);
        field.Properties.ClickHyperlink = Hyperlink.NextSlide;
        Paragraph second = body.AddParagraph();
        first.EndProperties.ClickHyperlink = Hyperlink.EndShow;
        Run noLink = AddRun(second);

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        (ModelNode, HyperlinkTrigger, Hyperlink)[] expected =
        [
            (shape, HyperlinkTrigger.Click, Hyperlink.LastSlide),
            (run, HyperlinkTrigger.Click, s_web),
            (run, HyperlinkTrigger.Hover, Hyperlink.PreviousSlide),
            (lineBreak, HyperlinkTrigger.Hover, Hyperlink.FirstSlide),
            (field, HyperlinkTrigger.Click, Hyperlink.NextSlide),
            (first, HyperlinkTrigger.Click, Hyperlink.EndShow),
        ];
        CollectionAssert.AreEqual(
            expected.Select(static e => new HyperlinkUse(e.Item1, e.Item2, e.Item3)).ToArray(),
            uses,
            string.Join(", ", uses.Select(static use => use.Container.GetType().Name + "/" + use.Trigger)));
        Assert.IsFalse(uses.Any(use => ReferenceEquals(use.Container, noLink)));
    }

    [TestMethod]
    public void Hyperlinks_OfAPresentation_ListsSlidesThenMastersWithTheirLayoutsThenNotesAndHandoutMasters()
    {
        Presentation presentation = NewPresentation();
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);
        Slide firstSlide = AddSlide(presentation);
        Slide secondSlide = AddSlide(presentation);
        AutoShape onHandout = AddShape(handoutMaster, s_web);
        AutoShape onLayout = AddShape(layout, s_web);
        AutoShape onSecond = AddShape(secondSlide, s_web);
        AutoShape onNotes = AddShape(notesMaster, s_web);
        AutoShape onMaster = AddShape(master, s_web);
        AutoShape onFirst = AddShape(firstSlide, s_web);

        ModelNode[] containers = [.. presentation.Hyperlinks.Select(static use => use.Container)];

        CollectionAssert.AreEqual(new ModelNode[] { onFirst, onSecond, onMaster, onLayout, onNotes, onHandout }, containers);
    }

    [TestMethod]
    public void Find_KeepsTheUsesOfOneTriggerInOrderAndIsLive()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape a = AddShape(slide, s_web, Hyperlink.NextSlide);
        AutoShape b = AddShape(slide, hover: Hyperlink.EndShow);
        AutoShape c = AddShape(slide, s_web);

        IEnumerable<HyperlinkUse> clicks = presentation.Hyperlinks.Find(HyperlinkTrigger.Click);
        IEnumerable<HyperlinkUse> hovers = slide.Hyperlinks.Find(HyperlinkTrigger.Hover);

        CollectionAssert.AreEqual(new ModelNode[] { a, c }, clicks.Select(static use => use.Container).ToArray());
        CollectionAssert.AreEqual(new ModelNode[] { a, b }, hovers.Select(static use => use.Container).ToArray());

        b.ClickAction = s_web;
        a.ClickAction = null;

        CollectionAssert.AreEqual(new ModelNode[] { b, c }, clicks.Select(static use => use.Container).ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slide.Hyperlinks.Find((HyperlinkTrigger)7));
    }

    [TestMethod]
    public void Enumeration_OfADetachedPageOrSlideNeedsNoPresentationVersion()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, s_web);
        _ = presentation.Slides.DetachItem(slide);

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        Assert.AreEqual(1, uses.Length);
        Assert.AreSame(shape, uses[0].Container);
        Assert.IsEmpty(presentation.Hyperlinks.ToArray());
    }

    // ---- Container refs ----

    [TestMethod]
    public void ContainerRef_FormatsShapesAndTextItemsWithTheCanonicalSteps()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        var inner = new AutoShape { ClickAction = s_web };
        group.Shapes.Add(inner);
        TextShape text = AddTextShape(slide);
        TextBody body = text.EnsureTextBody();
        _ = body.AddParagraph();
        Paragraph second = body.Paragraphs[1];
        _ = second.AppendRun("plain");
        _ = AddRun(second, s_web);
        second.EndProperties.HoverHyperlink = s_web;

        HyperlinkUse[] uses = [.. slide.Hyperlinks];

        string shapePrefix = "slide:" + Id(slide.Id) + "/shape:" + Id(text.Id);
        Assert.AreEqual("slide:" + Id(slide.Id) + "/shape:" + Id(inner.Id), uses[0].ContainerRef);
        Assert.AreEqual(shapePrefix + "/text/para:1/run:1", uses[1].ContainerRef);
        Assert.AreEqual(shapePrefix + "/text/para:1", uses[2].ContainerRef);
    }

    [TestMethod]
    public void ContainerRef_UsesTheScopeOfEveryPageKind()
    {
        Presentation presentation = NewPresentation();
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);
        AutoShape onMaster = AddShape(master, s_web);
        AutoShape onLayout = AddShape(layout, s_web);
        AutoShape onNotes = AddShape(notesMaster, s_web);
        AutoShape onHandout = AddShape(handoutMaster, s_web);

        string?[] refs = [.. presentation.Hyperlinks.Select(static use => use.ContainerRef)];

        CollectionAssert.AreEqual(
            new[]
            {
                "master:" + Id(master.Id) + "/shape:" + Id(onMaster.Id),
                "layout:" + Id(layout.Id) + "/shape:" + Id(onLayout.Id),
                "notesMaster/shape:" + Id(onNotes.Id),
                "handoutMaster/shape:" + Id(onHandout.Id),
            },
            refs);
    }

    [TestMethod]
    public void ContainerRef_IsNullWhereThereIsNoAddressYet()
    {
        Presentation presentation = NewPresentation();
        var notes = new NotesSlide(presentation);
        AutoShape onNotes = AddShape(notes, s_web);
        var loose = new AutoShape { ClickAction = s_web };
        var floating = new TextShape();
        TextBody body = floating.EnsureTextBody();
        Run run = AddRun(body.Paragraphs[0], s_web);

        Assert.IsNull(notes.Hyperlinks.Single().ContainerRef);
        Assert.IsNull(new HyperlinkUse(loose, HyperlinkTrigger.Click, s_web).ContainerRef);
        Assert.IsNull(new HyperlinkUse(run, HyperlinkTrigger.Click, s_web).ContainerRef);
        Assert.AreSame(onNotes, notes.Hyperlinks.Single().Container);
        Assert.IsNull(new HyperlinkUse(new Paragraph(), HyperlinkTrigger.Click, s_web).ContainerRef);
    }

    // ---- RemoveAll ----

    [TestMethod]
    public void RemoveAll_WithATrigger_ClearsOnlyThatTriggerOnShapesAndText()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AutoShape shape = AddShape(slide, s_web, Hyperlink.NextSlide);
        TextShape text = AddTextShape(slide);
        Run run = AddRun(text.EnsureTextBody().Paragraphs[0], s_web, Hyperlink.EndShow);
        text.EnsureTextBody().Paragraphs[0].EndProperties.ClickHyperlink = s_web;

        int removed = slide.Hyperlinks.RemoveAll(HyperlinkTrigger.Click);

        Assert.AreEqual(3, removed);
        Assert.IsNull(shape.ClickAction);
        Assert.AreSame(Hyperlink.NextSlide, shape.HoverAction);
        Assert.IsNull(run.Properties.ClickHyperlink);
        Assert.AreSame(Hyperlink.EndShow, run.Properties.HoverHyperlink);
        Assert.IsNull(text.EnsureTextBody().Paragraphs[0].EndProperties.ClickHyperlink);
        Assert.AreEqual(2, slide.Hyperlinks.Count());
    }

    [TestMethod]
    public void RemoveAll_WithoutATrigger_ClearsBothTriggersOfEveryPageAndKeepsNoActionLinksOutOfTheCount()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AutoShape a = AddShape(first, s_web, Hyperlink.None);
        AutoShape b = AddShape(second, hover: Hyperlink.EndShow);
        AddShape(second);

        int removed = presentation.Hyperlinks.RemoveAll();

        Assert.AreEqual(3, removed);
        Assert.IsNull(a.ClickAction);
        Assert.IsNull(a.HoverAction);
        Assert.IsNull(b.HoverAction);
        Assert.IsEmpty(presentation.Hyperlinks.ToArray());
    }

    [TestMethod]
    public void RemoveAll_WithNothingToClear_ReturnsZeroAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        AddShape(slide);
        long version = presentation.Version;

        Assert.AreEqual(0, presentation.Hyperlinks.RemoveAll());
        Assert.AreEqual(0, slide.Hyperlinks.RemoveAll(HyperlinkTrigger.Hover));

        Assert.AreEqual(version, presentation.Version);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slide.Hyperlinks.RemoveAll((HyperlinkTrigger)9));
    }

    [TestMethod]
    public void RemoveAll_OfAPage_LeavesTheOtherPagesAlone()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AddShape(first, s_web);
        AutoShape kept = AddShape(second, s_web);

        Assert.AreEqual(1, first.Hyperlinks.RemoveAll());

        Assert.AreSame(s_web, kept.ClickAction);
        Assert.AreEqual(1, presentation.Hyperlinks.Count());
    }

    // ---- Deleting a slide (FR-DOM-024, FR-DOM-225) ----

    [TestMethod]
    public void RemovingASlide_ResetsTheLinksThatJumpToItAndReportsPS0703ForEach()
    {
        Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide source = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        Slide kept = AddSlide(presentation);
        AutoShape shape = AddShape(source, Hyperlink.ToSlide(target) with { Tooltip = "go" }, Hyperlink.ToSlide(kept));
        TextShape text = AddTextShape(source);
        Run run = AddRun(text.EnsureTextBody().Paragraphs[0], hover: Hyperlink.ToSlide(target));
        AutoShape onKept = AddShape(kept, Hyperlink.ToSlide(target));
        AutoShape other = AddShape(source, s_web);

        _ = presentation.Slides.DetachItem(target);

        Assert.AreSame(Hyperlink.None, shape.ClickAction);
        Assert.AreEqual(Hyperlink.ToSlide(kept), shape.HoverAction);
        Assert.AreSame(Hyperlink.None, run.Properties.HoverHyperlink);
        Assert.AreSame(Hyperlink.None, onKept.ClickAction);
        Assert.AreSame(s_web, other.ClickAction);
        Assert.AreEqual(3, sink.Diagnostics.Count);
        Assert.IsTrue(sink.Diagnostics.All(static d => d.Code.ToString() == "PS0703"));
        CollectionAssert.AreEquivalent(
            new[]
            {
                "slide:" + Id(source.Id) + "/shape:" + Id(shape.Id),
                "slide:" + Id(source.Id) + "/shape:" + Id(text.Id) + "/text/para:0/run:0",
                "slide:" + Id(kept.Id) + "/shape:" + Id(onKept.Id),
            },
            sink.Diagnostics.Select(static d => d.ElementRef).ToArray());
    }

    [TestMethod]
    public void RemovingASlide_ResetsTheLinksOfMastersAndLayoutsToo()
    {
        Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        Slide target = AddSlide(presentation);
        AutoShape onMaster = AddShape(master, Hyperlink.ToSlide(target));
        AutoShape onLayout = AddShape(layout, hover: Hyperlink.ToSlide(target));

        _ = presentation.Slides.DetachItem(target);

        Assert.AreSame(Hyperlink.None, onMaster.ClickAction);
        Assert.AreSame(Hyperlink.None, onLayout.HoverAction);
        Assert.AreEqual(2, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void RemovingASlide_WithoutDiagnosticsStillResets_AndWithoutLinksReportsNothing()
    {
        Presentation presentation = NewPresentation();
        Slide source = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        AutoShape shape = AddShape(source, Hyperlink.ToSlide(target));

        _ = presentation.Slides.DetachItem(target);

        Assert.AreSame(Hyperlink.None, shape.ClickAction);

        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide unlinked = AddSlide(presentation);
        _ = presentation.Slides.DetachItem(unlinked);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void RemovingASlide_DoesNotTouchTheLinksOfTheRemovedSlide()
    {
        Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        AutoShape selfLink = AddShape(slide);
        selfLink.ClickAction = Hyperlink.ToSlide(slide);

        _ = presentation.Slides.DetachItem(slide);

        Assert.AreEqual(Hyperlink.ToSlide(slide), selfLink.ClickAction);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void ClearingTheSlides_ResetsTheLinksBetweenTheSlidesThatStay_AndEachReportsItsSlide()
    {
        Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        AutoShape onMaster = AddShape(master, Hyperlink.ToSlide(first), Hyperlink.ToSlide(second));
        AutoShape between = AddShape(first, Hyperlink.ToSlide(second));

        presentation.Slides.DetachAll();

        Assert.AreSame(Hyperlink.None, onMaster.ClickAction);
        Assert.AreSame(Hyperlink.None, onMaster.HoverAction);
        Assert.AreEqual(Hyperlink.ToSlide(second), between.ClickAction);
        Assert.AreEqual(2, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void HyperlinkTargetTracker_OnSlideRemoved_ReturnsTheResetUsesWithTheirFormerLinks()
    {
        Presentation presentation = NewPresentation();
        Slide source = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        Hyperlink former = Hyperlink.ToSlide(target) with { Tooltip = "t" };
        AutoShape shape = AddShape(source, hover: former);
        AutoShape other = AddShape(source, s_web);
        TextShape text = AddTextShape(source);
        Run run = AddRun(text.EnsureTextBody().Paragraphs[0], former);

        IReadOnlyList<HyperlinkUse> reset = HyperlinkTargetTracker.OnSlideRemoved(presentation, target);

        Assert.AreEqual(2, reset.Count);
        Assert.AreEqual(new HyperlinkUse(shape, HyperlinkTrigger.Hover, former), reset[0]);
        Assert.AreEqual(new HyperlinkUse(run, HyperlinkTrigger.Click, former), reset[1]);
        Assert.AreSame(Hyperlink.None, shape.HoverAction);
        Assert.AreSame(Hyperlink.None, run.Properties.ClickHyperlink);
        Assert.AreSame(s_web, other.ClickAction);
        Assert.IsEmpty(HyperlinkTargetTracker.OnSlideRemoved(presentation, target));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkTargetTracker.OnSlideRemoved(null!, target));
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkTargetTracker.OnSlideRemoved(presentation, null!));
    }

    // ---- Deleting a custom show (FR-DOM-263) ----

    [TestMethod]
    public void RemovingACustomShow_ResetsTheLinksThatStartItAndReportsPS0703AndPS0706()
    {
        Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        Slide slide = AddSlide(presentation);
        CustomShow doomed = presentation.CustomShows.Add("Doomed", [slide]);
        CustomShow kept = presentation.CustomShows.Add("Kept", [slide]);
        AutoShape shape = AddShape(slide, Hyperlink.ToCustomShow(doomed, returnAfter: true), Hyperlink.ToCustomShow(kept, returnAfter: false));
        TextShape text = AddTextShape(slide);
        Run run = AddRun(text.EnsureTextBody().Paragraphs[0], Hyperlink.ToCustomShow(doomed, returnAfter: false));

        Assert.IsTrue(presentation.CustomShows.Remove(doomed));

        Assert.AreSame(Hyperlink.None, shape.ClickAction);
        Assert.AreEqual(Hyperlink.ToCustomShow(kept, returnAfter: false), shape.HoverAction);
        Assert.AreSame(Hyperlink.None, run.Properties.ClickHyperlink);
        string[] codes = [.. sink.Diagnostics.Select(static d => d.Code.ToString()).Order()];
        CollectionAssert.AreEqual(s_removedShowCodes, codes);
    }

    [TestMethod]
    public void ClearingTheCustomShows_ResetsEveryLinkToThem()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CustomShow one = presentation.CustomShows.Add("One", []);
        CustomShow two = presentation.CustomShows.Add("Two", []);
        AutoShape shape = AddShape(slide, Hyperlink.ToCustomShow(one, returnAfter: true), Hyperlink.ToCustomShow(two, returnAfter: true));

        presentation.CustomShows.Clear();

        Assert.AreSame(Hyperlink.None, shape.ClickAction);
        Assert.AreSame(Hyperlink.None, shape.HoverAction);
    }

    [TestMethod]
    public void RemovingACustomShow_NoLinkMeansNoPS0703()
    {
        Presentation presentation = NewPresentation();
        CollectingDiagnosticsSink sink = Collect(presentation);
        CustomShow show = presentation.CustomShows.Add("Alone", []);

        _ = presentation.CustomShows.Remove(show);

        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- Targets of the same presentation (FR-DOM-225) ----

    [TestMethod]
    public void InsertingAShape_WithALinkToAnotherPresentation_IsRefusedAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        Presentation other = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide foreign = AddSlide(other);
        var shape = new AutoShape { ClickAction = Hyperlink.ToSlide(foreign) };
        long version = presentation.Version;

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.Add(shape));

        StringAssert.Contains(exception.Message, "FR-DOM-225");
        Assert.AreEqual(0, slide.Shapes.Shapes.Count);
        Assert.IsNull(shape.Parent);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void InsertingAShape_WithLinksToOwnSlidesAndShows_IsAccepted()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide target = AddSlide(presentation);
        CustomShow show = presentation.CustomShows.Add("Show", [target]);
        var shape = new AutoShape { ClickAction = Hyperlink.ToSlide(target), HoverAction = Hyperlink.ToCustomShow(show, returnAfter: true) };

        slide.Shapes.Shapes.Add(shape);

        Assert.AreSame(slide.Shapes, shape.Tree);
    }

    [TestMethod]
    public void InsertingAGroup_ChecksTheShapesBelowItAndTheirText()
    {
        Presentation presentation = NewPresentation();
        Presentation other = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide foreign = AddSlide(other);
        CustomShow foreignShow = other.CustomShows.Add("Foreign", []);
        var group = new GroupShape();
        var nested = new GroupShape();
        group.Shapes.Add(nested);
        var text = new TextShape();
        nested.Shapes.Add(text);
        _ = AddRun(text.EnsureTextBody().Paragraphs[0], Hyperlink.ToCustomShow(foreignShow, returnAfter: false));

        Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.Add(group));
        Assert.AreEqual(0, slide.Shapes.Shapes.Count);

        text.EnsureTextBody().Paragraphs[0].Items.OfType<Run>().Single().Properties.ClickHyperlink = null;
        text.ClickAction = Hyperlink.ToSlide(foreign);
        Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.Add(group));

        text.ClickAction = Hyperlink.None;
        slide.Shapes.Shapes.Add(group);
        Assert.AreEqual(1, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void InsertingAShape_IntoATreeOutsideAPresentationAcceptsAnyTarget()
    {
        Presentation presentation = NewPresentation();
        Slide target = AddSlide(presentation);
        var tree = new ShapeTree();
        var shape = new AutoShape { ClickAction = Hyperlink.ToSlide(target) };

        tree.Shapes.Add(shape);

        Assert.AreSame(tree, shape.Tree);
    }

    [TestMethod]
    public void InsertingAShape_IntoARemovedSlide_ChecksTheTargetsAgainstThePresentationTheSlideBelongsTo()
    {
        Presentation presentation = NewPresentation();
        Presentation other = NewPresentation();
        Slide slide = AddSlide(presentation);
        Slide own = AddSlide(presentation);
        Slide foreign = AddSlide(other);
        _ = presentation.Slides.DetachItem(slide);

        slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.ToSlide(own) });

        Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.Add(new AutoShape { ClickAction = Hyperlink.ToSlide(foreign) }));
    }

    // ---- Test shape ----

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
