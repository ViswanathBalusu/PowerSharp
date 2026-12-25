// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.TextFit;

[TestClass]
[Requirement("FR-SMA-197")]
public sealed class FitReportTests
{
    private const string Definition = """
        <layoutNode name="root"><alg type="lin"/><constrLst><constr type="w" for="ch" val="40"/><constr type="h" for="ch" val="50"/><constr type="primFontSz" for="ch" forName="t" val="30"/></constrLst>
        <forEach axis="ch" ptType="node"><layoutNode name="t"><alg type="tx"/><shape type="rect"/><presOf axis="self"/><constrLst><constr type="lMarg"/><constr type="rMarg"/></constrLst></layoutNode>
        <layoutNode name="mark"><alg type="sp"/><shape type="ellipse"/></layoutNode></forEach></layoutNode>
        """;

    // 40 mm are 113.39 pt: seven characters of 15 pt fit, ten do not.
    [TestMethod]
    public void EveryTextShape_HasOneReport()
    {
        using var diagram = new TestDiagram(Definition, [new SmartArtNodeSpec("aaaaaaa"), new SmartArtNodeSpec("bbbbbbbbbb")]);
        _ = diagram.Run(400, 100);
        IReadOnlyList<SmartArtNode> nodes = diagram.Diagram.GetAllNodes();
        Assert.AreSequenceEqual(nodes.Select(static node => (SmartArtNodeKey?)node.Key).ToArray(), diagram.Fit.Select(static report => report.Node).ToArray());
        Assert.AreSequenceEqual(["t", "t"], diagram.Fit.Select(static report => report.PresentationName).ToArray());
        Assert.AreSequenceEqual([(30f, false), (30f, true)], diagram.Fit.Select(static report => (report.FontSizePt, report.Overflows)).ToArray());
        Assert.AreEqual("PS1813", diagram.Codes);
    }

    [TestMethod]
    public void ShapeWithoutText_HasNone()
    {
        using var diagram = new TestDiagram(Definition, [new SmartArtNodeSpec(string.Empty)]);
        _ = diagram.Run();
        Assert.IsEmpty(diagram.Fit);
    }
}
