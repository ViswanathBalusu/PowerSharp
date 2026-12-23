// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>Handles, text areas, glue points, mirrors and stretch points of enhanced geometry (T23.06.04, FR-ODP-144, FR-ODP-145, FR-ODP-147, FR-ODP-148).</summary>
[TestClass]
public sealed class EnhancedGeometryExtrasTests
{
    private const string Box = "M 0 0 L 21600 0 21600 21600 0 21600 Z N";

    private static AutoShape Read(OdfReadRun run, string attributes, string children = "", string size = "svg:width=\"4cm\" svg:height=\"2cm\"", string text = "")
    {
        return EnhancedGeometryRun.Read(run, EnhancedGeometryRun.Shape(attributes, children, size, text));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-144")]
    public void XYHandle_ChangesItsModifiers()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(
            run,
            EnhancedGeometryRun.Path("M $0 $1 L 21600 0 Z N", "draw:modifiers=\"5400 7200\""),
            "<draw:handle draw:handle-position=\"$0 $1\" draw:handle-range-x-minimum=\"0\" draw:handle-range-x-maximum=\"10800\" draw:handle-range-y-minimum=\"?low\" draw:handle-range-y-maximum=\"21600\"/>"
            + EnhancedGeometryRun.Equation("low", "$0/2"));
        EvaluatedHandle handle = EnhancedGeometryRun.Evaluate(shape).Handles.Single();
        Assert.AreEqual(HandleKind.XY, handle.Kind);
        Assert.AreEqual(OdfReadRun.Cm(1), handle.X, 1);
        Assert.AreEqual(OdfReadRun.Cm(2.0 / 3), handle.Y, 1);
        Assert.AreEqual(new EvaluatedHandleBinding("adj1", 0, 10_800), handle.First);
        Assert.AreEqual(new EvaluatedHandleBinding("adj2", 2700, 21_600), handle.Second);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-144")]
    public void Handle_OfAFraction_CountsInThousandths()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(
            run,
            EnhancedGeometryRun.Path("M $0 0 L 21600 0 Z N", "draw:modifiers=\"5400.5\""),
            "<draw:handle draw:handle-position=\"$0 top\" draw:handle-range-x-minimum=\"0\" draw:handle-range-x-maximum=\"10800\"/>");
        EvaluatedHandle handle = EnhancedGeometryRun.Evaluate(shape).Handles.Single();
        Assert.AreEqual(5400.5 / 21600 * OdfReadRun.Cm(4), handle.X, 1);
        Assert.AreEqual(new EvaluatedHandleBinding("adj1", 0, 10_800_000), handle.First);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-144")]
    public void PolarHandle_StandsAtItsRadiusAndAngle()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(
            run,
            EnhancedGeometryRun.Path(Box, "draw:modifiers=\"5400 30\""),
            "<draw:handle draw:handle-position=\"$0 $1\" draw:handle-polar=\"10800 10800\" draw:handle-radius-range-minimum=\"0\" draw:handle-radius-range-maximum=\"10800\"/>",
            "svg:width=\"2cm\" svg:height=\"2cm\"");
        EvaluatedHandle handle = EnhancedGeometryRun.Evaluate(shape).Handles.Single();
        Assert.AreEqual(HandleKind.Polar, handle.Kind);
        Assert.AreEqual(OdfReadRun.Cm(1 + (0.5 * Math.Cos(Math.PI / 6))), handle.X, 2);
        Assert.AreEqual(OdfReadRun.Cm(1.25), handle.Y, 2);
        Assert.AreEqual("adj1", handle.First.Guide);
        Assert.AreEqual("adj2", handle.Second.Guide);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-144")]
    public void Handle_WithoutAModifier_IsLeftOut()
    {
        using var run = new OdfReadRun();
        Assert.IsEmpty(EnhancedGeometryRun.Evaluate(Read(run, EnhancedGeometryRun.Path(Box), "<draw:handle draw:handle-position=\"100 100\"/><draw:handle/>")).Handles);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-145")]
    public void TextArea_FollowsTheFormulas()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, EnhancedGeometryRun.Path(Box, "draw:modifiers=\"5400\" draw:text-areas=\"$0 2160 ?r x 0 0 1 1\""), EnhancedGeometryRun.Equation("r", "right-$0"));
        Assert.IsNull(((CustomGeometry)shape.Geometry!).TextRect, "a broken list is none");

        using var second = new OdfReadRun();
        AutoShape good = Read(second, EnhancedGeometryRun.Path(Box, "draw:modifiers=\"5400\" draw:text-areas=\"$0 2160 ?r bottom 0 0 1 1\""), EnhancedGeometryRun.Equation("r", "right-$0"));
        EvaluatedRect text = EnhancedGeometryRun.Evaluate(good).TextRect;
        Assert.AreEqual(OdfReadRun.Cm(1), text.Left, 1);
        Assert.AreEqual(OdfReadRun.Cm(0.2), text.Top, 1);
        Assert.AreEqual(OdfReadRun.Cm(3), text.Right, 1);
        Assert.AreEqual(OdfReadRun.Cm(2), text.Bottom, 1);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-147")]
    public void GluePoints_FollowTheEdges()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, EnhancedGeometryRun.Path(Box, "draw:glue-points=\"10800 0 21600 5400\" draw:glue-point-leaving-directions=\"up\""));
        IReadOnlyList<EvaluatedConnectionSite> sites = EnhancedGeometryRun.Evaluate(shape).ConnectionSites;
        Assert.HasCount(6, sites);
        Assert.AreEqual(OdfReadRun.Cm(2), sites[4].X, 1);
        Assert.AreEqual(1.5 * Math.PI, sites[4].Direction, 1e-6);
        Assert.AreEqual(OdfReadRun.Cm(4), sites[5].X, 1);
        Assert.AreEqual(OdfReadRun.Cm(0.5), sites[5].Y, 1);
        Assert.AreEqual(0, sites[5].Direction, 1e-6);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-145")]
    [DataRow("draw:mirror-horizontal=\"true\"", true, false)]
    [DataRow("draw:mirror-vertical=\"true\"", false, true)]
    [DataRow("draw:mirror-horizontal=\"true\" draw:mirror-vertical=\"true\"", true, true)]
    [DataRow("draw:mirror-horizontal=\"false\"", false, false)]
    public void Mirrors_AreFlips(string attributes, bool horizontal, bool vertical)
    {
        using var run = new OdfReadRun();
        DeclaredTransform transform = Read(run, EnhancedGeometryRun.Path(Box, attributes)).DeclaredTransform!;
        Assert.AreEqual(horizontal, transform.FlipHorizontal ?? false);
        Assert.AreEqual(vertical, transform.FlipVertical ?? false);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-145")]
    public void TextRotation_CountsCounterclockwise()
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(run, EnhancedGeometryRun.Path(Box, "draw:text-rotate-angle=\"30\""), text: "<text:p>A</text:p>");
        Assert.AreEqual(-30, shape.TextBody!.Properties.Rotation!.Value.Degrees, 1e-6);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-148")]
    // A corner of 5,400 units: a quarter of the shorter side, whatever the longer one is.
    [DataRow(6.0, 2.0, 0.5 / 6, 0.25, DisplayName = "wide")]
    [DataRow(2.0, 4.0, 0.25, 0.5 / 4, DisplayName = "high")]
    [DataRow(2.0, 2.0, 0.25, 0.25, DisplayName = "square: nothing to stretch")]
    public void StretchPoints_KeepTheCorners(double width, double height, double cornerX, double cornerY)
    {
        using var run = new OdfReadRun();
        AutoShape shape = Read(
            run,
            EnhancedGeometryRun.Path("M 0 $0 L $0 0 ?f0 0 21600 $0 21600 21600 0 21600 Z N", "draw:modifiers=\"5400\" draw:path-stretchpoint-x=\"10800\" draw:path-stretchpoint-y=\"10800\""),
            EnhancedGeometryRun.Equation("f0", "right-$0"),
            "svg:width=\"" + EnhancedGeometryRun.Number(width) + "cm\" svg:height=\"" + EnhancedGeometryRun.Number(height) + "cm\"");
        EnhancedGeometryRun.AreSame(
            [(0, cornerY), (cornerX, 0), (1 - cornerX, 0), (1, cornerY), (1, 1), (0, 1), (0, cornerY)],
            EnhancedGeometryRun.Flatten(shape),
            1e-5);
        Assert.AreEqual(width == height ? 0 : 1, run.Count("PS2339"));
        Assert.HasCount(width == height ? 1 : 0, ((CustomGeometry)shape.Geometry!).AdjustValues);
    }
}
