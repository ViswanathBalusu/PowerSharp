// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Algorithms;

[TestClass]
[Requirement("FR-SMA-196")]
public sealed class TextRotationTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/text", "turn-");

    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Text_IsThatOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/text", name);
    }

    // Left, top, width and height in millimeters, and the rotation against the shape. A shape turned by a quarter is 30 by 60.
    [TestMethod]
    [DataRow("upr", 0, "50 35 60 30 0")]
    [DataRow("upr", 90, "50 35 60 30 -90")]
    [DataRow("upr", 180, "50 35 60 30 180")]
    [DataRow("upr", 270, "50 35 60 30 90")]
    [DataRow("grav", 0, "50 35 60 30 0")]
    [DataRow("grav", 90, "65 20 30 60 0")]
    [DataRow("grav", 180, "50 35 60 30 180")]
    [DataRow("grav", 270, "65 20 30 60 0")]
    [DataRow("none", 180, "50 35 60 30 0")]
    public void Text_TurnsAgainstTheShape(string mode, int rotation, string expected)
    {
        using var diagram = new TestDiagram(Box($"""<param type="autoTxRot" val="{mode}"/>""", $"rot=\"{rotation}\""), TestDiagram.Nodes(1));
        ShownTextFrame frame = diagram.Run()[0].TextFrame!;
        Assert.AreEqual(expected, FormattableString.Invariant(
            $"{Mm(frame.Bounds.X.Emu)} {Mm(frame.Bounds.Y.Emu)} {Mm(frame.Bounds.Width.Emu)} {Mm(frame.Bounds.Height.Emu)} {frame.Rotation.Degrees}"));

        static double Mm(long emu)
        {
            return Math.Round(emu / 36000.0, 2);
        }
    }

    // A word of ten characters is 5 times its size long: 170.08 pt along the width of 60 mm, 85.04 pt along the height of 30 mm.
    [TestMethod]
    [DataRow("horz", 34f)]
    [DataRow("vert", 17f)]
    public void VerticalText_FitsAlongTheHeight(string direction, float expected)
    {
        using var diagram = new TestDiagram(
            Box($"""<param type="txBlDir" val="{direction}"/>""").Replace("""<constr type="primFontSz" val="12"/>""", """<constr type="primFontSz" val="60"/>""", StringComparison.Ordinal)
                .Replace("</constrLst></layoutNode>", """</constrLst><ruleLst><rule type="primFontSz" val="5"/></ruleLst></layoutNode>""", StringComparison.Ordinal),
            [new SmartArtNodeSpec("aaaaaaaaaa")]);
        OutputShape shape = diagram.Run()[0];
        Assert.AreEqual((expected, direction == "vert"), (diagram.Fit[0].FontSizePt, shape.TextFrame!.IsVertical));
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
