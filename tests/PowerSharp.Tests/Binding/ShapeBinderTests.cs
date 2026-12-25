// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Binding;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Values for shapes by a marker in their name or alternative text (T40.07.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-041")]
[Requirement("SR-ENH-003")]
public sealed class ShapeBinderTests
{
    [TestMethod]
    public void AMarkerInTheName_GivesTheValueWithTheFormattingOfTheFirstRun()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddRuns(deck, ("Old ", 10), ("text", 20));
        _ = box.TextBody!.AddParagraph("More");
        box.Name = "Customer bind:customer.name";

        _ = BindingDecks.Bind(deck, """{ "customer": { "name": "Ada\nLovelace" } }""");

        Assert.AreEqual("Ada:10|\\:10|Lovelace:10", BindingDecks.RunsOf(box));
        Assert.HasCount(1, box.TextBody.Paragraphs);
        Assert.AreEqual("Customer", box.Name);
    }

    [TestMethod]
    public void AMarkerInTheAlternativeText_LeavesTheOtherWords()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "x");
        box.AltText = "The total bind:total of the year";
        string name = box.Name;

        _ = BindingDecks.Bind(deck, """{ "total": 12.5 }""");

        Assert.AreEqual("12.5", BindingDecks.TextOf(box));
        Assert.AreEqual("The total of the year", box.AltText);
        Assert.AreEqual(name, box.Name);
    }

    [TestMethod]
    public void AShapeThatHasOnlyMarkers_GetsAnotherNameAndNoAlternativeText()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "x");
        box.Name = "bind:a";
        box.AltText = "bind:a";

        _ = BindingDecks.Bind(deck, """{ "a": 1 }""");

        Assert.AreEqual("TextBox " + box.Id, box.Name);
        Assert.IsNull(box.AltText);
    }

    [TestMethod]
    public void AnEmptyPlaceholder_TakesTheValueAndInheritsItsFormatting()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        AutoShape title = slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is not null);
        title.Name = "bind:title";

        _ = BindingDecks.Bind(deck, """{ "title": "Report" }""");

        Run run = title.TextBody!.Paragraphs.Single().Runs.Single();
        Assert.AreEqual("Report", run.Text);
        Assert.IsNull(run.Properties.Size);
        Assert.IsNotNull(title.Placeholder);
    }

    [TestMethod]
    [DataRow("bind:")]
    [DataRow("bind: a")]
    [DataRow("rebind:a")]
    [DataRow("Bind:a")]
    public void OtherWords_AreNoMarkers(string name)
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "x");
        box.Name = name;

        _ = BindingDecks.Bind(deck, """{ "a": 1 }""");

        Assert.AreEqual(name + "|x", box.Name + "|" + BindingDecks.TextOf(box));
    }

    [TestMethod]
    public void AQuotedKeyCanHaveSpaces()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "x");
        box.Name = "A bind:[\"full name\"][0] z";

        _ = BindingDecks.Bind(deck, """{ "full name": [ "Ada" ] }""");

        Assert.AreEqual("A z|Ada", box.Name + "|" + BindingDecks.TextOf(box));
    }

    [TestMethod]
    [DataRow("bind:a+b")]
    [DataRow("bind:a}}{{b")]
    [DataRow("bind:a|upper")]
    [DataRow("bind:if=")]
    [DataRow("bind:if=a==b")]
    [DataRow("bind:each=a()")]
    [DataRow("bind:a;fit=big")]
    [DataRow("bind:a bind:b")]
    [DataRow("bind:a;fit=cover")]
    public void AMarkerThatCannotBeUsed_IsAnError(string name)
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape box = BindingDecks.AddText(deck, "x");
        box.Name = name;

        Assert.AreEqual("PSA4003", BindingDecks.Fail(deck, """{ "a": 1, "b": 2 }""")[0].Code);
    }

    [TestMethod]
    public void TagsOfNotesAndOfGroups_AreBoundToo()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape first = BindingDecks.AddText(deck, "{{a}}");
        AutoShape second = BindingDecks.AddText(deck, "{{a}}2");
        _ = deck.Slides[0].Shapes.Group([first, second]);
        NotesSlide notes = deck.Slides[0].EnsureNotes();
        AutoShape body = notes.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder?.Type == PlaceholderType.Body);
        body.EnsureTextBody().SetText("Say {{a}}");

        _ = BindingDecks.Bind(deck, """{ "a": "x" }""");

        Assert.AreEqual("x x2 Say x", string.Join(' ', BindingDecks.TextOf(first), BindingDecks.TextOf(second), BindingDecks.TextOf(body)));
    }

    [TestMethod]
    public void AMarkerOnSomethingWithoutAValue_IsAnError()
    {
        using Presentation deck = BindingDecks.Create();
        deck.Slides[0].Shapes.Shapes.AddTable(1, 1, BindingDecks.Box).Name = "bind:a";

        Assert.Contains("no value of its own", BindingDecks.Fail(deck, """{ "a": 1 }""").Single().Message);
    }
}
