// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Accessibility.Fixtures.AccessibilityDeckBuilder;

namespace PowerSharp.Tests.Accessibility;

/// <summary>
/// Generated decks with accessibility problems and what the operations make of them (T40.28.06): the criterion of the report changes from fail to pass. The contrast has the same test in
/// <c>PowerSharp.Rendering.Tests</c> (<c>ContrastFixerTests</c>), because only the rendering package can measure it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ENH-011")]
public sealed class RemediationFixtureTests
{
    [TestMethod]
    [Requirement("FR-ENH-221")]
    public void ReadingOrder_1_3_2()
    {
        using Presentation deck = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "right", 400, 105);
        _ = AddText(slide.Shapes.Shapes, "left", 50, 100);
        slide.Shapes.Shapes.BringToFront(slide.Shapes.Shapes[0]);
        Assert.AreEqual(AccessibilityStatus.Fail, Status(deck, "1.3.2"));

        _ = Apply(deck, new FixReadingOrderOperation());

        Assert.AreEqual("Title left right", Order(slide.Shapes.Shapes));
        Assert.AreEqual(AccessibilityStatus.Pass, Status(deck, "1.3.2"));
    }

    [TestMethod]
    [Requirement("FR-ENH-222")]
    public void TableHeaders_1_3_1()
    {
        using Presentation deck = NewDeck(out Slide slide);
        Table table = AddTable(slide, ["Region", "Sales"], ["North", "1"], ["South", "2"]);
        foreach (Run run in Runs(table, 0))
        {
            run.Properties.Bold = true;
        }

        Assert.AreEqual(AccessibilityStatus.Fail, Status(deck, "1.3.1"));

        _ = Apply(deck, new FixTableHeadersOperation());

        Assert.IsTrue(table.Options.FirstRow);
        Assert.AreEqual(AccessibilityStatus.Pass, Status(deck, "1.3.1"));
    }

    // The operation does the half that needs no look at the pictures; the refs that it gives are the other half.
    [TestMethod]
    [Requirement("FR-ENH-224")]
    public void DecorativeMarking_1_1_1()
    {
        using Presentation deck = NewDeck(out Slide slide);
        Shape picture = AddPicture(deck, slide, 50, 100, 200, 200);
        AutoShape dot = slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, Points(400, 100, 20, 20));
        Assert.AreEqual(AccessibilityStatus.Fail, Status(deck, "1.1.1"));

        string[] needs = Refs(Data(Apply(deck, new FixAltTextOperation())), "needsAltText");

        Assert.IsTrue(dot.IsDecorative);
        Assert.AreEqual(Ref(picture), needs.Single());
        _ = Apply(deck, new SetAltTextOperation { Target = needs[0], AltText = "A red dot" });
        Assert.AreEqual(AccessibilityStatus.Pass, Status(deck, "1.1.1"));
    }
}
