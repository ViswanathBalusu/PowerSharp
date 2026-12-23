// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// Resolution of element refs against a presentation and the step registry (T38.01.02): every scope, the core steps <c>shape</c>,
/// <c>text</c>, <c>para</c>, <c>run</c> and <c>math</c>, the <c>comment</c>, <c>timing</c> and <c>node</c> steps, the errors with their
/// step index, reason and nearest ancestor, and area steps registered through <see cref="IRefStepResolver"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-001")]
[Requirement("FR-AIX-101")]
[Requirement("FR-AIX-102")]
[Requirement("FR-AIX-210")]
public sealed class RefResolverTests
{
    private static readonly Guid s_seed = new("6c1f0a3e-2b7d-4e58-9a41-d3e5f7081b26");

    // ---- Fixtures ----

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    private static (SlideMaster Master, SlideLayout Layout) AddMasterAndLayout(Presentation presentation)
    {
        var master = new SlideMaster(presentation);
        presentation.PageIds.AssignNewId(master);
        presentation.Masters.AttachLast(master);
        var layout = new SlideLayout(presentation);
        presentation.PageIds.AssignNewId(layout);
        master.Layouts.AttachLast(layout);
        return (master, layout);
    }

    private static TextShape AddTextShape(SlideBase page)
    {
        var shape = new TextShape();
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static object Resolved(Presentation presentation, string text)
    {
        RefResolution resolution = ElementRef.Parse(text).Resolve(presentation);
        Assert.IsTrue(resolution.Succeeded, resolution.Error?.Message);
        Assert.IsNull(resolution.Error);
        return resolution.Node;
    }

    private static RefError Failed(Presentation presentation, string text, RefResolver? resolver = null)
    {
        var reference = ElementRef.Parse(text);
        bool resolved = (resolver ?? RefResolver.Default).TryResolve(presentation, reference, out object? node, out RefError? error);
        Assert.IsFalse(resolved, "The ref resolved to " + node);
        Assert.IsNull(node);
        Assert.IsNotNull(error);
        Assert.AreSame(reference, error.Ref);
        return error;
    }

    private static void AssertError(RefError error, int stepIndex, RefErrorReason reason, string nearestAncestor)
    {
        Assert.AreEqual(stepIndex, error.StepIndex, error.Message);
        Assert.AreEqual(reason, error.Reason, error.Message);
        Assert.AreEqual(nearestAncestor, error.NearestAncestor.ToString(), error.Message);
        Assert.IsEmpty(error.ClosestNames);
        StringAssert.Contains(error.Message, "'" + error.Ref + "'");
        StringAssert.EndsWith(error.Message, "The nearest existing ancestor is '" + nearestAncestor + "'.");
        Assert.AreEqual(error.Message, error.ToString());
    }

    private static string Id(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    // ---- Scopes ----

    [TestMethod]
    public void Deck_ResolvesToThePresentation()
    {
        Presentation presentation = NewPresentation();

        Assert.AreSame(presentation, Resolved(presentation, "deck"));
        Assert.AreSame(presentation, RefResolver.Default.Resolve(presentation, ElementRef.Deck).Node);
    }

    [TestMethod]
    public void SlideLayoutAndMasterScopes_ResolveToTheirPages()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);

        Assert.AreSame(first, Resolved(presentation, "slide:" + Id(first.Id)));
        Assert.AreSame(second, Resolved(presentation, "slide:" + Id(second.Id)));
        Assert.AreSame(layout, Resolved(presentation, "layout:" + Id(layout.Id)));
        Assert.AreSame(master, Resolved(presentation, "master:" + Id(master.Id)));
    }

    [TestMethod]
    public void SlideScope_WithAnUnknownId_FailsAtTheScopeWithTheDeckAsAncestor()
    {
        Presentation presentation = NewPresentation();
        _ = AddSlide(presentation);

        RefError error = Failed(presentation, "slide:99999");

        AssertError(error, -1, RefErrorReason.NotFound, "deck");
        StringAssert.Contains(error.Message, "The deck has no slide with ID 99999.");
    }

    [TestMethod]
    public void PageScope_OfTheWrongPageKind_FailsAndNamesTheRightScope()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);

        RefError asSlide = Failed(presentation, "slide:" + Id(layout.Id));
        RefError asLayout = Failed(presentation, "layout:" + Id(master.Id));
        RefError asMaster = Failed(presentation, "master:" + Id(slide.Id));

        AssertError(asSlide, -1, RefErrorReason.NotFound, "deck");
        StringAssert.Contains(asSlide.Message, "is a layout; address it as 'layout:" + Id(layout.Id) + "'.");
        StringAssert.Contains(asLayout.Message, "is a master; address it as 'master:" + Id(master.Id) + "'.");
        StringAssert.Contains(asMaster.Message, "is a slide; address it as 'slide:" + Id(slide.Id) + "'.");
    }

    [TestMethod]
    public void RemovedSlide_NoLongerResolves()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var reference = new ElementRef(RefScope.Slide(slide.Id));
        Assert.AreSame(slide, reference.Resolve(presentation).Node);

        _ = presentation.Slides.DetachItem(slide);

        Assert.AreEqual(RefErrorReason.NotFound, reference.Resolve(presentation).Error!.Reason);
    }

    [TestMethod]
    public void NotesAndHandoutMasterScopes_ResolveWhenPresent()
    {
        Presentation presentation = NewPresentation();
        AssertError(Failed(presentation, "notesMaster"), -1, RefErrorReason.NotFound, "deck");
        AssertError(Failed(presentation, "handoutMaster"), -1, RefErrorReason.NotFound, "deck");

        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);

        Assert.AreSame(notesMaster, Resolved(presentation, "notesMaster"));
        Assert.AreSame(handoutMaster, Resolved(presentation, "handoutMaster"));
    }

    [TestMethod]
    public void NotesScope_NamesTheSlideThatHasNoNotes_OrTheDeck()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);

        AssertError(Failed(presentation, "notes:" + Id(slide.Id)), -1, RefErrorReason.NotFound, "slide:" + Id(slide.Id));
        AssertError(Failed(presentation, "notes:99999"), -1, RefErrorReason.NotFound, "deck");
    }

    [TestMethod]
    [DataRow("theme:Office")]
    public void ScopesWithoutAModel_AreNotSupported(string text)
    {
        RefError error = Failed(NewPresentation(), text);

        AssertError(error, -1, RefErrorReason.NotSupported, "deck");
    }

    // ---- Shape ----

    [TestMethod]
    public void ShapeStep_FindsTopLevelAndGroupedShapesById()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var top = new AutoShape();
        var group = new GroupShape();
        var nested = new AutoShape();
        group.Shapes.Add(nested);
        slide.Shapes.Shapes.Add(top);
        slide.Shapes.Shapes.Add(group);
        string scope = "slide:" + Id(slide.Id);

        Assert.AreSame(top, Resolved(presentation, scope + "/shape:" + Id(top.Id)));
        Assert.AreSame(group, Resolved(presentation, scope + "/shape:" + Id(group.Id)));
        Assert.AreSame(nested, Resolved(presentation, scope + "/shape:" + Id(nested.Id)));
    }

    [TestMethod]
    public void ShapeStep_ResolvesOnEveryKindOfPage()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);

        foreach ((SlideBase page, string scope) in new (SlideBase, string)[]
        {
            (master, "master:" + Id(master.Id)),
            (layout, "layout:" + Id(layout.Id)),
            (notesMaster, "notesMaster"),
            (handoutMaster, "handoutMaster"),
        })
        {
            var shape = new AutoShape();
            page.Shapes.Shapes.Add(shape);

            Assert.AreSame(shape, Resolved(presentation, scope + "/shape:" + Id(shape.Id)), scope);
        }
    }

    [TestMethod]
    public void ShapeStep_WithAnUnknownId_FailsAtStepZeroWithThePageAsAncestor()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        string scope = "slide:" + Id(slide.Id);

        RefError error = Failed(presentation, scope + "/shape:9/text/para:0");

        AssertError(error, 0, RefErrorReason.NotFound, scope);
        StringAssert.StartsWith(error.Message, "Step 0 'shape:9' of '" + scope + "/shape:9/text/para:0' does not resolve: ");
        StringAssert.Contains(error.Message, "The page has no shape with ID 9.");
    }

    [TestMethod]
    public void ShapeStep_UnderTheDeckOrAShape_IsNotApplicable()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        string groupRef = "slide:" + Id(slide.Id) + "/shape:" + Id(group.Id);

        AssertError(Failed(presentation, "deck/shape:1"), 0, RefErrorReason.StepNotApplicable, "deck");
        RefError underShape = Failed(presentation, groupRef + "/shape:1");

        AssertError(underShape, 1, RefErrorReason.StepNotApplicable, groupRef);
        StringAssert.Contains(underShape.Message, "'shape' cannot follow a node of type GroupShape.");
    }

    // ---- Text, paragraphs, runs and math ----

    [TestMethod]
    public void TextParaAndRunSteps_ResolveToTheBodyParagraphAndItem()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        Paragraph second = body.AddParagraph("second");
        LineBreak lineBreak = second.AppendLineBreak();
        Run last = second.AppendRun("last");
        string text = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text";

        Assert.AreSame(body, Resolved(presentation, text));
        Assert.AreSame(body.Paragraphs[0], Resolved(presentation, text + "/para:0"));
        Assert.AreSame(second, Resolved(presentation, text + "/para:1"));
        Assert.AreSame(second.Items[0], Resolved(presentation, text + "/para:1/run:0"));
        Assert.AreSame(lineBreak, Resolved(presentation, text + "/para:1/run:1"), "Breaks count as items.");
        Assert.AreSame(last, Resolved(presentation, text + "/para:1/run:2"));
    }

    [TestMethod]
    public void TextStep_OnAShapeWithoutBody_IsNotFound_AndOnAShapeThatHoldsNoText_NotApplicable()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape empty = AddTextShape(slide);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        string emptyRef = "slide:" + Id(slide.Id) + "/shape:" + Id(empty.Id);
        string groupRef = "slide:" + Id(slide.Id) + "/shape:" + Id(group.Id);

        RefError noBody = Failed(presentation, emptyRef + "/text");
        RefError noText = Failed(presentation, groupRef + "/text");

        AssertError(noBody, 1, RefErrorReason.NotFound, emptyRef);
        StringAssert.Contains(noBody.Message, "has no text body.");
        AssertError(noText, 1, RefErrorReason.StepNotApplicable, groupRef);
    }

    [TestMethod]
    public void ParaAndRunSteps_BeyondTheCount_AreOutOfRangeWithTheCount()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        _ = body.AddParagraph("second");
        _ = body.Paragraphs[0].AppendRun("only");
        string text = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text";

        RefError para = Failed(presentation, text + "/para:2/run:0");
        RefError run = Failed(presentation, text + "/para:0/run:1");

        AssertError(para, 2, RefErrorReason.IndexOutOfRange, text);
        StringAssert.Contains(para.Message, "The text body has 2 paragraphs; indices are 0 to 1.");
        AssertError(run, 3, RefErrorReason.IndexOutOfRange, text + "/para:0");
        StringAssert.Contains(run.Message, "The paragraph has 1 inline item");
    }

    [TestMethod]
    public void ParaStep_DirectlyUnderAShape_IsNotApplicable()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        _ = shape.EnsureTextBody();
        string shapeRef = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id);

        RefError error = Failed(presentation, shapeRef + "/para:0");

        AssertError(error, 1, RefErrorReason.StepNotApplicable, shapeRef);
        StringAssert.Contains(error.Message, "'para' cannot follow a node of type TextShape.");
    }

    [TestMethod]
    public void MathStep_CountsOnlyTheMathItemsOfTheParagraph()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        Paragraph paragraph = shape.EnsureTextBody().Paragraphs[0];
        _ = paragraph.AppendRun("x = ");
        var first = MathItem.FromContent(new MathParagraph());
        paragraph.InsertItem(1, first);
        _ = paragraph.AppendRun(" and ");
        var second = MathItem.FromContent(new MathParagraph());
        paragraph.InsertItem(3, second);
        string para = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text/para:0";

        Assert.AreSame(first, Resolved(presentation, para + "/math:0"));
        Assert.AreSame(second, Resolved(presentation, para + "/math:1"));
        Assert.AreSame(second, Resolved(presentation, para + "/run:3"));
        RefError error = Failed(presentation, para + "/math:2");
        AssertError(error, 3, RefErrorReason.IndexOutOfRange, para);
        StringAssert.Contains(error.Message, "The paragraph has 2 math items; indices are 0 to 1.");
    }

    [TestMethod]
    public void TextRange_IsNotChecked_AndTheNodeIsTheElementItLiesIn()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        string text = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text";

        Assert.AreSame(body, Resolved(presentation, text + "@0..0"));
        Assert.AreSame(body.Paragraphs[0], Resolved(presentation, text + "/para:0@0..0"));
    }

    // ---- Comments and timing ----

    [TestMethod]
    public void CommentStep_FindsCommentsAndRepliesByRefNumber()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(author, "Check this");
        Comment reply = comment.AddReply(author, "Done");
        string scope = "slide:" + Id(slide.Id);

        Assert.AreSame(comment, Resolved(presentation, scope + "/comment:" + Id((uint)comment.RefNumber)));
        Assert.AreSame(reply, Resolved(presentation, scope + "/comment:" + Id((uint)reply.RefNumber)));
        AssertError(Failed(presentation, scope + "/comment:999"), 0, RefErrorReason.NotFound, scope);
    }

    [TestMethod]
    public void CommentStep_OnASlideWithoutComments_IsNotFound_AndOnALayout_NotApplicable()
    {
        Presentation presentation = NewPresentation();
        (_, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);

        AssertError(Failed(presentation, "slide:" + Id(slide.Id) + "/comment:1"), 0, RefErrorReason.NotFound, "slide:" + Id(slide.Id));
        Assert.IsNull(slide.CommentsOrNull, "Resolving does not create the comment collection.");
        AssertError(Failed(presentation, "layout:" + Id(layout.Id) + "/comment:1"), 0, RefErrorReason.StepNotApplicable, "layout:" + Id(layout.Id));
    }

    [TestMethod]
    public void TimingAndNodeSteps_ResolveToTheTimingAndTimeNode()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);
        SlideTiming timing = slide.GetOrCreateTiming();
        var sequence = new SequenceTimeNode();
        timing.Root.Timing.Children.Add(sequence);
        string scope = "slide:" + Id(slide.Id);

        Assert.AreSame(timing, Resolved(presentation, scope + "/timing"));
        Assert.AreSame(timing.Root, Resolved(presentation, scope + "/timing/node:" + Id(timing.Root.Timing.Id)));
        Assert.AreSame(sequence, Resolved(presentation, scope + "/timing/node:" + Id(sequence.Timing.Id)));
        Assert.AreSame(layout.GetOrCreateTiming(), Resolved(presentation, "layout:" + Id(layout.Id) + "/timing"));
        Assert.AreSame(master.GetOrCreateTiming(), Resolved(presentation, "master:" + Id(master.Id) + "/timing"));
    }

    [TestMethod]
    public void TimingAndNodeSteps_ReportMissingTimingAndUnknownNodes()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        string scope = "slide:" + Id(slide.Id);

        RefError noTiming = Failed(presentation, scope + "/timing/node:1");
        Assert.IsNull(slide.Timing, "Resolving does not create the timing.");
        _ = slide.GetOrCreateTiming();
        RefError unknown = Failed(presentation, scope + "/timing/node:4000");
        RefError notAnId = Failed(presentation, scope + "/timing/node:{5A2E}");
        RefError leadingZero = Failed(presentation, scope + "/timing/node:01");

        AssertError(noTiming, 0, RefErrorReason.NotFound, scope);
        StringAssert.Contains(noTiming.Message, "has no animation timing.");
        AssertError(unknown, 1, RefErrorReason.NotFound, scope + "/timing");
        AssertError(notAnId, 1, RefErrorReason.NotFound, scope + "/timing");
        AssertError(leadingZero, 1, RefErrorReason.NotFound, scope + "/timing");
    }

    // ---- Steps without a resolver ----

    [TestMethod]
    [DataRow("/caption:5", "caption")]
    public void AreaStepsWithoutAResolver_AreNotSupported(string steps, string name)
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var shape = new AutoShape();
        slide.Shapes.Shapes.Add(shape);
        string shapeRef = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id);

        RefError error = Failed(presentation, shapeRef + steps);

        AssertError(error, 1, RefErrorReason.NotSupported, shapeRef);
        StringAssert.Contains(error.Message, "This build has no resolver for '" + name + "' steps.");
    }

    [TestMethod]
    public void TimingSteps_OfASlideWithoutThem_AreNotFound()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        _ = slide.GetOrCreateTiming();
        string scope = "slide:" + Id(slide.Id);

        AssertError(Failed(presentation, scope + "/transition"), 0, RefErrorReason.NotFound, scope);
        AssertError(Failed(presentation, scope + "/timing/main/effect:0"), 1, RefErrorReason.NotFound, scope + "/timing");
    }

    // ---- Registry ----

    [TestMethod]
    public void Default_RegistersTheCoreSteps()
    {
        RefStepKind[] kinds = [.. RefResolver.Default.StepResolvers.Select(static resolver => resolver.Kind)];

        CollectionAssert.AreEqual(
            new[]
            {
                RefStepKind.Shape, RefStepKind.Cell, RefStepKind.Text, RefStepKind.Paragraph, RefStepKind.Run, RefStepKind.Math, RefStepKind.Comment,
                RefStepKind.Timing, RefStepKind.Node, RefStepKind.Node, RefStepKind.Text,
                RefStepKind.MainSequence, RefStepKind.InteractiveSequence, RefStepKind.Effect, RefStepKind.Transition,
                RefStepKind.Chart, RefStepKind.Series, RefStepKind.Point, RefStepKind.Axis, RefStepKind.Title, RefStepKind.Legend, RefStepKind.LegendEntry,
                RefStepKind.DataLabels, RefStepKind.Trendline, RefStepKind.ErrorBars, RefStepKind.PlotArea, RefStepKind.DataTable, RefStepKind.Floor,
                RefStepKind.BackWall, RefStepKind.SideWall, RefStepKind.UpBars, RefStepKind.DownBars, RefStepKind.Workbook, RefStepKind.Sheet, RefStepKind.Cell, RefStepKind.Control, RefStepKind.ZoomItem,
            },
            kinds);
    }

    [TestMethod]
    public void AreaStepResolver_RegisteredExplicitly_ResolvesItsStepsAndFailures()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var frame = new AutoShape();
        slide.Shapes.Shapes.Add(frame);
        var chart = new FakeChart(seriesCount: 2);
        var resolver = new RefResolver([.. RefResolver.Default.StepResolvers, new FakeChartStep(frame, chart), new FakeSeriesStep()]);
        string frameRef = "slide:" + Id(slide.Id) + "/shape:" + Id(frame.Id);

        Assert.IsTrue(resolver.TryResolve(presentation, ElementRef.Parse(frameRef + "/chart"), out object? node, out RefError? none));
        Assert.AreSame(chart, node);
        Assert.IsNull(none);
        Assert.AreSame(chart.Series[1], resolver.Resolve(presentation, ElementRef.Parse(frameRef + "/chart/series:1")).Node);

        RefError outOfRange = Failed(presentation, frameRef + "/chart/series:2", resolver);
        AssertError(outOfRange, 2, RefErrorReason.IndexOutOfRange, frameRef + "/chart");
        StringAssert.Contains(outOfRange.Message, "The chart has 2 series.");

        RefError notAChart = Failed(presentation, "slide:" + Id(slide.Id) + "/chart", resolver);
        AssertError(notAChart, 0, RefErrorReason.StepNotApplicable, "slide:" + Id(slide.Id));

        Assert.AreEqual(RefErrorReason.StepNotApplicable, ElementRef.Parse(frameRef + "/chart").Resolve(presentation).Error!.Reason, "Default is unchanged.");
    }

    [TestMethod]
    public void StepsOfTheSameKind_DependOnTheParent_AndTheFirstApplicableResolverWins()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        SlideTiming timing = slide.GetOrCreateTiming();
        var diagram = new AutoShape();
        slide.Shapes.Shapes.Add(diagram);
        object diagramNode = new object();
        object shadowing = new object();
        var resolver = new RefResolver(
            [.. RefResolver.Default.StepResolvers, new FakeDiagramNodeStep(diagram, diagramNode), new FakeDiagramNodeStep(diagram, shadowing)]);
        string scope = "slide:" + Id(slide.Id);

        Assert.AreSame(diagramNode, resolver.Resolve(presentation, ElementRef.Parse(scope + "/shape:" + Id(diagram.Id) + "/node:{5A2E-11}")).Node);
        Assert.AreSame(
            timing.Root,
            resolver.Resolve(presentation, ElementRef.Parse(scope + "/timing/node:" + Id(timing.Root.Timing.Id))).Node,
            "Under timing the core resolver answers.");
    }

    [TestMethod]
    public void Constructor_RejectsNullListsNullItemsAndUndefinedKinds()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new RefResolver(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RefResolver([null!]));
        ArgumentException undefined = Assert.ThrowsExactly<ArgumentException>(() => new RefResolver([new UndefinedKindStep()]));
        StringAssert.Contains(undefined.Message, "FR-AIX-210");
    }

    [TestMethod]
    public void EmptyResolver_ResolvesScopesButNoStep()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        var resolver = new RefResolver([]);

        Assert.AreSame(slide, resolver.Resolve(presentation, new ElementRef(RefScope.Slide(slide.Id))).Node);
        AssertError(Failed(presentation, "slide:" + Id(slide.Id) + "/shape:1", resolver), 0, RefErrorReason.NotSupported, "slide:" + Id(slide.Id));
        Assert.IsEmpty(resolver.StepResolvers);
    }

    [TestMethod]
    public void Resolve_ChecksArguments_AndNeverChangesTheVersion()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        long version = presentation.Version;

        _ = ElementRef.Parse("slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text").Resolve(presentation);
        _ = ElementRef.Parse("slide:" + Id(slide.Id) + "/timing").Resolve(presentation);
        _ = ElementRef.Parse("slide:" + Id(slide.Id) + "/comment:1").Resolve(presentation);

        Assert.AreEqual(version, presentation.Version);
        Assert.IsNull(shape.TextBody);
        Assert.ThrowsExactly<ArgumentNullException>(() => ElementRef.Deck.Resolve(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RefResolver.Default.Resolve(presentation, null!));
    }

    // ---- Result values ----

    [TestMethod]
    public void RefStepResult_FactoriesAndStates()
    {
        object node = new object();

        Assert.IsFalse(RefStepResult.NotApplicable.IsApplicable);
        Assert.IsFalse(RefStepResult.NotApplicable.IsFound);
        Assert.AreEqual(default, RefStepResult.NotApplicable);
        Assert.IsTrue(RefStepResult.Found(node).IsFound);
        Assert.IsTrue(RefStepResult.Found(node).IsApplicable);
        Assert.AreEqual(RefStepResult.Found(node), RefStepResult.Found(node));
        var failed = RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "Nothing there.");
        Assert.IsTrue(failed.IsApplicable);
        Assert.IsFalse(failed.IsFound);
        Assert.AreEqual(RefErrorReason.IndexOutOfRange, failed.Reason);
        Assert.AreEqual("Nothing there.", failed.Message);
        Assert.IsTrue(failed == RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "Nothing there."));
        Assert.IsTrue(failed != RefStepResult.Failed(RefErrorReason.NotFound, "Nothing there."));
        Assert.AreEqual(failed.GetHashCode(), RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "Nothing there.").GetHashCode());

        Assert.ThrowsExactly<ArgumentNullException>(() => RefStepResult.Found(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RefStepResult.Failed(RefErrorReason.NotFound, null!));
        Assert.ThrowsExactly<ArgumentException>(() => RefStepResult.Failed(RefErrorReason.NotFound, string.Empty));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RefStepResult.Failed((RefErrorReason)99, "Bad."));
    }

    [TestMethod]
    public void RefResolution_DefaultIsNeitherNodeNorError()
    {
        Presentation presentation = NewPresentation();
        RefResolution resolved = ElementRef.Deck.Resolve(presentation);
        RefResolution failed = ElementRef.Parse("slide:9999").Resolve(presentation);

        Assert.IsFalse(default(RefResolution).Succeeded);
        Assert.IsNull(default(RefResolution).Error);
        Assert.AreEqual("not resolved", default(RefResolution).ToString());
        Assert.AreEqual("resolved to Presentation", resolved.ToString());
        Assert.AreEqual(failed.Error!.Message, failed.ToString());
        Assert.IsTrue(resolved == ElementRef.Deck.Resolve(presentation));
        Assert.IsTrue(resolved != failed);
        Assert.AreEqual(resolved.GetHashCode(), ElementRef.Deck.Resolve(presentation).GetHashCode());
    }

    // ---- Test doubles ----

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

    private sealed class FakeChart(int seriesCount)
    {
        public IReadOnlyList<object> Series { get; } = [.. Enumerable.Range(0, seriesCount).Select(static _ => new object())];
    }

    /// <summary>An area resolver for <c>chart</c> under one graphic frame.</summary>
    private sealed class FakeChartStep(Shape frame, FakeChart chart) : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Chart;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            return parent is Shape shape
                ? ReferenceEquals(shape, frame) ? RefStepResult.Found(chart) : RefStepResult.Failed(RefErrorReason.NotFound, "The shape has no chart.")
                : RefStepResult.NotApplicable;
        }
    }

    /// <summary>An area resolver for <c>series:</c> under a chart.</summary>
    private sealed class FakeSeriesStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Series;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not FakeChart chart)
            {
                return RefStepResult.NotApplicable;
            }

            return refStep.Index < chart.Series.Count
                ? RefStepResult.Found(chart.Series[refStep.Index])
                : RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "The chart has " + chart.Series.Count.ToString(CultureInfo.InvariantCulture) + " series.");
        }
    }

    /// <summary>An area resolver for <c>node:</c> under one SmartArt-like frame.</summary>
    private sealed class FakeDiagramNodeStep(Shape frame, object node) : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Node;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            return ReferenceEquals(parent, frame) ? RefStepResult.Found(node) : RefStepResult.NotApplicable;
        }
    }

    private sealed class UndefinedKindStep : IRefStepResolver
    {
        public RefStepKind Kind => (RefStepKind)99;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            return RefStepResult.NotApplicable;
        }
    }
}
