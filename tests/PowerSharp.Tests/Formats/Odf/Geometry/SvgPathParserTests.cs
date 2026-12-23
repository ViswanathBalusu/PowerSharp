// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>The path data of <c>draw:path</c> (T23.05.03, FR-ODP-119): every command, implicit repeats, number syntax and arcs, placed in the view box.</summary>
[TestClass]
public sealed class SvgPathParserTests
{
    // A shape of 1,000 by 1,000 EMU with a view box of 100 by 100: ten EMU to the unit.
    private static string Convert(string data, string viewBox = "0 0 100 100", long width = 1_000, long height = 1_000)
    {
        using var run = new OdfReadRun();
        OdfViewBox? box = OdfPathGeometry.TryReadViewBox(viewBox, out OdfViewBox read) ? read : null;
        CustomGeometry? geometry = OdfPathGeometry.FromPath(data, box, new Length(width), new Length(height), run.Document, null);
        return geometry is null ? "invalid" : string.Join(' ', geometry.Paths[0].Commands.Select(Text));
    }

    private static string Text(PathCommand command)
    {
        return command switch
        {
            MoveToCommand move => "M" + P(move.Point),
            LineToCommand line => "L" + P(line.Point),
            QuadraticBezierToCommand quad => "Q" + P(quad.Control) + ";" + P(quad.End),
            CubicBezierToCommand cubic => "C" + P(cubic.Control1) + ";" + P(cubic.Control2) + ";" + P(cubic.End),
            ArcToCommand arc => string.Create(CultureInfo.InvariantCulture, $"A{arc.WidthRadius},{arc.HeightRadius};{arc.StartAngle.Literal / 60_000.0:0.###};{arc.SwingAngle.Literal / 60_000.0:0.###}"),
            _ => "Z",
        };
    }

    private static string P(GeometryPoint point)
    {
        return point.X + "," + point.Y;
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    [DataRow("M10 20 L30 40", "M100,200 L300,400")]
    [DataRow("m10 20 l30 40", "M100,200 L400,600")]
    [DataRow("M10 20 H50 V60", "M100,200 L500,200 L500,600")]
    [DataRow("M10 20 h50 v60", "M100,200 L600,200 L600,800")]
    [DataRow("M0 0 C10 0 20 10 20 20", "M0,0 C100,0;200,100;200,200")]
    [DataRow("M10 10 c10 0 20 10 20 20", "M100,100 C200,100;300,200;300,300")]
    // The first control point of S and T is the reflection of the last one.
    [DataRow("M0 0 C10 0 20 10 20 20 S30 40 40 40", "M0,0 C100,0;200,100;200,200 C200,300;300,400;400,400")]
    [DataRow("M0 0 c10 0 20 10 20 20 s10 20 20 20", "M0,0 C100,0;200,100;200,200 C200,300;300,400;400,400")]
    [DataRow("M0 0 Q10 0 20 20 T40 40", "M0,0 Q100,0;200,200 Q300,400;400,400")]
    [DataRow("M0 0 q10 0 20 20 t20 20", "M0,0 Q100,0;200,200 Q300,400;400,400")]
    [DataRow("M0 0 L10 0 L10 10 Z", "M0,0 L100,0 L100,100 Z")]
    [DataRow("M0 0 l10 0 l0 10 z", "M0,0 L100,0 L100,100 Z")]
    public void Convert_EveryCommand_AbsoluteAndRelative(string data, string expected)
    {
        Assert.AreEqual(expected, Convert(data));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    [DataRow("M0 0 10 0 10 10", "M0,0 L100,0 L100,100")]
    [DataRow("m5 5 10 0 0 10", "M50,50 L150,50 L150,150")]
    [DataRow("M0 0L10 0 10 10", "M0,0 L100,0 L100,100")]
    [DataRow("M0 0h10 10", "M0,0 L100,0 L200,0")]
    public void Convert_ImplicitRepeats(string data, string expected)
    {
        Assert.AreEqual(expected, Convert(data));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    [DataRow("M.5.5L1e1-5", "M5,5 L100,-50")]
    [DataRow("M+1,-1L-.5,1.5E+1", "M10,-10 L-5,150")]
    [DataRow(" \t\nM 1 , 2\r\nL 3 4 ", "M10,20 L30,40")]
    [DataRow("L10 10", "invalid")]
    [DataRow("M10", "invalid")]
    [DataRow("M1 2 X3 4", "invalid")]
    [DataRow("", "invalid")]
    [DataRow("M1e30 0", "invalid")]
    public void Convert_NumberSyntaxAndErrors(string data, string expected)
    {
        Assert.AreEqual(expected, Convert(data));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    // From (10,0) to (0,10) with the radius 10 there are two circles: around (0,0) and around (10,10). The sweep flag 1 is clockwise on the page.
    [DataRow("M10 0 A10 10 0 0 1 0 10", "M100,0 A100,100;0;90")]
    [DataRow("M10 0 A10 10 0 0 0 0 10", "M100,0 A100,100;270;-90")]
    [DataRow("M10 0 A10 10 0 1 1 0 10", "M100,0 A100,100;270;270")]
    [DataRow("M10 0 A10 10 0 1 0 0 10", "M100,0 A100,100;0;-270")]
    // Flags need no separator.
    [DataRow("M10 0a10 10 0 01-10 10", "M100,0 A100,100;0;90")]
    // A radius that is too small grows to half of the chord.
    [DataRow("M0 0 A1 1 0 0 1 20 0", "M0,0 A100,100;180;180")]
    // A radius of zero is a line, and an arc to where it starts is nothing.
    [DataRow("M0 0 A0 5 0 0 1 20 0", "M0,0 L200,0")]
    [DataRow("M5 5 A5 5 0 0 1 5 5 L6 6", "M50,50 L60,60")]
    public void Convert_Arcs_AreArcsOfTheModel(string data, string expected)
    {
        Assert.AreEqual(expected, Convert(data));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    public void Convert_ArcInAStretchedBox_HasTheAnglesOfTheEllipse()
    {
        // The circle of radius 10 becomes 200 by 100. The point at 45 degrees of the circle is at atan(100 / 200) = 26.565 degrees.
        const string Data = "M10 0 A10 10 0 0 1 7.0710678 7.0710678";
        Assert.AreEqual("M200,0 A200,100;0;26.565", Convert(Data, width: 2_000));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    public void Convert_TurnedEllipse_IsCurvesThatEndAtTheEndPoint()
    {
        string result = Convert("M10 0 A20 10 30 0 1 0 10");
        StringAssert.StartsWith(result, "M100,0 C");
        StringAssert.EndsWith(result, ";0,100");
        Assert.IsFalse(result.Contains('A', StringComparison.Ordinal));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    public void Convert_ViewBox_MovesAndScales()
    {
        Assert.AreEqual("M0,0 L500,1000", Convert("M-50 100 L0 200", viewBox: "-50 100 100 100"));

        // Without a view box the path fills the shape, and a box without height leaves everything on one line.
        Assert.AreEqual("M0,0 L1000,1000", Convert("M3 4 L7 12", viewBox: ""));
        Assert.AreEqual("M0,0 L1000,0", Convert("M0 0 L100 0", viewBox: "0 0 100 0", height: 0));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-119")]
    public void Read_DrawPath_IsCustomGeometry()
    {
        using var run = new OdfReadRun();
        Slide slide = run.ReadShapes("<draw:path svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"2cm\" svg:height=\"1cm\" svg:viewBox=\"0 0 200 100\" svg:d=\"M0 0h200v100z\"/>");
        var shape = (AutoShape)slide.Shapes.Shapes[0];
        CustomGeometry geometry = Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        Assert.AreEqual("M0,0 L720000,0 L720000,360000 Z", string.Join(' ', geometry.Paths[0].Commands.Select(Text)));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }
}
