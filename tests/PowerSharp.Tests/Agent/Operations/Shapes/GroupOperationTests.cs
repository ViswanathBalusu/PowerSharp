// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.RichText;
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
    public void Group_RejectsShapesOfDifferentParents_AndAShapeListedTwice()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, AutoShape c) = Three();
        GroupShape group = deck.Slide.Shapes.Group([a, b]);

        OpError parents = SingleError(deck, new GroupOperation { Targets = RefsOf(a, c) });
        Assert.AreEqual("PSA0904", parents.Code);
        Assert.AreEqual("/ops/0/targets", parents.JsonPointer);
        StringAssert.Contains(string.Join(' ', parents.Message, parents.Hint, parents.Found), Ref(group), "The error names the parent of each target.");

        OpError twice = SingleError(deck, new GroupOperation { Targets = RefsOf(c, c) });
        Assert.AreEqual("PSA3806", twice.Code);
        Assert.AreEqual("/ops/0/targets/1", twice.JsonPointer);
    }

    [TestMethod]
    public void Ungroup_ReturnsTheChildren_AndListsEverythingItDropped()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        GroupShape group = deck.Slide.Shapes.Group([a, b]);
        group.Format.Effects = EffectList.Empty with { SoftEdge = new SoftEdge(new PowerSharp.Primitives.Length(12_700)) };
        group.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.OrthographicFront, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
        group.ClickAction = Hyperlink.NextSlide;
        _ = deck.Slide.GetOrCreateTiming().MainSequence.AddEffect(group, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        string reference = Ref(group);

        OperationResult result = Kit.Apply(deck.Presentation, new UngroupOperation { Target = reference }).Applied().Result.Operations[0];

        CollectionAssert.AreEqual(RefsOf(a, b), result.Changed.Select(static item => item.ToString()).ToArray());
        CollectionAssert.AreEqual(new[] { reference }, result.Deleted.Select(static item => item.ToString()).ToArray());
        OperationDiagnostic warning = result.Diagnostics.Single(static diagnostic => diagnostic.Code == "PSA0907");
        Assert.AreEqual(reference, warning.Ref);
        foreach (string dropped in new[] { "effects", "3D scene", "hyperlinks", "animations" })
        {
            StringAssert.Contains(warning.Message, dropped);
        }
    }

    [TestMethod]
    public void Ungroup_WarnsOnlyWhenSomethingIsDropped()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b, _) = Three();
        GroupShape group = deck.Slide.Shapes.Group([a, b]);

        Assert.IsEmpty(Kit.Apply(deck.Presentation, new UngroupOperation { Target = Ref(group) }).Applied().Result.Operations[0].Diagnostics);
    }

    [TestMethod]
    public void Ungroup_RejectsAShapeThatIsNoGroup_AndAnUnknownRef()
    {
        (ShapeDeck deck, AutoShape a, _, _) = Three();

        OpError kind = SingleError(deck, new UngroupOperation { Target = Ref(a) });
        Assert.AreEqual("PSA3804", kind.Code);
        Assert.AreEqual("/ops/0/target", kind.JsonPointer);
        Assert.AreEqual("PSA3803", SingleError(deck, new UngroupOperation { Target = "slide:999/shape:1" }).Code);
    }

    [TestMethod]
    public void Ungroup_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new UngroupOperation { Target = Ref(deck.Slide.Shapes.Shapes.OfType<GroupShape>().Single()) }, static deck => deck.Slide.Shapes.Group([deck.Slide.Shapes.Shapes[0], deck.Slide.Shapes.Shapes[1]]));
    }

    [TestMethod]
    public void Group_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => new GroupOperation { Targets = RefsOf(deck.Slide.Shapes.Shapes[0], deck.Slide.Shapes.Shapes[1]) });
    }
}
