// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of <c>Shape.Placeholder</c> and <c>Shape.PromptText</c>: set and clear, the version and cache effects of a change, the
/// pages whose placeholders carry prompt text and the text the prompt is read from (T07.02.02, FR-DOM-100, FR-DOM-108,
/// SR-DOM-030, RR-DOM-003).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-100")]
[Requirement("FR-DOM-108")]
public sealed class ShapePlaceholderTests
{
    private static readonly EffectiveGroup<Shape, object> s_probe = new("placeholder-probe", static _ => new object());

    // A presentation with a page of the given kind that holds one detached-from-nothing shape: the shape is attached to the page's
    // tree, and the page to the presentation, so that its mutations are versioned.
    private static (Presentation Presentation, T Shape) NewOnPage<T>(Func<Presentation, SlideBase> createPage, Func<T> createShape)
        where T : Shape
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        SlideBase page = pages.Add(createPage(presentation));
        T shape = createShape();
        page.Shapes.Shapes.Add(shape);
        return (presentation, shape);
    }

    // ---- Set and clear (FR-DOM-100) ----

    [TestMethod]
    public void NewShape_IsNotAPlaceholder()
    {
        Assert.IsNull(new AutoShape().Placeholder);
        Assert.IsNull(new GroupShape().Placeholder);
        Assert.IsNull(new Connector().Placeholder);
    }

    [TestMethod]
    public void Placeholder_SetAndClear_RoundTripsTheWholeMarker()
    {
        var shape = new AutoShape();
        var marker = new Placeholder(PlaceholderType.Body, 13, PlaceholderOrientation.Vertical, PlaceholderSize.Half, HasCustomPrompt: true);

        shape.Placeholder = marker;

        Assert.AreEqual(marker, shape.Placeholder);
        Assert.AreEqual(13u, shape.Placeholder!.Value.Index);

        shape.Placeholder = null;

        Assert.IsNull(shape.Placeholder);
    }

    [TestMethod]
    public void Placeholder_DefaultMarker_IsDistinctFromNull()
    {
        var shape = new AutoShape { Placeholder = new Placeholder() };

        Assert.IsNotNull(shape.Placeholder);
        Assert.IsNull(shape.Placeholder!.Value.Index);
        Assert.AreEqual(PlaceholderType.Object, shape.Placeholder.Value.Type);
    }

    [TestMethod]
    public void Placeholder_ChangeOneMemberWithAWithExpression()
    {
        var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Title, 1) };

        shape.Placeholder = shape.Placeholder!.Value with { Size = PlaceholderSize.Quarter };

        Assert.AreEqual(new Placeholder(PlaceholderType.Title, 1, Size: PlaceholderSize.Quarter), shape.Placeholder);
    }

    [TestMethod]
    public void Placeholder_UnknownTypeKeepsItsToken()
    {
        var shape = new AutoShape();

        shape.Placeholder = Placeholder.FromTypeToken("cameo", 4);

        Assert.AreEqual(PlaceholderType.Unknown, shape.Placeholder!.Value.Type);
        Assert.AreEqual("cameo", shape.Placeholder.Value.TypeToken);
        Assert.AreEqual(4u, shape.Placeholder.Value.Index);
    }

    [TestMethod]
    public void Placeholder_AnyShapeKindCanBeAPlaceholder()
    {
        Shape[] shapes = [new AutoShape(), new GroupShape(), new Connector()];

        foreach (Shape shape in shapes)
        {
            shape.Placeholder = new Placeholder(PlaceholderType.Picture, 2);

            Assert.AreEqual(PlaceholderType.Picture, shape.Placeholder!.Value.Type, shape.Kind.ToString());
        }
    }

    [TestMethod]
    public void Placeholder_UndefinedEnumerationMember_ThrowsAndKeepsTheMarker()
    {
        (Presentation presentation, AutoShape shape) = NewOnPage(static p => new Slide(p), static () => new AutoShape());
        var kept = new Placeholder(PlaceholderType.Title, 1);
        shape.Placeholder = kept;
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.Placeholder = new Placeholder((PlaceholderType)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.Placeholder = new Placeholder(Orientation: (PlaceholderOrientation)5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shape.Placeholder = new Placeholder(Size: (PlaceholderSize)(-1)));

        Assert.AreEqual(kept, shape.Placeholder);
        Assert.AreEqual(version, presentation.Version);
    }

    // ---- Version and caches (FR-DOM-100, FR-ARC-031) ----

    [TestMethod]
    public void Placeholder_Set_RaisesTheVersionOnce_AndTheSameValueChangesNothing()
    {
        (Presentation presentation, AutoShape shape) = NewOnPage(static p => new Slide(p), static () => new AutoShape());
        long before = presentation.Version;

        shape.Placeholder = new Placeholder(PlaceholderType.Body, 1);

        Assert.AreEqual(before + 1, presentation.Version);

        shape.Placeholder = new Placeholder(PlaceholderType.Body, 1);

        Assert.AreEqual(before + 1, presentation.Version, "An equal value is not a change.");

        shape.Placeholder = new Placeholder(PlaceholderType.Body, 2);

        Assert.AreEqual(before + 2, presentation.Version);
    }

    [TestMethod]
    public void Placeholder_Clear_RaisesTheVersionOnce_AndClearingAnEmptyShapeChangesNothing()
    {
        (Presentation presentation, AutoShape shape) = NewOnPage(static p => new Slide(p), static () => new AutoShape());
        shape.Placeholder = new Placeholder(PlaceholderType.Title);
        long before = presentation.Version;

        shape.Placeholder = null;

        Assert.AreEqual(before + 1, presentation.Version);

        shape.Placeholder = null;

        Assert.AreEqual(before + 1, presentation.Version);
    }

    [TestMethod]
    public void Placeholder_Reading_RecordsNothing()
    {
        (Presentation presentation, AutoShape shape) = NewOnPage(static p => new SlideLayout(p), static () => new AutoShape());
        shape.Placeholder = new Placeholder(PlaceholderType.Title);
        long before = presentation.Version;

        _ = shape.Placeholder;
        _ = shape.PromptText;

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void Placeholder_Change_InvalidatesTheCachedEffectiveValuesOfTheShape()
    {
        (_, AutoShape shape) = NewOnPage(static p => new Slide(p), static () => new AutoShape());
        object first = s_probe.Get(shape);

        Assert.AreSame(first, s_probe.Get(shape), "Without a change the cached snapshot is reused.");

        shape.Placeholder = new Placeholder(PlaceholderType.Title);
        object second = s_probe.Get(shape);

        Assert.AreNotSame(first, second, "Binding the shape into the chain is a mutation: the next read recomputes.");

        shape.Placeholder = null;

        Assert.AreNotSame(second, s_probe.Get(shape));
    }

    // ---- Prompt text: which placeholders (FR-DOM-108, RR-DOM-003) ----

    [TestMethod]
    public void PromptText_NullForAShapeThatIsNotAPlaceholder()
    {
        var shape = new AutoShape();

        Assert.IsNull(shape.PromptText);
        Assert.IsFalse(shape.IsPromptTextPlaceholder);
    }

    [TestMethod]
    public void PromptText_NullForADetachedPlaceholder()
    {
        var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Title) };

        Assert.IsNull(shape.PromptText);
        Assert.IsFalse(shape.IsPromptTextPlaceholder, "A shape that is not on a page cannot tell.");
    }

    [TestMethod]
    public void PromptText_NullOnSlideAndNotesSlidePlaceholders()
    {
        foreach (Func<Presentation, SlideBase> create in new Func<Presentation, SlideBase>[]
        {
            static p => new Slide(p), static p => new NotesSlide(p),
        })
        {
            (_, AutoShape shape) = NewOnPage(create, static () => new AutoShape());
            shape.Placeholder = new Placeholder(PlaceholderType.Body, 1, HasCustomPrompt: true);

            Assert.IsNull(shape.PromptText);
            Assert.IsFalse(shape.IsPromptTextPlaceholder, shape.Tree!.Parent!.DiagnosticName);
        }
    }

    [TestMethod]
    public void PromptText_PlaceholdersOfLayoutsAndEveryMasterCarryPromptText_OtherShapesDoNot()
    {
        Func<Presentation, SlideBase>[] creators =
        [
            static p => new SlideLayout(p), static p => new SlideMaster(p), static p => new NotesMaster(p), static p => new HandoutMaster(p),
        ];

        foreach (Func<Presentation, SlideBase> create in creators)
        {
            (_, AutoShape shape) = NewOnPage(create, static () => new AutoShape());

            Assert.IsFalse(shape.IsPromptTextPlaceholder, "A shape that is not a placeholder has no prompt.");

            shape.Placeholder = new Placeholder(PlaceholderType.Body, 1);

            Assert.IsTrue(shape.IsPromptTextPlaceholder, shape.Tree!.Parent!.DiagnosticName);

            shape.Placeholder = null;

            Assert.IsFalse(shape.IsPromptTextPlaceholder);
        }
    }

    [TestMethod]
    public void PromptText_PlaceholderInsideAGroupOnALayout_FollowsItsPage()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        SlideBase layout = pages.Add(new SlideLayout(presentation));
        var group = new GroupShape();
        layout.Shapes.Shapes.Add(group);
        var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Subtitle, 1) };
        group.Shapes.Add(shape);

        Assert.IsTrue(shape.IsPromptTextPlaceholder);
    }

    [TestMethod]
    public void PromptText_LayoutPlaceholderWithoutATextBody_IsNull()
    {
        // The shape kinds do not host a text body until T11.01.08, so a layout placeholder reads as having no prompt.
        (_, AutoShape shape) = NewOnPage(static p => new SlideLayout(p), static () => new AutoShape());
        shape.Placeholder = new Placeholder(PlaceholderType.Title, HasCustomPrompt: true);

        Assert.IsNull(shape.PromptText);
    }

    // ---- Prompt text: the text (FR-DOM-108) ----

    [TestMethod]
    public void ReadPromptText_NoBodyOrAnEmptyBody_IsNull()
    {
        Assert.IsNull(Shape.ReadPromptText(null));
        Assert.IsNull(Shape.ReadPromptText(new TextBody()));
        Assert.IsNull(Shape.ReadPromptText(NewBody(string.Empty)));
    }

    [TestMethod]
    public void ReadPromptText_JoinsParagraphsWithANewlineAndKeepsLineBreaks()
    {
        TextBody body = NewBody("Click to edit Master title style");
        Paragraph second = body.AddParagraph();
        second.AppendRun("Second ");
        second.AppendLineBreak();
        second.AppendRun("level");
        body.AddParagraph(string.Empty);

        Assert.AreEqual("Click to edit Master title style\nSecond \nlevel\n", Shape.ReadPromptText(body));
    }

    [TestMethod]
    public void ReadPromptText_KeepsWhitespaceAndNonAsciiAsStored()
    {
        TextBody body = NewBody("  Klicken Sie, um das Format zu bearbeiten \U0001F600  ");

        Assert.AreEqual("  Klicken Sie, um das Format zu bearbeiten \U0001F600  ", Shape.ReadPromptText(body));
    }

    private static TextBody NewBody(string text)
    {
        var body = new TextBody();
        body.Paragraphs[0].AppendRun(text);
        return body;
    }
}
