// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Binding;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Slides with <c>bind:each=path</c> (T40.08.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-042")]
[Requirement("SR-ENH-003")]
public sealed class SlideRepeaterTests
{
    private const string Data = """{ "title": "T", "items": [ { "n": "a", "sub": [ 1, 2 ] }, { "n": "b", "sub": [] }, { "n": "c", "sub": [ 3 ] } ], "none": [] }""";

    private static Presentation Deck(string marker, params string[] text)
    {
        Presentation deck = BindingDecks.Create(3);
        _ = BindingDecks.AddText(deck.Slides[0], "first");
        _ = BindingDecks.AddMarker(deck.Slides[1], marker);
        _ = BindingDecks.AddText(deck.Slides[1], text);
        _ = BindingDecks.AddText(deck.Slides[2], "last {{title}}");
        return deck;
    }

    [TestMethod]
    public void ThreeItems_MakeThreeSlidesInThePlaceOfTheTemplate()
    {
        using Presentation deck = Deck("bind:each=items", "{{@index}} {{n}} {{title}}{{#if @last}}!{{/if}}");
        var template = ElementRef.Of(deck.Slides[1]);

        BindResult result = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("first ; 0 a T ; 1 b T ; 2 c T! ; last T", BindingDecks.SlidesOf(deck));
        CollectionAssert.AreEqual(deck.Slides.Skip(1).Take(3).Select(static slide => ElementRef.Of(slide)).ToArray(), result.CreatedSlides.ToArray());
        CollectionAssert.AreEqual((ElementRef[])[template], result.RemovedSlides.ToArray());
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("nothing")]
    public void NoItems_RemoveTheSlide(string path)
    {
        using Presentation deck = Deck("bind:each=" + path, "x");

        BindResult result = BindingDecks.Bind(deck, """{ "title": "T", "none": [], "nothing": null }""");

        Assert.AreEqual("first ; last T", BindingDecks.SlidesOf(deck));
        Assert.IsEmpty(result.CreatedSlides);
        Assert.HasCount(1, result.RemovedSlides);
    }

    [TestMethod]
    public void ALoopInARepeatedSlide_SeesTheItem()
    {
        using Presentation deck = Deck("bind:each=items", "{{n}}", "{{#each sub}}", "{{../n}}{{@index}}", "{{/each}}");

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("first ; a/a0/a1 ; b ; c/c0 ; last T", BindingDecks.SlidesOf(deck));
    }

    [TestMethod]
    public void AMarkerOnAShapeWithContent_LeavesTheShape()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "{{n}}");
        box.Name = "Name bind:each=items";

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("a ; b ; c", BindingDecks.SlidesOf(deck));
        Assert.IsTrue(deck.Slides.All(static slide => slide.Shapes.Shapes[0].Name == "Name"));
    }

    [TestMethod]
    public void NotesAndSections_AreKept()
    {
        using Presentation deck = Deck("bind:each=items", "x");
        deck.Slides[1].EnsureNotes().Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder?.Type == PlaceholderType.Body).EnsureTextBody().SetText("Say {{n}}");
        _ = deck.Sections.Add("One", deck.Slides[0]);
        _ = deck.Sections.Add("Two", deck.Slides[1]);

        _ = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("Say a,Say b,Say c", string.Join(',', deck.Slides.Skip(1).Take(3).Select(static slide =>
            BindingDecks.TextOf(slide.Notes!.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder?.Type == PlaceholderType.Body)))));
        Assert.AreEqual("One 1, Two 4", string.Join(", ", deck.Sections.Select(static section => section.Name + " " + section.Slides.Count)));
    }

    [TestMethod]
    public void AnUnresolvedPath_LeavesTheSlide()
    {
        using Presentation deck = Deck("bind:each=missing", "{{title}}");

        BindResult result = BindingDecks.Bind(deck, Data);

        Assert.AreEqual("first ; ,{{title}} ; last T", BindingDecks.SlidesOf(deck));
        Assert.AreEqual("bind:each=missing", deck.Slides[1].Shapes.Shapes[0].Name);
        Assert.AreEqual("missing", result.UnresolvedPaths.Single().Path);
    }

    [TestMethod]
    public void TwoMarkersOnASlide_AreAnError()
    {
        using Presentation deck = Deck("bind:each=items", "x");
        _ = BindingDecks.AddMarker(deck.Slides[1], "bind:each=none");

        Assert.Contains("more than one", BindingDecks.Fail(deck, Data).Single().Message);
    }

    [TestMethod]
    public void AnErrorInARepeatedSlide_NamesTheShapeOfTheTemplateOnce()
    {
        using Presentation deck = Deck("bind:each=items", "{{n | number(\"0\")}}");
        string template = ElementRef.Of(deck.Slides[1].Shapes.Shapes[1]).ToString();

        Assert.AreEqual(template, BindingDecks.Fail(deck, Data).Single().Target);
    }
}
