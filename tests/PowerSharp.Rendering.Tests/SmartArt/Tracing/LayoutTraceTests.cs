// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Tracing;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Tracing;

/// <summary>The trace of a layout (T18.32.05, spec 18 section 6.16).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-280")]
public sealed class LayoutTraceTests
{
    // The step, the node by its place in the diagram, the presentation point, the element of the layout definition and what it did.
    private const string Snapshot = """
        FrameFit - stepRow layoutNode[@name='stepRow']: the content is scaled to 0.263
        Constraint 1 step layoutNode[@name='stepRow']/constrLst/constr[1]: Width = 100
        Constraint 1 step layoutNode[@name='stepRow']/constrLst/constr[2]: Height = 60
        Constraint 1 step layoutNode[@name='stepRow']/constrLst/constr[5]: PrimaryFontSize = 17
        Constraint 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/constrLst/constr[1]: Height = 60
        Constraint 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/constrLst/constr[2]: LeftMargin = 5.1
        Constraint 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/constrLst/constr[3]: TopMargin = 5.1
        Constraint 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/constrLst/constr[4]: RightMargin = 5.1
        Constraint 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/constrLst/constr[5]: BottomMargin = 5.1
        Rule 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/ruleLst/rule[1]: PrimaryFontSize 65 -> 18
        Rule 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/ruleLst/rule[3]: PrimaryFontSize 18 -> 17
        FontFit 1 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']: font size 65 pt -> 17 pt
        Rule 2 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/ruleLst/rule[1]: PrimaryFontSize 65 -> 18
        Rule 2 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/ruleLst/rule[3]: PrimaryFontSize 18 -> 17
        FontFit 2 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']: font size 65 pt -> 17 pt
        Rule 3 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/ruleLst/rule[1]: PrimaryFontSize 65 -> 18
        Rule 3 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']/ruleLst/rule[3]: PrimaryFontSize 18 -> 17
        FontFit 3 step layoutNode[@name='stepRow']/forEach[@name='eachStep']/layoutNode[@name='step']: font size 65 pt -> 17 pt
        """;

    private static readonly string s_long = string.Join(' ', Enumerable.Repeat("several words of text", 5));

    [TestMethod]
    public void BasicProcessWithShrunkText_TellsTheConstraintsRulesAndFontSizes()
    {
        using SmartArtTestDeck deck = Deck();

        SmartArtLayoutResult result = deck.Service.Layout(deck.Frame, Traced(), CancellationToken.None);

        SmartArtTraceEntry[] entries = [.. result.Trace!.Entries];
        SmartArtTraceEntry[] fits = [.. entries.Where(static entry => entry.Step == TraceStep.FontFit)];
        SmartArtNodeKey first = deck.Diagram.Nodes[0].Key;
        SmartArtTraceEntry fit = fits.Single(entry => entry.Node == first);
        Assert.IsNotEmpty(fit.PresentationName);
        Assert.EndsWith("layoutNode[@name='" + fit.PresentationName + "']", fit.ElementPath);
        Assert.HasCount(3, fits);
        double fitted = result.Fit.Single(report => report.Node == first).FontSizePt;
        Assert.Contains("-> " + fitted.ToString(CultureInfo.InvariantCulture) + " pt", fit.Detail);
        Assert.IsTrue(entries.Any(static entry => entry.Step == TraceStep.Constraint && entry.ElementPath.Contains("/constrLst/constr[", StringComparison.Ordinal)));
        Assert.IsTrue(entries.Any(static entry => entry.Step == TraceStep.Rule && entry.ElementPath.Contains("/ruleLst/rule[", StringComparison.Ordinal)));
        Assert.IsEmpty(result.Trace.HiddenNodes);
    }

    // Every constraint that is applied has an entry too; those of the first box stand for them.
    [TestMethod]
    public void BasicProcessWithShrunkText_Snapshot()
    {
        using SmartArtTestDeck deck = Deck();

        SmartArtLayoutResult result = deck.Service.Layout(deck.Frame, Traced(), CancellationToken.None);

        SmartArtNodeKey?[] nodes = [null, .. deck.Diagram.Nodes.Select(static node => (SmartArtNodeKey?)node.Key)];
        IEnumerable<string> lines = result.Trace!.Entries.Where(entry => entry.Step != TraceStep.Constraint || entry.Node == nodes[1])
            .Select(entry => $"{entry.Step} {(entry.Node is null ? "-" : Array.IndexOf(nodes, entry.Node).ToString(CultureInfo.InvariantCulture))} {entry.PresentationName} {entry.ElementPath}: {entry.Detail}");
        Assert.AreEqual(Snapshot.ReplaceLineEndings("\n"), string.Join('\n', lines));
    }

    [TestMethod]
    public void MissingDefinition_IsAFallback()
    {
        using SmartArtTestDeck deck = Deck();
        deck.Diagram.Definitions = null;

        SmartArtTraceEntry entry = deck.Service.Layout(deck.Frame, Traced(), CancellationToken.None).Trace!.Entries.Single();

        Assert.AreEqual(TraceStep.Fallback, entry.Step);
        Assert.StartsWith("PS1805: ", entry.Detail);
    }

    [TestMethod]
    public void SameDiagram_GivesTheSameTrace()
    {
        using SmartArtTestDeck deck = Deck();

        SmartArtTraceEntry[] once = [.. deck.Service.Layout(deck.Frame, Traced(), CancellationToken.None).Trace!.Entries];
        SmartArtTraceEntry[] again = [.. deck.Service.Layout(deck.Frame, Traced(), CancellationToken.None).Trace!.Entries];

        Assert.AreSequenceEqual(once, again);
    }

    [TestMethod]
    public void WithoutARequest_NothingIsRecorded()
    {
        using SmartArtTestDeck deck = Deck();
        int before = LayoutTraceRecorder.Created;

        SmartArtLayoutResult result = deck.Service.Layout(deck.Frame, new SmartArtLayoutRequest(), CancellationToken.None);

        Assert.IsNull(result.Trace);
        Assert.AreEqual(before, LayoutTraceRecorder.Created);
    }

    private static SmartArtLayoutRequest Traced()
    {
        return new SmartArtLayoutRequest(ProduceDrawing: false) { Trace = true };
    }

    private static SmartArtTestDeck Deck()
    {
        return new SmartArtTestDeck(SmartArtLayout.BasicProcess, new SmartArtCreateOptions { Nodes = [new(s_long), new(s_long), new(s_long)] });
    }
}
