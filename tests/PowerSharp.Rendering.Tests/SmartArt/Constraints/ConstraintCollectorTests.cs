// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Constraints;

[TestClass]
[Requirement("FR-SMA-152")]
public sealed class ConstraintCollectorTests
{
    // root > a, b, g for each node, and in every a an inner b.
    private const string Tree = """
        <layoutNode name="root"><alg type="lin"/><constrLst>{0}</constrLst><forEach axis="ch" ptType="node">
        <layoutNode name="a"><alg type="lin"/><presOf/><layoutNode name="b"><alg type="tx"/><presOf axis="self"/></layoutNode></layoutNode>
        <layoutNode name="b"><alg type="tx"/><presOf axis="self"/></layoutNode>
        <forEach axis="followSib" ptType="sibTrans" cnt="1"><layoutNode name="g"><alg type="sp"/></layoutNode></forEach></forEach></layoutNode>
        """;

    [TestMethod]
    [DataRow("", "root")]
    [DataRow("for=\"self\"", "root")]
    [DataRow("for=\"ch\"", "a b g a b")]
    [DataRow("for=\"ch\" forName=\"b\"", "b b")]
    [DataRow("for=\"des\"", "a b b g a b b")]
    [DataRow("for=\"des\" forName=\"b\"", "b b b b")]
    [DataRow("for=\"ch\" ptType=\"sibTrans\"", "g")]
    [DataRow("for=\"ch\" ptType=\"node\"", "a b a b")]
    [DataRow("for=\"ch\" forName=\"g\" ptType=\"node\"", "")]
    [DataRow("for=\"ch\" forName=\"B\"", "")]
    public void Collect_FindsTheTargets(string selection, string expected)
    {
        ConstraintBinding binding = Collect($"<constr type=\"w\" {selection} val=\"1\"/>", int.MaxValue).Single();
        Assert.AreEqual(expected, string.Join(' ', binding.Targets.Select(static target => target.Name)));
        Assert.AreEqual("root", binding.Declarer.Name);
    }

    [TestMethod]
    public void Collect_KeepsTheOrderAndSkipsUnknownTypes()
    {
        List<ConstraintBinding> bindings = Collect("<constr type=\"w\" val=\"1\"/><constr type=\"none\" val=\"2\"/><constr type=\"new\" val=\"3\"/><constr type=\"h\" val=\"4\"/>", int.MaxValue);
        Assert.AreSequenceEqual(new[] { ConstraintType.Width, ConstraintType.Height }, bindings.Select(static binding => binding.Constraint.Type).ToArray());
    }

    [TestMethod]
    public void Collect_StopsAtTheLimit()
    {
        Assert.IsEmpty(Collect("<constr type=\"w\" val=\"1\"/>", 0));
    }

    private static List<ConstraintBinding> Collect(string constraints, int steps)
    {
        using var diagram = new TestDiagram(Tree.Replace("{0}", constraints, StringComparison.Ordinal), TestDiagram.Nodes(2));
        var root = LayoutItem.Create(PresentationTreeBuilder.Build(diagram.Diagram.Data, diagram.Diagram.Definitions!.Layout!).Root!);
        return ConstraintCollector.Collect(root, () => steps-- > 0);
    }
}
