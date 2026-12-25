// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>Shapes with <c>bind:if=path</c> (T40.07.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-043")]
[Requirement("SR-ENH-003")]
public sealed class ShapeConditionalTests
{
    [TestMethod]
    [DataRow("bind:if=yes", true)]
    [DataRow("bind:if=no", false)]
    [DataRow("bind:if=missing", false)]
    [DataRow("bind:if=!yes", false)]
    [DataRow("bind:if=!no", true)]
    [DataRow("bind:if=!missing", true)]
    [DataRow("bind:if=yes bind:if=no", false)]
    public void TheCondition_KeepsOrRemovesTheShape(string marker, bool stays)
    {
        foreach (bool isInAltText in (bool[])[false, true])
        {
            using Presentation deck = BindingDecks.Create();
            AutoShape box = BindingDecks.AddText(deck, "{{yes}}");
            if (isInAltText)
            {
                box.AltText = "Sign " + marker;
            }
            else
            {
                box.Name = "Sign " + marker;
            }

            _ = BindingDecks.Bind(deck, """{ "yes": true, "no": false }""");

            Assert.AreEqual(stays, deck.Slides[0].Shapes.Shapes.Contains(box));
            Assert.HasCount(1, deck.Slides);
            if (stays)
            {
                Assert.AreEqual("Sign", isInAltText ? box.AltText : box.Name);
                Assert.AreEqual("true", BindingDecks.TextOf(box));
            }
        }
    }

    [TestMethod]
    public void AShapeInsideOfAGroup_GoesAndTheGroupStays()
    {
        using Presentation deck = BindingDecks.Create();
        AutoShape[] boxes = [BindingDecks.AddText(deck, "a"), BindingDecks.AddText(deck, "b"), BindingDecks.AddText(deck, "c")];
        GroupShape group = deck.Slides[0].Shapes.Group(boxes);
        boxes[1].Name = "bind:if=no";

        _ = BindingDecks.Bind(deck, "{}");

        CollectionAssert.AreEqual((Shape[])[boxes[0], boxes[2]], group.Shapes.ToArray());
    }

    [TestMethod]
    public void AGroup_GoesWithItsShapes()
    {
        using Presentation deck = BindingDecks.Create();
        GroupShape group = deck.Slides[0].Shapes.Group([BindingDecks.AddText(deck, "{{#each}}"), BindingDecks.AddText(deck, "b")]);
        group.Name = "bind:if=no";

        // The tag that is not valid is never read.
        _ = BindingDecks.Bind(deck, "{}");

        Assert.IsEmpty(deck.Slides[0].Shapes.Shapes);
    }
}
