// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.SmartArt.Editing;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
public sealed class InstantiationTests
{
    /// <summary>
    /// The expected tree is the one that PowerPoint 16.0 build 20625 saved for this definition and these five nodes: the presentation points,
    /// their <c>presParOf</c> order and their <c>presOf</c> sources (<c>p</c> and <c>s</c> are the parent and sibling transition of a node).
    /// </summary>
    [TestMethod]
    public void Build_GivesTheTreeThatPowerPointGives()
    {
        LayoutNode root = Node(
            "root",
            Of(),
            Each("lvl", On("ch", "node"), Leaf("item"), Node("kids", Of(), Ref("lvl")), Each(On("followSib", "sibTrans", count: "1"), Node("gap"))),
            Node("probe", Ref("flat", On("ch", "node"))),
            Node("unused", new ChooseElement { Branches = [new IfElement { Children = [Each("flat", On("ch", "sibTrans", "0", "2"), Leaf("p"))] }] }),
            Node("lastHost", Each(On("ch", "sibTrans", "0", "-1", "1"), Leaf("last"))),
            Node("backHost", Each(On("ch", "node", start: "-1", step: "-1"), Leaf("back"))),
            Node("zeroHost", Each(On("ch", "node", start: "0", count: "1"), Leaf("zero"))));

        Assert.AreEqual(
            "root@0[0](item@A[A] kids@A(item@B[B] kids@B(item@C[C] kids@C)) gap@As item@D[D] kids@D gap@Ds item@E[E] kids@E "
            + "probe@0(p@Ds[Ds] p@Es[Es]) unused@0 lastHost@0(last@Es[Es]) backHost@0(back@E[E] back@D[D] back@A[A]) zeroHost@0(zero@A[A]))",
            Build("A { B { C } } D E", root));
    }

    [TestMethod]
    public void NestedForEach_RunsTheInnerLoopForEachPointOfTheOuter()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), Node("row", Each(On("ch", "node"), Leaf("cell")))));

        Assert.AreEqual("root@0(row@A(cell@B[B] cell@C[C]) row@D(cell@E[E]))", Build("A { B C } D { E }", root));
    }

    [TestMethod]
    public void Ref_ReusesTheNamedForEachWithItsIteration()
    {
        LayoutNode root = Node(
            "root",
            Node("first", Each("nodes", On("ch", "node"), Leaf("item"))),
            Node("second", Ref("nodes", On("self", "doc"))),
            Node("third", Ref("nodes")));

        Assert.AreEqual("root@0(first@0(item@A[A] item@D[D]) second@0(item@A[A] item@D[D]) third@0(item@A[A] item@D[D]))", Build("A D", root));
    }

    [TestMethod]
    public void UnresolvedRef_UsesTheElementItself()
    {
        LayoutNode root = Node("root", new ForEachElement { Ref = "missing", Iteration = On("ch", "node"), Children = [Leaf("item")] });

        Assert.AreEqual("root@0(item@A[A])", Build("A", root));
    }

    [TestMethod]
    public void RefCycle_IsStopped()
    {
        // The two loops call each other without moving to another point.
        LayoutNode root = Node(
            "root",
            Each("one", On("ch", "node"), Node("a", Each("turn", On("self", "all"), Node("b", Ref("turn"))))),
            Node("after"));
        using var deck = new Deck("A D");

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root));

        Assert.AreEqual("root@0(a@A(b@A) a@D(b@D) after@0)", Write(build.Root!));
        Assert.AreEqual((1, null), (build.StoppedCycles, build.Limit));
        var sink = new RecordingDiagnosticsSink();
        build.Report(new DiagnosticsReporter(sink), new DiagnosticLocation(PartName: "/ppt/diagrams/data1.xml"), "frame");
        Assert.AreEqual("PS1811", string.Join(' ', sink.Diagnostics.Select(static d => d.Code.ToString())));
    }

    [TestMethod]
    public void Elements_AttachToTheInstanceOfTheirLayoutNode()
    {
        var algorithm = new AlgorithmElement { Type = AlgorithmType.Linear };
        var shape = new ShapeElement { Type = "rect" };
        var variables = new LayoutVariables();
        LayoutNode root = Node("root", new VariableListElement { Variables = variables }, algorithm, Each(On("ch", "node"), Node("item", shape, Of(On("desOrSelf", "node")))));
        using var deck = new Deck("A { B { C } }");

        PresentationInstance built = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root)).Root!;

        Assert.AreSame(algorithm, built.Algorithm);
        Assert.AreSame(variables, built.Variables);
        PresentationInstance item = built.Children.Single();
        Assert.AreSame(shape, item.Shape);
        Assert.AreSame(built, item.Parent);
        Assert.AreEqual("root@0(item@A[A B C])", Write(built));
    }

    [TestMethod]
    public void Choose_TakesTheFirstTrueBranchOrElse()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), new ChooseElement
        {
            Branches = [new IfElement { Value = "A", Children = [Leaf("first")] }, new IfElement { Value = "A", Children = [Leaf("never")] }],
            Else = new ElseElement { Children = [Leaf("other")] },
        }));
        using var deck = new Deck("A D");

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root), static (branch, context, _) => context.ModelId == branch.Value);

        Assert.AreEqual("root@0(first@A[A] other@D[D])", Write(build.Root!));
    }

    [TestMethod]
    public void DeepData_DoesNotOverflowTheStack()
    {
        var outline = new StringBuilder("1");
        for (int i = 2; i <= 2_000; i++)
        {
            _ = outline.Append(System.Globalization.CultureInfo.InvariantCulture, $" {{ {i}");
        }

        _ = outline.Append(' ').Append(string.Join(' ', Enumerable.Repeat("}", 1_999)));
        LayoutNode root = Node("root", Each("down", On("ch", "node"), Node("level", Ref("down"))));
        using var deck = new Deck(outline.ToString());

        PresentationInstance? instance = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root)).Root;

        int depth = 0;
        for (; instance is { Children.Count: 1 }; instance = instance.Children[0])
        {
            depth++;
        }

        Assert.AreEqual(2_000, depth);
    }

    [TestMethod]
    [DataRow(12, "par ch", "SmartArtMaxPresentationPoints", 1_000_000, DisplayName = "every order of the siblings")]
    [DataRow(400, "", "SmartArtMaxPresentationPoints", 100_000, DisplayName = "every pair of the nodes")]
    public void HostileRecursion_EndsInTheLimit(int nodes, string axis, string name, int value)
    {
        // Without an axis of its own the inner loop runs over all pairs; with one it recurses through itself.
        ForEachElement inner = axis.Length == 0 ? Each(On("root ch", "all node"), Node("n")) : Each("again", On(axis, "all node"), Node("n"), Ref("again"));
        LayoutNode root = Node("root", Each(On("ch", "node"), inner));
        using var deck = new Deck(string.Join(' ', Enumerable.Range(1, nodes)));

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root));

        Assert.IsNull(build.Root);
        Assert.AreEqual((name, (long)value), (build.Limit!.Name, build.Limit.Value));
        var sink = new RecordingDiagnosticsSink();
        build.Report(new DiagnosticsReporter(sink), new DiagnosticLocation(PartName: "/ppt/diagrams/data1.xml"), "frame");
        Assert.Contains("PS1808", sink.Diagnostics.Select(static d => d.Code.ToString()).ToList());
    }

    [TestMethod]
    public void ManyConstraintsOnManyInstances_EndInTheLimit()
    {
        var constraints = new ConstraintListElement { Constraints = [.. Enumerable.Range(0, 2_000).Select(static _ => new Constraint(ConstraintType.Width))] };
        LayoutNode root = Node("root", Each(On("ch", "node"), Node("item", constraints)));
        using var deck = new Deck(string.Join(' ', Enumerable.Range(1, 600)));

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root));

        Assert.IsNull(build.Root);
        Assert.AreEqual(1_000_000L, build.Limit!.Value);
    }

    [TestMethod]
    public void Cancellation_StopsTheBuild()
    {
        using var deck = new Deck("A");

        _ = Assert.ThrowsExactly<OperationCanceledException>(
            () => PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(Node("root", Leaf("x"))), cancellationToken: new CancellationToken(true)));
    }

    private static string Build(string outline, LayoutNode root)
    {
        using var deck = new Deck(outline);
        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root));
        Assert.AreEqual((0, null), (build.StoppedCycles, build.Limit));
        return Write(build.Root!);
    }

    private static string Write(PresentationInstance instance)
    {
        string text = instance.LayoutNode.Name + "@" + instance.Context.ModelId;
        if (instance.PresentationOf.Count > 0)
        {
            text += "[" + string.Join(' ', instance.PresentationOf.Select(static point => point.ModelId)) + "]";
        }

        return instance.Children.Count == 0 ? text : text + "(" + string.Join(' ', instance.Children.Select(Write)) + ")";
    }

    private static LayoutNode Node(string name, params LayoutElement[] children)
    {
        return new LayoutNode { Name = name, Children = children };
    }

    private static LayoutNode Leaf(string name)
    {
        return Node(name, Of(On("self", "all")));
    }

    private static PresentationOfElement Of(Iteration iteration = default)
    {
        return new PresentationOfElement { Iteration = iteration };
    }

    private static ForEachElement Each(Iteration iteration, params LayoutElement[] children)
    {
        return new ForEachElement { Iteration = iteration, Children = children };
    }

    private static ForEachElement Each(string name, Iteration iteration, params LayoutElement[] children)
    {
        return new ForEachElement { Name = name, Iteration = iteration, Children = children };
    }

    private static ForEachElement Ref(string name, Iteration iteration = default)
    {
        return new ForEachElement { Ref = name, Iteration = iteration };
    }

    private static Iteration On(string axis, string pointType, string? hide = null, string? start = null, string? count = null, string? step = null)
    {
        var raw = new Dictionary<string, string>();
        var iteration = Iteration.Parse(axis, pointType, hide, start, count, step, raw);
        Assert.IsEmpty(raw);
        return iteration;
    }

    private sealed class Deck : IDisposable
    {
        private readonly Presentation _presentation;

        public Deck(string outline)
        {
            Data = EditingDeck.Load(outline, out _presentation).Data;
        }

        public SmartArtDataModel Data { get; }

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }
}
