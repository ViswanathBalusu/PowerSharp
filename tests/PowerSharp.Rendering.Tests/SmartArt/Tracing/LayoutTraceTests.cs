// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
        Assert.Contains("-> " + fitted.ToString(System.Globalization.CultureInfo.InvariantCulture) + " pt", fit.Detail);
        Assert.IsTrue(entries.Any(static entry => entry.Step == TraceStep.Constraint && entry.ElementPath.Contains("/constrLst/constr[", StringComparison.Ordinal)));
        Assert.IsTrue(entries.Any(static entry => entry.Step == TraceStep.Rule && entry.ElementPath.Contains("/ruleLst/rule[", StringComparison.Ordinal)));
        Assert.IsEmpty(result.Trace.HiddenNodes);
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
