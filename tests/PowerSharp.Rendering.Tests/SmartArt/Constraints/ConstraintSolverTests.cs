// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Constraints;

[TestClass]
[Requirement("FR-SMA-153")]
[Requirement("FR-SMA-154")]
[Requirement("FR-SMA-155")]
[Requirement("FR-SMA-156")]
[Requirement("FR-SMA-159")]
public sealed class ConstraintSolverTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/constraints");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Constraints_GiveTheShapesOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/constraints", name);
    }

    [TestMethod]
    [DataRow("w for=ch val=30", "", 30)]
    [DataRow("w for=ch val=30|w for=ch val=40", "", 40, DisplayName = "the last of a list")]
    [DataRow("w for=ch val=30", "w val=50", 30, DisplayName = "an ancestor before the item itself")]
    [DataRow("w for=ch refType=h refFor=ch refForName=b fact=0.5|h for=ch forName=b val=80", "", 40, DisplayName = "a reference")]
    [DataRow("w for=ch refType=userA refFor=ch refForName=b fact=2|userA for=ch val=7", "", 14, DisplayName = "a user variable")]
    [DataRow("w for=ch refType=userZ|userZ val=9", "", 9, DisplayName = "a user variable of the root")]
    [DataRow("w for=ch val=30", "w refType=userB op=lte|userB val=20", 20, DisplayName = "an upper bound")]
    [DataRow("w for=ch val=30", "w refType=userB op=gte|userB val=45", 45, DisplayName = "a lower bound")]
    [DataRow("w for=ch val=30", "w op=lte val=20", 30, DisplayName = "a bound without a reference")]
    [DataRow("w for=ch val=30", "w refType=userB op=equ fact=3|userB val=5", 15, DisplayName = "an equality of the item itself")]
    [DataRow("w for=ch val=30|w for=ch op=equ val=40", "", 30, DisplayName = "a value for a group")]
    [DataRow("", "", 100, DisplayName = "the default")]
    [DataRow("w for=ch refType=h refFor=ch refForName=none val=12", "", 12, DisplayName = "a reference to nothing")]
    public void Get_FollowsTheConstraints(string root, string own, double expected)
    {
        Assert.AreEqual(expected, Solve(root, own, static (solver, item) => solver.Get(item, ConstraintType.Width)), 1e-9);
    }

    [TestMethod]
    [DataRow(ConstraintType.PrimaryFontSize, 36)]
    [DataRow(ConstraintType.SecondaryFontSize, 28)]
    [DataRow(ConstraintType.LeftMargin, 20.16)]
    [DataRow(ConstraintType.Right, 100)]
    [DataRow(ConstraintType.CenterY, 50)]
    [DataRow(ConstraintType.Left, 0)]
    [DataRow(ConstraintType.PyramidAccentRatio, 0.33)]
    [DataRow(ConstraintType.UserK, 0)]
    public void Get_HasDefaults(ConstraintType type, double expected)
    {
        Assert.AreEqual(expected, Solve(string.Empty, string.Empty, (solver, item) => solver.Get(item, type)), 1e-9);
    }

    [TestMethod]
    public void Cycle_IsBrokenWithTheDefault()
    {
        Assert.AreEqual((50, true), Solve("w for=ch refType=h refFor=ch refForName=a fact=0.5|h for=ch refType=w refFor=ch refForName=a", string.Empty, static (solver, item) => (solver.Get(item, ConstraintType.Width), solver.HadCycle)));
    }

    [TestMethod]
    public void Cycle_IsReported()
    {
        using var diagram = new TestDiagram(Definition("w for=ch refType=h refFor=ch refForName=a|h for=ch refType=w refFor=ch refForName=a", string.Empty), TestDiagram.Nodes(1));
        Assert.HasCount(2, diagram.Lay());
        Assert.AreEqual("PS1812", diagram.Codes);
    }

    [TestMethod]
    public void EqualHeights_ShareWhatOneItemGrowsTo()
    {
        // The text of the first needs more than 20 mm: one character of 100 pt is 100 pt high at least, which is 35 mm.
        const string Layout = """
            <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="40"/><constr type="h" for="ch" op="equ" val="20"/><constr type="primFontSz" for="ch" forName="a" val="100"/>
            <constr type="primFontSz" for="ch" forName="b" val="5"/><constr type="tMarg" for="ch" val="0"/><constr type="bMarg" for="ch" val="0"/></constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/><presOf axis="ch" ptType="node" cnt="1"/><ruleLst><rule type="h" val="INF"/></ruleLst></layoutNode>
            <layoutNode name="b"><alg type="tx"/><shape type="rect"/><presOf axis="ch" ptType="node" cnt="1"/></layoutNode></layoutNode>
            """;
        using var diagram = new TestDiagram(Layout, TestDiagram.Nodes(1));
        IReadOnlyList<OutputShape> shapes = diagram.Run();
        Assert.IsGreaterThan(30 * 36000, shapes[0].Bounds.Height.Emu);
        Assert.AreEqual(shapes[0].Bounds.Height, shapes[1].Bounds.Height);
    }

    [TestMethod]
    [Requirement("RR-SMA-003")]
    public void Limit_FailsTheLayout()
    {
        using var diagram = new TestDiagram(Definition("w for=ch val=30", string.Empty), TestDiagram.Nodes(1));
        var root = LayoutItem.Create(PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Root!);
        var solver = new ConstraintSolver(root, 1);
        Assert.IsTrue(solver.IsExhausted);
        Assert.AreEqual(0, solver.Get(root, ConstraintType.Width));
    }

    private static T Solve<T>(string root, string own, Func<ConstraintSolver, LayoutItem, T> get)
    {
        using var diagram = new TestDiagram(Definition(root, own), TestDiagram.Nodes(1));
        var item = LayoutItem.Create(PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Root!);
        return get(new ConstraintSolver(item, 1000), item.Children[0]);
    }

    private static string Definition(string root, string own)
    {
        return $"""
            <layoutNode name="root"><alg type="lin"/><constrLst>{Constraints(root)}</constrLst>
            <layoutNode name="a"><alg type="tx"/><shape type="rect"/><presOf axis="ch" ptType="node"/><constrLst>{Constraints(own)}</constrLst></layoutNode>
            <layoutNode name="b"><alg type="tx"/><shape type="rect"/><presOf axis="ch" ptType="node"/></layoutNode></layoutNode>
            """;
    }

    // "w for=ch val=30|h val=2"
    private static string Constraints(string text)
    {
        return string.Concat(text.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(static constraint =>
        {
            string[] parts = constraint.Split(' ');
            return $"<constr type=\"{parts[0]}\" " + string.Join(' ', parts.Skip(1).Select(static part => part.Replace("=", "=\"", StringComparison.Ordinal) + "\"")) + "/>";
        }));
    }
}
