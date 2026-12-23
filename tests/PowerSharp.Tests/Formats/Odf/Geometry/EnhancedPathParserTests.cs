// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>
/// Enhanced paths (T23.06.02, FR-ODP-142). Every command is drawn in a shape of 4 cm by 2 cm with a view box of 100 by 100 and compared with points computed here;
/// the senses of rotation are those that LibreOffice 26.8 draws.
/// </summary>
[TestClass]
public sealed class EnhancedPathParserTests
{
    private static List<(double X, double Y)> Draw(string path)
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape(EnhancedGeometryRun.Path(path), viewBox: "0 0 100 100"));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
        return EnhancedGeometryRun.Flatten(shape);
    }

    private static string Words(string path)
    {
        using var run = new OdfReadRun();
        EnhancedPath read = EnhancedPathParser.Parse(path, new OdpLimits(), run.Scope.Diagnostics);
        return string.Join(' ', read.Commands.Select(static c => c.Command + "" + c.First + (c.Repetition > 0 ? "r" + c.Repetition : ""))) + (read.IsComplete ? "" : " !");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    [DataRow("M 10 20 L 30 40 50 60 Z N", "M0 L2 L4r1 Z6 N6")]
    [DataRow("M10,20L30,40Z", "M0 L2 Z4")]
    [DataRow("M 0 0 10 10 20 20", "M0 L2r1 L4r2", DisplayName = "more points of a move are lines")]
    [DataRow("M ?f0 $1 L right bottom -1.5e2 +.5 F S N", "M0 L2 L4r1 F6 S6 N6")]
    [DataRow("M 0 0 X 1 1 2 2 Y 3 3", "M0 X2 X4r1 Y6")]
    [DataRow("M 0 0 L 1", "M0 !", DisplayName = "a missing parameter ends the path")]
    [DataRow("M 0 0 G 1 2 L 3 4", "M0 !", DisplayName = "an unknown command ends the path")]
    [DataRow("M 0 0 L $x 4", "M0 !")]
    [DataRow("M 0 0 L 5 5 N M", "M0 L2 N4", DisplayName = "LibreOffice ends paths in a letter without parameters")]
    [DataRow("", "")]
    public void Parse_SplitsCommandsAndRepetitions(string path, string expected)
    {
        Assert.AreEqual(expected, Words(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void Lines_AreDrawn()
    {
        EnhancedGeometryRun.AreSame([(0.1, 0.2), (0.9, 0.2), (0.5, 0.8), (0.1, 0.2)], Draw("M 10 20 L 90 20 50 80 Z N"), 1e-6);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void Curves_AreDrawn()
    {
        static (double X, double Y) Cubic(double t)
        {
            double u = 1 - t;
            return ((3 * u * t * t) + (t * t * t), (3 * u * u * t) + (3 * u * t * t));
        }

        static (double X, double Y) Quadratic(double t)
        {
            return ((2 * (1 - t) * t * 0.5) + (t * t), 2 * (1 - t) * t);
        }

        EnhancedGeometryRun.AreSame([.. Enumerable.Range(0, 101).Select(i => Cubic(i / 100.0))], Draw("M 0 0 C 0 100 100 100 100 0 N"));
        EnhancedGeometryRun.AreSame([.. Enumerable.Range(0, 101).Select(i => Quadratic(i / 100.0))], Draw("M 0 0 Q 50 100 100 0 N"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    [DataRow("U 50 50 40 30 0 90 N", 0.0, 90.0, false)]
    [DataRow("U 50 50 40 30 90 0 N", 90.0, 270.0, false)]
    [DataRow("U 50 50 40 30 0 360 N", 0.0, 360.0, false)]
    [DataRow("U 50 50 40 30 -90 30 N", -90.0, 120.0, false)]
    [DataRow("M 0 0 T 50 50 40 30 30 200 N", 30.0, 170.0, true)]
    public void AngleEllipses_RunClockwise(string path, double from, double swing, bool joined)
    {
        IEnumerable<(double X, double Y)> ellipse = EnhancedGeometryRun.Ellipse(0.5, 0.5, 0.4, 0.3, from, swing);
        EnhancedGeometryRun.AreSame([.. joined ? ellipse.Prepend((0, 0)) : ellipse], Draw(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    // From the right of the box to its top: a quarter counterclockwise, or three quarters clockwise.
    [DataRow("M 100 100 A 0 0 100 100 100 50 50 0 N", -90.0, true)]
    [DataRow("B 0 0 100 100 100 50 50 0 N", -90.0, false)]
    [DataRow("M 100 100 W 0 0 100 100 100 50 50 0 N", 270.0, true)]
    [DataRow("V 0 0 100 100 100 50 50 0 N", 270.0, false)]
    public void BoxArcs_RunByTheirCommand(string path, double swing, bool joined)
    {
        IEnumerable<(double X, double Y)> ellipse = EnhancedGeometryRun.Ellipse(0.5, 0.5, 0.5, 0.5, 0, swing);
        EnhancedGeometryRun.AreSame([.. joined ? ellipse.Prepend((1, 1)) : ellipse], Draw(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    // X leaves along the horizontal: the center is below the start. Y leaves along the vertical: the center is beside it.
    [DataRow("M 0 0 X 100 100 N", 0.0, 1.0, -90.0, 90.0)]
    [DataRow("M 0 0 Y 100 100 N", 1.0, 0.0, 180.0, -90.0)]
    [DataRow("M 100 0 X 0 100 N", 1.0, 1.0, -90.0, -90.0)]
    [DataRow("M 100 0 Y 0 100 N", 0.0, 0.0, 0.0, 90.0)]
    [DataRow("M 100 100 X 0 0 N", 1.0, 0.0, 90.0, 90.0)]
    [DataRow("M 100 100 Y 0 0 N", 0.0, 1.0, 0.0, -90.0)]
    [DataRow("M 0 100 X 100 0 N", 0.0, 0.0, 90.0, -90.0)]
    [DataRow("M 0 100 Y 100 0 N", 1.0, 1.0, 180.0, 90.0)]
    public void Quadrants_LeaveAlongTheirAxis(string path, double centerX, double centerY, double from, double swing)
    {
        EnhancedGeometryRun.AreSame([.. EnhancedGeometryRun.Ellipse(centerX, centerY, 1, 1, from, swing)], Draw(path));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void Quadrants_OfOneCommand_TakeTurns()
    {
        // A rounded top: up on the left, then right, then down.
        EnhancedGeometryRun.AreSame([.. EnhancedGeometryRun.Ellipse(0.5, 0.5, 0.5, 0.5, 180, 180)], Draw("M 0 50 Y 50 0 100 50 N"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void SubPaths_HaveTheirOwnFillAndStroke()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape(EnhancedGeometryRun.Path("M 0 0 L 9 9 F N M 0 0 L 9 9 S N M 0 0 L 9 9 N")));
        IReadOnlyList<GeometryPath> paths = ((CustomGeometry)shape.Geometry!).Paths;
        Assert.AreEqual("None Normal Normal", string.Join(' ', paths.Select(static p => p.Fill)));
        Assert.AreEqual("True False True", string.Join(' ', paths.Select(static p => p.Stroke)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void ViewBox_WithoutExtent_CountsInHundredthsOfAMillimeter()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape(EnhancedGeometryRun.Path("M 0 0 L 4000 0 logwidth logheight Z N"), viewBox: "0 0 0 0"));
        EnhancedGeometryRun.AreSame([(0, 0), (1, 0), (1, 1), (0, 0)], EnhancedGeometryRun.Flatten(shape), 1e-6);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void ViewBox_WithAnOrigin_MovesThePath()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(
            run,
            EnhancedGeometryRun.Shape(EnhancedGeometryRun.Path("M left top L right ?f0 left bottom Z N"), EnhancedGeometryRun.Equation("f0", "top+height/2"), viewBox: "-50 20 100 40"));
        EnhancedGeometryRun.AreSame([(0, 0), (1, 0.5), (0, 1), (0, 0)], EnhancedGeometryRun.Flatten(shape), 1e-6);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void BrokenPath_IsDrawnUpToTheMistake_AndReported()
    {
        using var run = new OdfReadRun();
        AutoShape shape = EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape(EnhancedGeometryRun.Path("M 0 0 L 100 100 @ 5"), viewBox: "0 0 100 100"));
        EnhancedGeometryRun.AreSame([(0, 0), (1, 1)], EnhancedGeometryRun.Flatten(shape), 1e-6);
        Assert.AreEqual(1, run.Count("PS2312"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-142")]
    public void TooManyCommands_StopTheOperation()
    {
        using var run = new OdfReadRun();
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => EnhancedPathParser.Parse("M 0 0 L 1 1 2 2 3 3", new OdpLimits { MaxEnhancedPathCommandsPerShape = 3 }, run.Scope.Diagnostics));
        Assert.AreEqual("PS0511", error.Code.Value);
    }
}
