// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-179")]
[Requirement("FR-SMA-190")]
public sealed class TextAlgorithmTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/text", "text-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Text_IsThatOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/text", name);
    }

    // The parameters for children count as soon as the shape shows a child.
    [TestMethod]
    [DataRow("", false, "Center False")]
    [DataRow("", true, "Top False")]
    [DataRow("""<param type="txAnchorVert" val="b"/><param type="txAnchorHorz" val="ctr"/>""", false, "Bottom True")]
    [DataRow("""<param type="txAnchorVert" val="b"/><param type="txAnchorHorz" val="ctr"/>""", true, "Top False")]
    [DataRow("""<param type="txAnchorVertCh" val="mid"/><param type="txAnchorHorzCh" val="ctr"/>""", true, "Center True")]
    public void Anchor_FollowsTheParameters(string parameters, bool hasChild, string expected)
    {
        ShownTextFrame frame = Lay(parameters, hasChild, isRightToLeft: false).TextFrame!;
        Assert.AreEqual(expected, frame.Anchor + " " + frame.CentersAnchor);
    }

    [TestMethod]
    [DataRow("", false, false, "Center")]
    [DataRow("", false, true, "Center")]
    [DataRow("", true, false, "Left Left")]
    [DataRow("", true, true, "Right Right")]
    [DataRow("""<param type="parTxLTRAlign" val="r"/>""", false, false, "Right")]
    [DataRow("""<param type="parTxRTLAlign" val="l"/>""", false, true, "Left")]
    [DataRow("""<param type="shpTxLTRAlignCh" val="ctr"/>""", true, false, "Center Center")]
    [DataRow("""<param type="shpTxRTLAlignCh" val="l"/>""", true, true, "Left Left")]
    public void Alignment_FollowsTheDirectionOfTheText(string parameters, bool hasChild, bool isRightToLeft, string expected)
    {
        OutputShape shape = Lay(parameters, hasChild, isRightToLeft);
        Assert.AreEqual(expected, string.Join(' ', shape.Text.Select(paragraph => TextAlgorithm.GetStyle(shape.Item, paragraph, hasChild, 12).Alignment)));
    }

    // Lines of the test font are as high as the font size at 100 %, and the box has 85.04 pt for two of them.
    [TestMethod]
    public void LineSpacing_DecidesTheSizeThatFits()
    {
        float normal = FindSize("""<param type="lnSpPar" val="100"/>""");
        Assert.AreEqual(42f, normal);
        Assert.IsGreaterThan(normal, FindSize(string.Empty));
        Assert.IsLessThan(normal, FindSize("""<param type="lnSpPar" val="150"/>"""));
    }

    private static float FindSize(string parameters)
    {
        using var diagram = new TestDiagram(
            Box(parameters).Replace("""<constr type="primFontSz" val="12"/>""", """<constr type="primFontSz" val="60"/>""", StringComparison.Ordinal)
                .Replace("</constrLst></layoutNode>", """</constrLst><ruleLst><rule type="primFontSz" val="5"/></ruleLst></layoutNode>""", StringComparison.Ordinal),
            [new SmartArtNodeSpec("aaaaaaa bbbbbbb")]);
        _ = diagram.Run();
        return diagram.Fit[0].FontSizePt;
    }

    private static OutputShape Lay(string parameters, bool hasChild, bool isRightToLeft)
    {
        using var diagram = new TestDiagram(Box(parameters, presents: "all"), [new SmartArtNodeSpec("A", hasChild ? [new SmartArtNodeSpec("B")] : null)]);
        foreach (SmartArtNode node in diagram.Diagram.GetAllNodes())
        {
            node.Text.Paragraphs[0].Properties.RightToLeft = isRightToLeft;
        }

        return diagram.Run().Single();
    }
    // One shape of 60 by 30 in the middle of the frame, with margins of 0.
    private static string Box(string parameters, string shape = "", string presents = "self")
    {
        string points = presents == "self" ? "axis=\"self\"" : "axis=\"desOrSelf\" ptType=\"node\"";
        return $"""
            <layoutNode name="root"><alg type="composite"/><constrLst><constr type="w" for="ch" val="60"/><constr type="h" for="ch" val="30"/></constrLst>
            <forEach axis="ch" ptType="node" cnt="1"><layoutNode name="t"><alg type="tx">{parameters}</alg><shape type="rect" {shape}/><presOf {points}/>
            <constrLst><constr type="primFontSz" val="12"/><constr type="secFontSz" val="9"/><constr type="lMarg"/><constr type="tMarg"/><constr type="rMarg"/><constr type="bMarg"/></constrLst></layoutNode></forEach></layoutNode>
            """;
    }
}
