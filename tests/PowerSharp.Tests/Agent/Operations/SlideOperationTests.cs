// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Import;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the operations on whole slides (T07.19.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class SlideOperationTests
{
    private static SlideLayout Layout(Presentation deck, string name)
    {
        return deck.Masters[0].Layouts.FindByName(name)!;
    }

    private static TextBody Body(Slide slide, uint index)
    {
        return ((AutoShape)slide.Shapes.Shapes.Single(shape => shape.Placeholder?.EffectiveIndex == index)).TextBody!;
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-DOM-403")]
    public void AddSlide_WithRoles_FillsThePlaceholders()
    {
        ApplyResult result = Same(
            """
            { "op": "addSlide", "layout": { "name": "Two Content" }, "placeholders": { "title": "Plan", "body": "One\nTwo", "body2": [ { "text": "Deep", "level": 1 } ] }, "notes": "Say hello", "hidden": true }
            """,
            static deck =>
            {
                Slide slide = deck.Slides.Add(Layout(deck, "Two Content"));
                ImportDecks.SetText(slide, 0, "Plan");
                Body(slide, 1).SetText("One\nTwo");
                Body(slide, 2).SetText("Deep");
                Body(slide, 2).Paragraphs[0].Properties.Level = 1;
                slide.EnsureNotes().Text = "Say hello";
                slide.Hidden = true;
            });

        Assert.HasCount(1, result.Operations[0].Created);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-DOM-403")]
    public void AddSlide_WithIndexAndSubtitle_FillsThePlaceholders()
    {
        _ = Same(
            """
            { "op": "addSlide", "layout": { "type": "title" }, "position": 1, "placeholders": { "idx:0": "Deck", "subtitle": "For everybody" } }
            """,
            static deck =>
            {
                Slide slide = deck.Slides.Insert(1, Layout(deck, "Title Slide"));
                ImportDecks.SetText(slide, 0, "Deck");
                ImportDecks.SetText(slide, 1, "For everybody");
            });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddSlide_InASection_GoesToItsEndOrToThePosition()
    {
        string json = """{ "op": "addSlide", "layout": { "type": "blank" }, "section": "@1" }""";
        _ = Same(json, static deck => deck.Sections.MoveSlides([deck.Slides.Add(Layout(deck, "Blank"))], deck.Sections[0]));
        using Presentation deck = Deck();
        _ = Engine.Apply(deck, Read(json));
        Assert.AreEqual(1, deck.Slides.ToList().FindIndex(static slide => slide.Shapes.Shapes.Count == 0));
        Assert.HasCount(2, deck.Sections[0].Slides);

        // Position 1 is the border of the sections; the slide joins the one that is named.
        using Presentation other = Deck();
        _ = Engine.Apply(other, Read("""{ "op": "addSlide", "layout": { "type": "blank" }, "section": "@2", "position": 1 }"""));
        Assert.HasCount(1, other.Sections[0].Slides);
        Assert.AreEqual(0, other.Sections[1].Slides[0].Shapes.Shapes.Count);
    }

    [TestMethod]
    [Requirement("FR-DOM-408")]
    public void AddSlide_WithHint_TakesTheLayoutOfTheOutlineBuilder()
    {
        foreach ((string hint, string content, string expected) in ((string, string, string)[])
        [
            ("title", """{ "title": "A", "subtitle": "B" }""", "Title Slide"), ("section", """{ "title": "A" }""", "Section Header"), ("bullets", """{ "title": "A", "body": "B" }""", "Title and Content"),
            ("twoColumn", """{ "title": "A", "body": "B", "body2": "C" }""", "Two Content"), ("blank", "{ }", "Blank"),
        ])
        {
            using Presentation deck = Deck();
            ApplyResult result = Engine.Apply(deck, Read($$"""{ "op": "addSlide", "layout": { "hint": "{{hint}}" }, "placeholders": {{content}} }"""));
            Assert.AreEqual(ApplyStatus.Applied, result.Status, hint + ": " + ErrorText(result));
            Assert.AreEqual(expected, deck.Slides[^1].Layout!.Name, hint);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddSlide_UnknownLayout_ListsNamesAndTypes()
    {
        OpError error = Error("""{ "op": "addSlide", "layout": { "name": "Nope" } }""", "PSA0712", "/layout");

        StringAssert.Contains(error.Hint, "Title and Content (obj)", StringComparison.Ordinal);
        CollectionAssert.Contains(error.Expected.ToArray(), "Two Content (twoObj)");
        Assert.AreEqual("Nope", error.Found);
        _ = Error("""{ "op": "addSlide", "layout": { "type": "nope" }, "master": "@M" }""", "PSA0712", "/layout");
        _ = Error("""{ "op": "addSlide", "layout": "layout:77" }""", "PSA3803", "/layout");
        _ = Error("""{ "op": "addSlide", "layout": "@A" }""", "PSA3804", "/layout");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-DOM-403")]
    public void AddSlide_RoleThatTheLayoutDoesNotHave_ListsTheRoles()
    {
        OpError error = Error("""{ "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "A", "body": "B" } }""", "PSA0713", "/placeholders/body");
        CollectionAssert.AreEqual((string[])["title (idx:0)"], error.Expected.ToArray());

        // The picture of "Picture with Caption" has index 1 and takes no text, so body is the caption.
        _ = Error("""{ "op": "addSlide", "layout": { "type": "picTx" }, "placeholders": { "idx:1": "B" } }""", "PSA0713", "/placeholders/idx:1");
        using Presentation deck = Deck();
        _ = Engine.Apply(deck, Read("""{ "op": "addSlide", "layout": { "type": "picTx" }, "placeholders": { "body": "Caption" } }"""));
        Assert.AreEqual("Caption", Body(deck.Slides[^1], 2).GetPlainText());
        _ = Error("""{ "op": "addSlide", "layout": { "type": "obj" }, "placeholders": { "body": "A", "idx:1": "B" } }""", "PSA0713", "/placeholders/idx:1");
        _ = Error("""{ "op": "addSlide", "layout": { "type": "obj" }, "placeholders": { "a/b": "A" } }""", "PSA0713", "/placeholders/a~1b");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddSlide_PositionOutOfRange_IsRefused()
    {
        _ = Error("""{ "op": "addSlide", "layout": { "type": "obj" }, "position": 4 }""", "PSA3806", "/position");
        _ = Error("""{ "op": "addSlide", "layout": { "type": "obj" }, "section": "section:9" }""", "PSA3803", "/section");
    }

    [TestMethod]
    public void AddSlide_ItsAliasNamesTheSlideInTheBatch()
    {
        using Presentation deck = Deck();
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "addSlide", "as": "new", "layout": { "type": "obj" } }, { "op": "setSlideName", "slides": [ "$new" ], "name": "Fresh" }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreEqual("Fresh", deck.Slides[^1].Name);
    }

    [TestMethod]
    public void AddSlide_ReadsAndWritesEveryLayoutSelector()
    {
        foreach (string layout in (string[])["\"layout:5\"", """{"name":"X"}""", """{"type":"obj"}""", """{"hint":"twoColumn"}"""])
        {
            string json = "{\"op\":\"addSlide\",\"layout\":" + layout + "}";
            Assert.IsTrue(OperationRegistry.Core.TryGetDescriptor("addSlide", out OperationDescriptor? descriptor));
            StringAssert.Contains(System.Text.Json.JsonSerializer.Serialize(Read(json)[0], descriptor.JsonTypeInfo), "\"layout\":" + layout, StringComparison.Ordinal);
        }

        Assert.AreEqual(SlideKind.TwoColumn, LayoutSelectorJson.FromHint(SlideKind.TwoColumn).Hint);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DuplicateSlide_CopiesDirectlyAfterTheSlideWithoutComments()
    {
        ApplyResult result = Same("""{ "op": "duplicateSlide", "slide": "@A", "count": 2 }""", static deck =>
        {
            var options = new CloneOptions { IncludeComments = false };
            _ = deck.Slides.InsertClone(1, deck.Slides[0], options);
            _ = deck.Slides.InsertClone(2, deck.Slides[0], options);
        });

        Assert.HasCount(2, result.Operations[0].Created);
        _ = Same("""{ "op": "duplicateSlide", "slide": "@A", "position": 3, "includeNotes": false, "includeComments": true }""", static deck =>
            deck.Slides.InsertClone(3, deck.Slides[0], new CloneOptions { IncludeNotes = false }));
        _ = Error("""{ "op": "duplicateSlide", "slide": "@A", "position": 4 }""", "PSA3806", "/position");
        _ = Error("""{ "op": "duplicateSlide", "slide": "section:1" }""", "PSA3804", "/slide");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(101)]
    public void DuplicateSlide_CountOutOfRange_IsRefused(int count)
    {
        using Presentation deck = Deck();
        ApplyResult result = Engine.Apply(deck, [new DuplicateSlideOperation { Slide = ElementRef.Of(deck.Slides[0]).ToString(), Count = count }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        StringAssert.EndsWith(result.Errors.Single().JsonPointer, "/count", StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DeleteSlide_RemovesTheSlides()
    {
        ApplyResult result = Same("""{ "op": "deleteSlide", "slides": [ "@C", "@B" ] }""", static deck =>
        {
            deck.Slides.RemoveAt(2);
            deck.Slides.RemoveAt(1);
        });

        Assert.HasCount(2, result.Operations[0].Deleted);
        _ = Error("""{ "op": "deleteSlide", "slides": [ "@C", "@C" ] }""", "PSA3806", "/slides/1");
        _ = Error("""{ "op": "deleteSlide", "slides": [ "@C", "slide:9999" ] }""", "PSA3803", "/slides/1");
        _ = Error("""{ "op": "deleteSlide", "slides": [ ] }""", "PSA3806", "/slides");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void MoveSlide_KeepsTheOrderOfTheDeck()
    {
        _ = Same("""{ "op": "moveSlide", "slides": [ "@C", "@B" ], "position": 0 }""", static deck => deck.Slides.Move([deck.Slides[1], deck.Slides[2]], 0));
        _ = Error("""{ "op": "moveSlide", "slides": [ "@C", "@B" ], "position": 2 }""", "PSA3806", "/position");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void HideNameAndReset_ChangeEverySlide()
    {
        _ = Same("""{ "op": "setSlideHidden", "slides": [ "@B", "@C" ], "hidden": true }, { "op": "setSlideHidden", "slides": [ "@A" ], "hidden": false }""", static deck =>
        {
            deck.Slides[1].Hidden = true;
            deck.Slides[2].Hidden = true;
            deck.Slides[0].Hidden = false;
        });
        _ = Same("""{ "op": "setSlideName", "slides": [ "@B" ], "name": "Middle" }""", static deck => deck.Slides[1].Name = "Middle");
    }

    [TestMethod]
    public void ResetSlide_GivesTheFrameOfTheLayoutBack()
    {
        using Presentation deck = Deck();
        Shape title = deck.Slides[0].Shapes.Shapes[0];
        Rect2D frame = title.GetSlideBounds(BoundsKind.Frame);
        title.DeclaredTransform = new DeclaredTransform(new Point2D(new Length(1), new Length(2)), new Size2D(new Length(3), new Length(4)), null, null, null);
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "resetSlide", "slides": [ "@A", "@B" ] }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreEqual(frame, title.GetSlideBounds(BoundsKind.Frame));
        Assert.AreEqual("Slide A", deck.Slides[0].GetTitle());
    }

    [TestMethod]
    public void ABatchThatFailsLater_LeavesNoSlideBehind()
    {
        using Presentation deck = Deck();
        _ = Kit.RollsBack(
            deck,
            new AddSlideOperation { Layout = LayoutSelectorJson.FromType("obj"), Placeholders = new Dictionary<string, TextContentJson> { ["title"] = new() { Text = "New" } } },
            new DuplicateSlideOperation { Slide = ElementRef.Of(deck.Slides[0]).ToString() },
            new DeleteSlideOperation { Slides = [ElementRef.Of(deck.Slides[1]).ToString()] },
            new SetSlideHiddenOperation { Slides = ["slide:9999"], Hidden = true });
    }
}
