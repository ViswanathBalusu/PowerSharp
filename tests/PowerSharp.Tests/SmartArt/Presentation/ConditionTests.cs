// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The functions, operators and values of <c>dgm:if</c> (T18.10.04). The expected values are those that PowerPoint gave (docs/smartart/engine-notes.md).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-136")]
public sealed class ConditionTests
{
    // A transition of X is Xp or Xs; the last sibling transitions, Es, Cs and Ds, are hidden.
    private const string Outline = "A{B{E} C} D";

    [TestMethod]
    [DataRow("0", "ch", "node", FunctionType.Count, 2)]
    [DataRow("0", "ch", "all", FunctionType.Count, 5)]
    [DataRow("0", "ch par", "node", FunctionType.Count, 2, DisplayName = "cnt counts a point as often as it is selected")]
    [DataRow("E", "ch", "node", FunctionType.Count, 0)]
    [DataRow("A", "self", "node", FunctionType.Position, 1)]
    [DataRow("D", "self", "node", FunctionType.Position, 2)]
    [DataRow("D", "self", "all", FunctionType.Position, 5)]
    [DataRow("0", "self", "all", FunctionType.Position, 0)]
    [DataRow("Ds", "self", "sibTrans", FunctionType.Position, 0)]
    [DataRow("E", "ch", "node", FunctionType.Position, 0)]
    [DataRow("E", "par followSib", "node node", FunctionType.Position, 2, DisplayName = "pos is that of the first point among its own siblings")]
    [DataRow("A", "self", "node", FunctionType.ReversePosition, 2)]
    [DataRow("D", "self", "node", FunctionType.ReversePosition, 1)]
    [DataRow("0", "self", "all", FunctionType.ReversePosition, 0)]
    [DataRow("A", "self", "node", FunctionType.PositionEven, 0)]
    [DataRow("D", "self", "node", FunctionType.PositionEven, 1)]
    [DataRow("0", "self", "all", FunctionType.PositionEven, 0)]
    [DataRow("A", "self", "node", FunctionType.PositionOdd, 1)]
    [DataRow("D", "self", "node", FunctionType.PositionOdd, 0)]
    [DataRow("0", "self", "all", FunctionType.PositionOdd, 0)]
    [DataRow("0", "self", "all", FunctionType.Depth, 0)]
    [DataRow("E", "self", "node", FunctionType.Depth, 3)]
    [DataRow("Ep", "self", "all", FunctionType.Depth, 3)]
    [DataRow("0", "par", "all", FunctionType.Depth, 0)]
    [DataRow("0", "des", "node", FunctionType.MaxDepth, 3)]
    [DataRow("A", "des", "node", FunctionType.MaxDepth, 2)]
    [DataRow("A", "self", "node", FunctionType.MaxDepth, 1)]
    [DataRow("E", "des", "node", FunctionType.MaxDepth, 1)]
    public void Functions_GiveTheValueOfPowerPoint(string context, string axis, string pointType, FunctionType function, int expected)
    {
        using var deck = new Deck(Outline);

        int[] values = [.. Enumerable.Range(-1, 8).Where(value => Evaluate(deck, context, If(On(axis, pointType), function, FunctionOperator.Equal, value.ToString(System.Globalization.CultureInfo.InvariantCulture))))];

        Assert.AreEqual(expected, values.Single());
    }

    [TestMethod]
    [DataRow(FunctionOperator.Equal, "2")]
    [DataRow(FunctionOperator.NotEqual, "1 3")]
    [DataRow(FunctionOperator.GreaterThan, "1")]
    [DataRow(FunctionOperator.LessThan, "3")]
    [DataRow(FunctionOperator.GreaterThanOrEqual, "1 2")]
    [DataRow(FunctionOperator.LessThanOrEqual, "2 3")]
    public void Operators_CompareWithTwo(FunctionOperator comparison, string expected)
    {
        using var deck = new Deck(Outline);

        Assert.AreEqual(expected, string.Join(' ', "123".Where(value => Evaluate(deck, "0", If(On("ch", "node"), FunctionType.Count, comparison, value.ToString())))));
    }

    [TestMethod]
    public void Choose_TakesTheFirstTrueBranchOrElse()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), Choose(
            Leaf("other"),
            If(On("self", "node"), FunctionType.Position, FunctionOperator.Equal, "1", Leaf("first")),
            If(On("self", "node"), FunctionType.Position, FunctionOperator.LessThan, "3", Leaf("second")))));
        using var deck = new Deck("A B C");

        Assert.AreEqual("root@0[0](first@A[A] second@B[B] other@C[C])", Write(PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root)).Root!));
    }

    [TestMethod]
    public void WithoutATrueBranchOrElse_NothingIsBuilt()
    {
        LayoutNode root = Node("root", Choose(null, If(On("ch", "node"), FunctionType.Count, FunctionOperator.Equal, "9", Leaf("no"))), Leaf("after"));
        using var deck = new Deck("A");

        Assert.AreEqual("root@0[0](after@0[0])", Write(PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root)).Root!));
    }

    [TestMethod]
    public void UnreadableConditions_AreFalseAndReportedOnce()
    {
        Iteration nodes = On("ch", "node");
        LayoutNode root = Node("root", Each(nodes, Choose(
            Leaf("other"),
            If(nodes, FunctionType.Count, FunctionOperator.NotEqual, "many", Leaf("value")),
            If(nodes, FunctionType.Unknown, FunctionOperator.NotEqual, "9", Leaf("function")),
            If(nodes, FunctionType.Count, FunctionOperator.Unknown, "0", Leaf("operator")))));
        using var deck = new Deck("A B");

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root));

        Assert.AreEqual("root@0[0](other@A[A] other@B[B])", Write(build.Root!));
        Assert.AreEqual(3, build.UnreadableConditions);
        var sink = new RecordingDiagnosticsSink();
        build.Report(new DiagnosticsReporter(sink), new DiagnosticLocation(PartName: "/ppt/diagrams/layout1.xml"), "frame");
        Assert.AreEqual("PS1810", string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())));
    }

    private static bool Evaluate(Deck deck, string context, IfElement branch)
    {
        var navigator = new DataNavigator(deck.Data);
        SmartArtPoint point = deck.Data.FindPoint(context)!;
        var evaluator = new ConditionEvaluator(navigator, new IterationSelector(navigator, ResourceLimits.Server));
        bool result = evaluator.Evaluate(branch, point, new PresentationInstance(new LayoutNode(), point, null));
        Assert.AreEqual(0, evaluator.UnreadableCount);
        return result;
    }
}
