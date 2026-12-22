// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The layout variables of conditions and presentation points (T18.10.05), and the direction of a diagram.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-138")]
public sealed class VariableTests
{
    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("-12", -12)]
    [DataRow("false", 0)]
    [DataRow("true", 1)]
    [DataRow("norm", 0)]
    [DataRow("rev", 1)]
    [DataRow("none", 0)]
    [DataRow("one", 1)]
    [DataRow("branch", 2)]
    [DataRow("lvl", 1)]
    [DataRow("exact", 0)]
    [DataRow("rel", 1)]
    [DataRow("l", 0)]
    [DataRow("r", 1)]
    [DataRow("hang", 2)]
    [DataRow("std", 3)]
    public void Values_AreIntegers(string text, int expected)
    {
        Assert.IsTrue(VariableResolver.TryParse(text, out int value));
        Assert.AreEqual(expected, value);
    }

    [TestMethod]
    public void NearestDeclaration_Counts()
    {
        // The inner node declares only chMax, so that the direction comes from the root. The list applies also to a choose that stands before it.
        LayoutNode root = Node(
            "root",
            Declare(new LayoutVariables(ChildMax: 5, Direction: LayoutDirection.Reversed)),
            Node(
                "inner",
                Is(LayoutVariableKind.ChildMax, "2"),
                Is(LayoutVariableKind.Direction, "rev"),
                Is(LayoutVariableKind.HierarchyBranch, "0"),
                Declare(new LayoutVariables(ChildMax: 2))));

        Assert.AreEqual("root@0[0](inner@0(ChildMax@0[0] Direction@0[0] HierarchyBranch@0[0]))", Build(root));
    }

    [TestMethod]
    public void StoredVariables_ReplaceTheDeclaredOnes()
    {
        LayoutNode root = Node("root", Declare(new LayoutVariables(ChildMax: 5, Direction: LayoutDirection.Reversed)), Is(LayoutVariableKind.ChildMax, "0"), Is(LayoutVariableKind.Direction, "norm"));
        using var deck = new Deck("A", root);
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        PointPropertySet set = deck.Data.Points.Single(static point => point.Type == PointType.Presentation).PropertySet!;
        Assert.AreEqual("chMax=5,dir=rev", Text(set.LayoutVariables!));

        // Without chMax nothing declares it now: the list of the point stands for that of the layout node, not beside it.
        set.LayoutVariables = VariableResolver.ToPoint(new LayoutVariables(Direction: LayoutDirection.Normal));

        Assert.AreEqual("root@0[0](ChildMax@0[0] Direction@0[0])", Write(PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root)).Root!));
    }

    [TestMethod]
    public void PointVariables_StandInSchemaOrderWithoutDefaults()
    {
        PointLayoutVariables variables = VariableResolver.ToPoint(new LayoutVariables(
            OrgChart: true, ChildMax: -1, ChildPreferred: 3, BulletEnabled: false, LayoutDirection.Normal, OrgChartBranchStyle.BothHanging, AnimateOne.One, AnimateLevel.Level, ResizeHandles.Exact));

        Assert.AreEqual("orgChart=1,chMax=,chPref=3,bulletEnabled=,dir=,hierBranch=hang,animOne=,animLvl=lvl,resizeHandles=exact", Text(variables));
    }

    [TestMethod]
    [Requirement("FR-SMA-004")]
    public void SetReversed_KeepsTheOtherVariables()
    {
        LayoutNode root = Node("root", Declare(new LayoutVariables(ChildPreferred: 1, ResizeHandles: ResizeHandles.Exact)), Choose(Leaf("ltr"), If(LayoutVariableKind.Direction, "rev", Leaf("rtl"))));
        using var deck = new Deck("A", root);
        SmartArtDiagram diagram = deck.Diagram;
        Assert.IsFalse(diagram.IsReversed);
        long version = deck.Presentation.Version;

        diagram.SetReversed(false);
        Assert.AreEqual(version, deck.Presentation.Version);
        diagram.SetReversed(true);

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.IsTrue(diagram.IsReversed);
        Assert.IsTrue(diagram.IsPresentationStale);
        Assert.AreEqual("chPref=1,dir=rev,resizeHandles=exact", Text(Root(diagram)));
        Assert.IsTrue(diagram.RebuildPresentation());
        Assert.Contains("rtl", deck.Data.Points.Select(static point => point.PropertySet?.PresentationName));
        Assert.IsFalse(diagram.IsPresentationStale);

        diagram.SetReversed(false);
        Assert.IsFalse(diagram.IsReversed);
        Assert.AreEqual("chPref=1,dir=,resizeHandles=exact", Text(Root(diagram)));
        Assert.IsTrue(diagram.RebuildPresentation());
        Assert.Contains("ltr", deck.Data.Points.Select(static point => point.PropertySet?.PresentationName));
    }

    [TestMethod]
    [Requirement("FR-SMA-004")]
    public void IsReversed_ReadsTheDefinitionWithoutPoints()
    {
        using var deck = new Deck("A", Node("root", Declare(new LayoutVariables(Direction: LayoutDirection.Reversed))));

        Assert.IsTrue(deck.Diagram.IsReversed);
        deck.Diagram.SetReversed(false);
        Assert.IsFalse(deck.Diagram.IsReversed);
    }

    private static PointLayoutVariables Root(SmartArtDiagram diagram)
    {
        return diagram.Data.Points.First(static point => point.PropertySet?.PresentationName == "root").PropertySet!.LayoutVariables!;
    }

    // A node named after the variable when it has the value.
    private static ChooseElement Is(LayoutVariableKind variable, string value)
    {
        return Choose(null, If(variable, value, Leaf(variable.ToString())));
    }

    private static string Text(PointLayoutVariables variables)
    {
        return string.Join(',', variables.Variables.Select(static variable => variable.Name + "=" + variable.Value));
    }

    private static string Build(LayoutNode root)
    {
        using var deck = new Deck("A");
        return Write(PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root)).Root!);
    }
}
