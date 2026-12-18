// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// Canonical refs for model nodes (T38.01.04, FR-AIX-100): <c>ElementRef.Of(node)</c> is the inverse of resolution, so
/// <c>Resolve(Of(n))</c> is <c>n</c> for every addressable node, and area nodes obtain their refs through the step resolvers
/// that are registered for them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-100")]
public sealed class ElementRefFactoryTests
{
    /// <summary>Checks the canonical text of the ref of a node and that the ref resolves back to the very same node.</summary>
    private static void AssertRef(Presentation presentation, object node, string expected, RefResolver? resolver = null)
    {
        RefResolver used = resolver ?? RefResolver.Default;
        ElementRef reference = used.Of(node);

        Assert.AreEqual(expected, reference.ToString());
        Assert.IsNull(reference.Range);
        RefResolution resolution = used.Resolve(presentation, reference);
        Assert.IsTrue(resolution.Succeeded, resolution.Error?.Message);
        Assert.AreSame(node, resolution.Node, expected);
        Assert.AreEqual(reference, ElementRef.Parse(expected), "The text parses back to an equal ref.");
        Assert.AreEqual(reference, used.Of(node), "Creating the ref again gives an equal ref.");
        if (ReferenceEquals(used, RefResolver.Default))
        {
            Assert.AreEqual(reference, ElementRef.Of(node));
            Assert.IsTrue(ElementRef.TryOf(node, out ElementRef? tried));
            Assert.AreEqual(reference, tried);
        }
    }

    private static string Problem(object? node, RefResolver? resolver = null)
    {
        RefResolver used = resolver ?? RefResolver.Default;
        Assert.IsFalse(used.TryOf(node, out ElementRef? reference), "Has the ref " + reference);
        Assert.IsNull(reference);
        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => used.Of(node!));
        Assert.AreEqual("node", error.ParamName);
        return error.Message;
    }

    // ---- The deck and the pages ----

    [TestMethod]
    public void Deck_IsTheRefOfThePresentation()
    {
        Presentation presentation = NewPresentation();

        AssertRef(presentation, presentation, "deck");
        Assert.AreSame(ElementRef.Deck, ElementRef.Of(presentation));
    }

    [TestMethod]
    public void Pages_AreTheirScopes()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);

        AssertRef(presentation, first, "slide:" + Id(first.Id));
        AssertRef(presentation, second, "slide:" + Id(second.Id));
        AssertRef(presentation, layout, "layout:" + Id(layout.Id));
        AssertRef(presentation, master, "master:" + Id(master.Id));
        AssertRef(presentation, notesMaster, "notesMaster");
        AssertRef(presentation, handoutMaster, "handoutMaster");
    }

    [TestMethod]
    public void SlideRef_IsStableWhenAnotherSlideIsAdded()
    {
        Presentation presentation = NewPresentation();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        var before = ElementRef.Of(second);

        _ = AddSlide(presentation);

        Assert.AreEqual(before, ElementRef.Of(second));
        Assert.AreNotEqual(ElementRef.Of(first), before);
    }

    // ---- Shapes ----

    [TestMethod]
    public void Shapes_AreAddressedByIdDirectlyUnderTheirPage_AlsoInsideGroups()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);
        TextShape top = AddTextShape(slide);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        var nested = new TextShape();
        group.Shapes.Add(nested);
        var innerGroup = new GroupShape();
        group.Shapes.Add(innerGroup);
        var deeper = new TextShape();
        innerGroup.Shapes.Add(deeper);
        TextShape onLayout = AddTextShape(layout);
        TextShape onMaster = AddTextShape(master);
        string scope = "slide:" + Id(slide.Id);

        AssertRef(presentation, top, scope + "/shape:" + Id(top.Id));
        AssertRef(presentation, group, scope + "/shape:" + Id(group.Id));
        AssertRef(presentation, nested, scope + "/shape:" + Id(nested.Id));
        AssertRef(presentation, innerGroup, scope + "/shape:" + Id(innerGroup.Id));
        AssertRef(presentation, deeper, scope + "/shape:" + Id(deeper.Id));
        AssertRef(presentation, onLayout, "layout:" + Id(layout.Id) + "/shape:" + Id(onLayout.Id));
        AssertRef(presentation, onMaster, "master:" + Id(master.Id) + "/shape:" + Id(onMaster.Id));
    }

    [TestMethod]
    public void Shapes_OnTheNotesAndHandoutMasters_Resolve()
    {
        Presentation presentation = NewPresentation();
        var notesMaster = new NotesMaster(presentation);
        _ = presentation.SetNotesMaster(notesMaster);
        var handoutMaster = new HandoutMaster(presentation);
        _ = presentation.SetHandoutMaster(handoutMaster);
        var onNotes = new AutoShape();
        notesMaster.Shapes.Shapes.Add(onNotes);
        var onHandout = new AutoShape();
        handoutMaster.Shapes.Shapes.Add(onHandout);

        AssertRef(presentation, onNotes, "notesMaster/shape:" + Id(onNotes.Id));
        AssertRef(presentation, onHandout, "handoutMaster/shape:" + Id(onHandout.Id));
    }

    // ---- Text ----

    [TestMethod]
    public void TextBodyParagraphsAndItems_FollowTheShape()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        Paragraph first = body.Paragraphs[0];
        Run run = first.AppendRun("x = ");
        LineBreak lineBreak = first.AppendLineBreak();
        TextField field = first.AppendField(FieldType.SlideNumber);
        Paragraph second = body.AddParagraph("second");
        string text = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text";

        AssertRef(presentation, body, text);
        AssertRef(presentation, first, text + "/para:0");
        AssertRef(presentation, second, text + "/para:1");
        AssertRef(presentation, run, text + "/para:0/run:0");
        AssertRef(presentation, lineBreak, text + "/para:0/run:1");
        AssertRef(presentation, field, text + "/para:0/run:2");
        AssertRef(presentation, second.Items[0], text + "/para:1/run:0");
    }

    [TestMethod]
    public void MathItems_AreMathStepsCountedAmongTheMathItemsOfTheParagraph()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        Paragraph paragraph = shape.EnsureTextBody().Paragraphs[0];
        Run before = paragraph.AppendRun("x = ");
        var first = MathItem.FromContent(new MathParagraph());
        paragraph.InsertItem(1, first);
        Run middle = paragraph.AppendRun(" and ");
        var second = MathItem.FromContent(new MathParagraph());
        paragraph.InsertItem(3, second);
        string para = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text/para:0";

        AssertRef(presentation, before, para + "/run:0");
        AssertRef(presentation, first, para + "/math:0");
        AssertRef(presentation, middle, para + "/run:2");
        AssertRef(presentation, second, para + "/math:1");
    }

    [TestMethod]
    public void TextRefs_FollowTheEditsOfTheText()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        Paragraph paragraph = body.Paragraphs[0];
        Run run = paragraph.AppendRun("b");
        string text = "slide:" + Id(slide.Id) + "/shape:" + Id(shape.Id) + "/text";

        paragraph.InsertItem(0, new Run("a"));

        AssertRef(presentation, run, text + "/para:0/run:1");
    }

    // ---- Comments and timing ----

    [TestMethod]
    public void CommentsAndReplies_AreAddressedByTheirRefNumber()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        CommentAuthor author = presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = slide.Comments.Add(author, "Check this");
        Comment reply = comment.AddReply(author, "Done");
        string scope = "slide:" + Id(slide.Id);

        AssertRef(presentation, comment, scope + "/comment:" + Id((uint)comment.RefNumber));
        AssertRef(presentation, reply, scope + "/comment:" + Id((uint)reply.RefNumber));
    }

    [TestMethod]
    public void TimingAndTimeNodes_AreAddressedByTheNodeId()
    {
        Presentation presentation = NewPresentation();
        (SlideMaster master, SlideLayout layout) = AddMasterAndLayout(presentation);
        Slide slide = AddSlide(presentation);
        SlideTiming timing = slide.GetOrCreateTiming();
        var sequence = new SequenceTimeNode();
        timing.Root.Timing.Children.Add(sequence);
        var parallel = new ParallelTimeNode();
        sequence.Timing.Children.Add(parallel);
        SlideTiming layoutTiming = layout.GetOrCreateTiming();
        SlideTiming masterTiming = master.GetOrCreateTiming();
        string scope = "slide:" + Id(slide.Id) + "/timing";

        AssertRef(presentation, timing, scope);
        AssertRef(presentation, timing.Root, scope + "/node:" + Id(timing.Root.Timing.Id));
        AssertRef(presentation, sequence, scope + "/node:" + Id(sequence.Timing.Id));
        AssertRef(presentation, parallel, scope + "/node:" + Id(parallel.Timing.Id));
        AssertRef(presentation, layoutTiming, "layout:" + Id(layout.Id) + "/timing");
        AssertRef(presentation, masterTiming, "master:" + Id(master.Id) + "/timing");
    }

    // ---- Area nodes through registered resolvers ----

    [TestMethod]
    public void AreaResolver_GivesTheRefsOfItsNodes_AndTheNodesBelowThem()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape frame = AddTextShape(slide);
        TextBody body = frame.EnsureTextBody();
        Paragraph paragraph = body.Paragraphs[0];
        var resolver = new RefResolver([new FakeChartStep(frame), .. RefResolver.Default.StepResolvers]);
        string shape = "slide:" + Id(slide.Id) + "/shape:" + Id(frame.Id);

        AssertRef(presentation, body, shape + "/chart", resolver);
        AssertRef(presentation, paragraph, shape + "/chart/para:0", resolver);
        AssertRef(presentation, body, shape + "/text");
        AssertRef(presentation, paragraph, shape + "/text/para:0");
    }

    [TestMethod]
    public void FirstRegisteredResolverWins_AndAResolverThatDoesNotImplementTheInverseGivesNothing()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape frame = AddTextShape(slide);
        TextBody body = frame.EnsureTextBody();
        IRefStepResolver inverseless = new InverselessStep();
        var resolver = new RefResolver([inverseless, .. RefResolver.Default.StepResolvers, new FakeChartStep(frame)]);
        string shape = "slide:" + Id(slide.Id) + "/shape:" + Id(frame.Id);

        AssertRef(presentation, body, shape + "/text", resolver);
        Assert.IsFalse(inverseless.TryGetStep(frame, body, out RefStep none));
        Assert.AreEqual(default, none);
    }

    [TestMethod]
    public void WithoutAResolverForTheType_TheNodeHasNoRef()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        var scopesOnly = new RefResolver([]);

        Assert.AreEqual("slide:" + Id(slide.Id), scopesOnly.Of(slide).ToString());
        StringAssert.Contains(Problem(shape, scopesOnly), "A TextShape has no canonical ref");
    }

    // ---- Nodes that have no ref ----

    [TestMethod]
    public void DetachedNodes_HaveNoRef_AndTheMessageNamesOnlyTypes()
    {
        Presentation presentation = NewPresentation();
        var shape = new TextShape { Name = "Secret plan" };
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun("Secret text");
        var unattached = new Slide(presentation);
        var onUnattached = new TextShape();
        unattached.Shapes.Shapes.Add(onUnattached);

        string detachedShape = Problem(shape);
        string detachedParagraph = Problem(paragraph);
        string unattachedSlide = Problem(unattached);
        string unattachedShape = Problem(onUnattached);

        StringAssert.Contains(detachedShape, "A TextShape has no canonical ref: it is detached, or no registered step resolver addresses it.");
        StringAssert.Contains(detachedParagraph, "A Paragraph has no canonical ref");
        StringAssert.Contains(unattachedSlide, "A Slide that is not part of a presentation has no ref.");
        StringAssert.Contains(unattachedShape, "A Slide that is not part of a presentation has no ref.");
        foreach (string message in new[] { detachedShape, detachedParagraph, unattachedSlide, unattachedShape })
        {
            Assert.DoesNotContain("Secret", message);
        }
    }

    [TestMethod]
    public void NodesThatAreRemoved_HaveNoRef()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        Assert.IsTrue(ElementRef.TryOf(body, out _));

        Assert.IsTrue(slide.Shapes.Shapes.Remove(shape));

        Assert.IsFalse(ElementRef.TryOf(shape, out _));
        Assert.IsFalse(ElementRef.TryOf(body, out _));
    }

    [TestMethod]
    public void ANodeOfAnotherPresentation_HasNoRefHere_ButARefThere()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        Presentation other = NewPresentation();

        var reference = ElementRef.Of(shape);

        Assert.IsFalse(other.Slides.Count > 0);
        Assert.IsFalse(reference.Resolve(other).Succeeded);
        Assert.AreSame(shape, reference.Resolve(presentation).Node);
    }

    [TestMethod]
    public void ObjectsOutsideTheModel_HaveNoRef()
    {
        StringAssert.Contains(Problem("not a node"), "A String is not a node of the document model, so it has no ref.");
        StringAssert.Contains(Problem(new object()), "A Object is not a node");
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ElementRef.Of(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => RefResolver.Default.Of(null!));
        Assert.IsFalse(ElementRef.TryOf(null, out ElementRef? reference));
        Assert.IsNull(reference);
        Assert.IsFalse(RefResolver.Default.TryOf(null, out _));
    }

    [TestMethod]
    public void Of_NeverChangesTheModel()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape shape = AddTextShape(slide);
        TextBody body = shape.EnsureTextBody();
        long version = presentation.Version;

        _ = ElementRef.Of(body.Paragraphs[0]);
        _ = ElementRef.TryOf(new TextShape(), out _);

        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Test doubles ----

    /// <summary>An area resolver that makes the text body of one shape a <c>chart</c> and can address it in both directions.</summary>
    private sealed class FakeChartStep(TextShape frame) : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Chart;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            return ReferenceEquals(parent, frame) && frame.TextBody is { } body ? RefStepResult.Found(body) : RefStepResult.NotApplicable;
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (ReferenceEquals(parent, frame) && ReferenceEquals(node, frame.TextBody))
            {
                refStep = RefStep.Create(RefStepKind.Chart);
                return true;
            }

            refStep = default;
            return false;
        }
    }

    /// <summary>A resolver written before the inverse existed: it resolves but keeps the default <c>TryGetStep</c>.</summary>
    private sealed class InverselessStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Chart;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            return RefStepResult.NotApplicable;
        }
    }
}
