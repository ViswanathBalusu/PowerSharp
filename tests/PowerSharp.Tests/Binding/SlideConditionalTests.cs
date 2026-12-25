// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Binding;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Slides with a marker shape that has <c>bind:if=path</c> (T40.08.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-043")]
[Requirement("SR-ENH-003")]
public sealed class SlideConditionalTests
{
    [TestMethod]
    [DataRow("bind:if=yes", true)]
    [DataRow("bind:if=no", false)]
    [DataRow("bind:if=missing", false)]
    [DataRow("bind:if=!no", true)]
    public void TheCondition_KeepsOrRemovesTheSlide(string marker, bool stays)
    {
        using Presentation deck = BindingDecks.Create(2);
        _ = BindingDecks.AddText(deck.Slides[0], "a");
        _ = BindingDecks.AddMarker(deck.Slides[0], marker);
        _ = BindingDecks.AddText(deck.Slides[1], "b");

        BindResult result = BindingDecks.Bind(deck, """{ "yes": 1, "no": 0 }""");

        Assert.AreEqual(stays ? "a ; b" : "b", BindingDecks.SlidesOf(deck));
        Assert.HasCount(stays ? 0 : 1, result.RemovedSlides);
        Assert.IsEmpty(result.CreatedSlides);
    }

    [TestMethod]
    public void AHiddenShapeIsAMarkerToo_AndAFilledOneIsNot()
    {
        using Presentation deck = BindingDecks.Create(2);
        foreach (Slide slide in deck.Slides)
        {
            AutoShape box = BindingDecks.AddMarker(slide, "bind:if=no");
            box.Format.Fill = new SolidFill(ColorSpec.FromSrgb(1, 2, 3));
            box.IsHidden = slide == deck.Slides[0];
        }

        _ = BindingDecks.Bind(deck, "{}");

        Assert.IsEmpty(deck.Slides.Single().Shapes.Shapes);
    }

    [TestMethod]
    public void ASection_KeepsItsOtherSlides()
    {
        using Presentation deck = BindingDecks.Create(3);
        _ = deck.Sections.Add("One", deck.Slides[0]);
        _ = BindingDecks.AddMarker(deck.Slides[0], "bind:if=no");
        _ = BindingDecks.AddMarker(deck.Slides[2], "bind:if=no");

        _ = BindingDecks.Bind(deck, "{}");

        Assert.AreEqual("One 1", string.Join(", ", deck.Sections.Select(static section => section.Name + " " + section.Slides.Count)));
    }

    [TestMethod]
    public void AConditionBesideARepetition_DecidesForEachItem()
    {
        using Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddMarker(deck.Slides[0], "bind:each=items bind:if=!hidden");
        _ = BindingDecks.AddText(deck, "{{n}}");

        _ = BindingDecks.Bind(deck, """{ "items": [ { "n": 1 }, { "n": 2, "hidden": true }, { "n": 3 } ] }""");

        Assert.AreEqual("1 ; 3", BindingDecks.SlidesOf(deck));
    }
}
