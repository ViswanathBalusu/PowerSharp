// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using static PowerSharp.Tests.Agent.Operations.Shapes.ShapeOps;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>Tests of the group and ungroup operations (T09.14.04, FR-SHP-418, FR-SHP-419).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-418")]
[Requirement("FR-SHP-419")]
[Requirement("TR-SHP-012")]
public sealed class GroupOperationTests
{
    [TestMethod]
    public void Group_MakesANamedGroup_AndUngroupGivesTheShapesBack()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();

        ApplyResult result = Kit.Apply(deck.Presentation, new GroupOperation { Targets = RefsOf(a, b), Name = "Pair" }).Applied().Result;

        var group = (GroupShape)deck.Slide.Shapes.Shapes[0];
        Assert.AreEqual("Pair", group.Name);
        Assert.HasCount(2, group.Shapes);
        Assert.Contains(Ref(group), result.Operations[0].Created.Select(static item => item.ToString()));

        group.Format.Effects = EffectList.Empty with { SoftEdge = new SoftEdge(new PowerSharp.Primitives.Length(12_700)) };
        ApplyResult ungrouped = Kit.Apply(deck.Presentation, new UngroupOperation { Target = Ref(group) }).Applied().Result;

        Assert.AreEqual("ABC", Order(deck));
        Assert.HasCount(1, ungrouped.Operations[0].Diagnostics);
        Assert.AreEqual("PSA0907", ungrouped.Operations[0].Diagnostics[0].Code);
        StringAssert.Contains(ungrouped.Operations[0].Diagnostics[0].Message, "effects");
    }

    [TestMethod]
    public void Group_RejectsOneShapeAndPlaceholdersAndUnknownRefs()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();

        // One ref is below the schema's minimum.
        Assert.AreEqual("PSA3806", SingleError(deck, new GroupOperation { Targets = RefsOf(a) }).Code);
        Assert.AreEqual("PSA3803", SingleError(deck, new GroupOperation { Targets = [Ref(a), "slide:999/shape:1"] }).Code);
        AutoShape placeholder = ShapeDeck.Add(deck.Slide, new AutoShape { Name = "P" }, PlaceholderType.Body, ShapeDeck.Full(0, 0, 10, 10));
        Assert.AreEqual("PSA0906", SingleError(deck, new GroupOperation { Targets = RefsOf(b, placeholder) }).Code);
    }

    [TestMethod]
    public void Group_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new GroupOperation { Targets = RefsOf(deck.Slide.Shapes.Shapes[0], deck.Slide.Shapes.Shapes[1]) });
    }
}
