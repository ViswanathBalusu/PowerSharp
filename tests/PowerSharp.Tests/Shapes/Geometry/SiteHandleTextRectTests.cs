// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Connection sites, adjust handles and the text rectangle of evaluated geometry (T09.03.07, FR-SHP-135 to FR-SHP-137,
/// IR-SHP-007): the sites of <c>rect</c>, <c>ellipse</c> and <c>rightArrow</c>, the handles of <c>roundRect</c>, <c>rightArrow</c>
/// and <c>pie</c> (XY and polar), and the text rectangles of <c>ellipse</c> and <c>flowChartDecision</c>, with values computed by
/// hand from <c>presetShapeDefinitions.xml</c>; the default and the normalization of the text rectangle; geometry without lists.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-135")]
[Requirement("FR-SHP-136")]
[Requirement("FR-SHP-137")]
[Requirement("IR-SHP-007")]
public sealed class SiteHandleTextRectTests
{
    private const double Tolerance = 1e-6;

    private static readonly Length s_inch = new(914_400);
    private static readonly Length s_wide = new(2_743_200);

    private static EvaluatedGeometry Evaluate(PresetShape preset, Length width, Length height)
    {
        return GeometryEvaluator.Evaluate(PresetGeometry.Create(preset), width, height);
    }

    private static void AreClose(double expected, double actual, string? what = null)
    {
        Assert.AreEqual(expected, actual, Tolerance, what);
    }

    private static void IsSite(EvaluatedConnectionSite site, double x, double y, double direction)
    {
        AreClose(x, site.X, "x");
        AreClose(y, site.Y, "y");
        AreClose(direction, site.Direction, "direction");
    }

    private static void IsRect(EvaluatedRect rect, double left, double top, double right, double bottom)
    {
        AreClose(left, rect.Left, "left");
        AreClose(top, rect.Top, "top");
        AreClose(right, rect.Right, "right");
        AreClose(bottom, rect.Bottom, "bottom");
    }

    private static void IsBinding(EvaluatedHandleBinding binding, string? guide, double? minimum, double? maximum)
    {
        Assert.AreEqual(guide, binding.Guide);
        Assert.AreEqual(minimum, binding.Minimum);
        Assert.AreEqual(maximum, binding.Maximum);
    }

    // ------------------------------------------------------------------ connection sites

    [TestMethod]
    public void Rectangle_HasTheFourSidesInListOrderWithOutwardDirections()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Rectangle, s_wide, s_inch);

        // cxnLst: top (3cd4), left (cd2), bottom (cd4), right (0). The angle is clockwise from +x, so 3cd4 points up.
        Assert.HasCount(4, g.ConnectionSites);
        IsSite(g.ConnectionSites[0], 1_371_600, 0, 1.5 * Math.PI);
        IsSite(g.ConnectionSites[1], 0, 457_200, Math.PI);
        IsSite(g.ConnectionSites[2], 1_371_600, 914_400, Math.PI / 2);
        IsSite(g.ConnectionSites[3], 2_743_200, 457_200, 0);
    }

    [TestMethod]
    public void Ellipse_HasEightSitesWithTheDiagonalOnesOnTheCurve()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Ellipse, s_wide, s_inch);

        // idx = wd2 * cos 45 degrees, idy = hd2 * sin 45 degrees; the corner sites are on the ellipse at the parameter 45 degrees.
        double idx = 1_371_600 * Math.Cos(Math.PI / 4);
        double idy = 457_200 * Math.Sin(Math.PI / 4);
        Assert.HasCount(8, g.ConnectionSites);
        IsSite(g.ConnectionSites[0], 1_371_600, 0, 1.5 * Math.PI);
        IsSite(g.ConnectionSites[1], 1_371_600 - idx, 457_200 - idy, 1.5 * Math.PI);
        IsSite(g.ConnectionSites[2], 0, 457_200, Math.PI);
        IsSite(g.ConnectionSites[3], 1_371_600 - idx, 457_200 + idy, Math.PI / 2);
        IsSite(g.ConnectionSites[4], 1_371_600, 914_400, Math.PI / 2);
        IsSite(g.ConnectionSites[5], 1_371_600 + idx, 457_200 + idy, Math.PI / 2);
        IsSite(g.ConnectionSites[6], 2_743_200, 457_200, 0);
        IsSite(g.ConnectionSites[7], 1_371_600 + idx, 457_200 - idy, 1.5 * Math.PI);
    }

    [TestMethod]
    public void RightArrow_SitesFollowTheAdjustValues()
    {
        // adj1 = adj2 = 50000 at 2743200 x 914400: ss = 914400, dx1 = ss * a2 / 100000 = 457200, x1 = r - dx1 = 2286000.
        EvaluatedGeometry g = Evaluate(PresetShape.RightArrow, s_wide, s_inch);

        Assert.HasCount(4, g.ConnectionSites);
        IsSite(g.ConnectionSites[0], 2_286_000, 0, 1.5 * Math.PI);
        IsSite(g.ConnectionSites[1], 0, 457_200, Math.PI);
        IsSite(g.ConnectionSites[2], 2_286_000, 914_400, Math.PI / 2);
        IsSite(g.ConnectionSites[3], 2_743_200, 457_200, 0);

        // adj2 = 20000: dx1 = 182880, x1 = 2560320.
        EvaluatedGeometry thin = GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.RightArrow).WithAdjustment("adj2", 20_000), s_wide, s_inch);
        IsSite(thin.ConnectionSites[0], 2_560_320, 0, 1.5 * Math.PI);
        IsSite(thin.ConnectionSites[2], 2_560_320, 914_400, Math.PI / 2);
    }

    [TestMethod]
    public void Sites_AreInListOrderSoThePositionIsTheSiteIndex()
    {
        // pie lists right, bottom, left, top: the reverse of rect's order of top, left, bottom, right in directions.
        EvaluatedGeometry g = Evaluate(PresetShape.Pie, s_inch, s_inch);

        Assert.AreEqual(0.0, g.ConnectionSites[0].Direction);
        Assert.AreEqual(Math.PI / 2, g.ConnectionSites[1].Direction, Tolerance);
        Assert.AreEqual(Math.PI, g.ConnectionSites[2].Direction, Tolerance);
        Assert.AreEqual(1.5 * Math.PI, g.ConnectionSites[3].Direction, Tolerance);
        IsSite(g.ConnectionSites[0], 914_400, 457_200, 0);
    }

    [TestMethod]
    public void Sites_AreTheSameInstanceOnEveryRead()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Ellipse, s_inch, s_inch);

        IReadOnlyList<EvaluatedConnectionSite> sites = g.ConnectionSites;
        IReadOnlyList<EvaluatedHandle> handles = g.Handles;

        Assert.AreSame(sites, g.ConnectionSites);
        Assert.AreSame(handles, g.Handles);
    }

    [TestMethod]
    public void ShapeWithoutSites_HasNone()
    {
        // Custom geometry without the lists behaves as having none (FR-SHP-167).
        var body = GeometryBody.Create([], [], null, []);
        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(GuideProgram.Compile([], []), body, 100, 100, null, default);

        Assert.IsEmpty(g.ConnectionSites);
        Assert.IsEmpty(g.Handles);
        Assert.IsEmpty(Evaluate(PresetShape.Rectangle, s_inch, s_inch).Handles);
    }

    [TestMethod]
    public void UpArrow_WhichTheAttachmentDoesNotDefine_HasTheMirrorImageOfDownArrowLists()
    {
        // Team-authored definition (tools/GeometryGen): dy2 = ss * a2 / 100000 = y2 = 457200, x1 = hc - w * a1 / 200000 = 228600.
        EvaluatedGeometry g = Evaluate(PresetShape.UpArrow, s_inch, s_inch);

        IsSite(g.ConnectionSites[0], 457_200, 0, 1.5 * Math.PI);
        IsSite(g.ConnectionSites[1], 0, 457_200, Math.PI);
        IsSite(g.ConnectionSites[2], 457_200, 914_400, Math.PI / 2);
        IsSite(g.ConnectionSites[3], 914_400, 457_200, 0);
        Assert.HasCount(2, g.Handles);
        AreClose(228_600, g.Handles[0].X);
        AreClose(914_400, g.Handles[0].Y);
        IsBinding(g.Handles[0].First, "adj1", 0, 100_000);
        AreClose(0, g.Handles[1].X);
        AreClose(457_200, g.Handles[1].Y);
        IsBinding(g.Handles[1].Second, "adj2", 0, 100_000);
        IsRect(g.TextRect, 228_600, 228_600, 685_800, 914_400);
    }

    [TestMethod]
    public void UnknownPreset_EvaluatesAsRectangle()
    {
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.Unknown), s_wide, s_inch);

        Assert.HasCount(4, g.ConnectionSites);
        IsRect(g.TextRect, 0, 0, 2_743_200, 914_400);
    }

    // ------------------------------------------------------------------ handles

    [TestMethod]
    public void RoundRectangle_HandleIsBoundToAdjWithItsLimits()
    {
        // x1 = ss * a / 100000 with a = 16667: the handle is at (x1, t), limited to 0 .. 50000.
        EvaluatedGeometry g = Evaluate(PresetShape.RoundRectangle, s_wide, s_inch);

        EvaluatedHandle handle = Assert.ContainsSingle(g.Handles);
        Assert.AreEqual(HandleKind.XY, handle.Kind);
        AreClose(914_400.0 * 16_667 / 100_000, handle.X);
        AreClose(0, handle.Y);
        IsBinding(handle.First, "adj", 0, 50_000);
        IsBinding(handle.Second, null, null, null);
    }

    [TestMethod]
    public void RoundRectangle_HandleFollowsTheAdjustValueButNotItsLimit()
    {
        // The pin guide limits the geometry to 50000; the handle position uses the pinned value, the limits stay those of the handle.
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 80_000);
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, s_wide, s_inch);

        EvaluatedHandle handle = g.Handles[0];
        AreClose(457_200, handle.X);
        IsBinding(handle.First, "adj", 0, 50_000);
        Assert.AreEqual(80_000.0, g.GetGuide("adj"));
    }

    [TestMethod]
    public void RightArrow_HandlesHaveLimitsThatDependOnTheShapeSize()
    {
        // adj1 moves y, limited to 0 .. 100000; adj2 moves x, limited to 0 .. maxAdj2 = 100000 * w / ss = 300000 here.
        EvaluatedGeometry g = Evaluate(PresetShape.RightArrow, s_wide, s_inch);

        Assert.HasCount(2, g.Handles);
        EvaluatedHandle height = g.Handles[0];
        Assert.AreEqual(HandleKind.XY, height.Kind);
        AreClose(0, height.X);
        AreClose(228_600, height.Y);
        IsBinding(height.First, null, null, null);
        IsBinding(height.Second, "adj1", 0, 100_000);
        EvaluatedHandle head = g.Handles[1];
        AreClose(2_286_000, head.X);
        AreClose(0, head.Y);
        IsBinding(head.First, "adj2", 0, 300_000);
        IsBinding(head.Second, null, null, null);

        EvaluatedGeometry square = Evaluate(PresetShape.RightArrow, s_inch, s_inch);
        Assert.AreEqual(100_000.0, square.Handles[1].First.Maximum);
    }

    [TestMethod]
    public void Pie_HasPolarHandlesBoundToAnglesWithAngleLimits()
    {
        // stAng = adj1 = 0, enAng = adj2 = 16200000 (270 degrees): the handles are on the ellipse at the two angles.
        EvaluatedGeometry g = Evaluate(PresetShape.Pie, s_inch, s_inch);

        Assert.HasCount(2, g.Handles);
        EvaluatedHandle start = g.Handles[0];
        Assert.AreEqual(HandleKind.Polar, start.Kind);
        AreClose(914_400, start.X);
        AreClose(457_200, start.Y);
        IsBinding(start.First, null, null, null);
        IsBinding(start.Second, "adj1", 0, 21_599_999);
        EvaluatedHandle end = g.Handles[1];
        Assert.AreEqual(HandleKind.Polar, end.Kind);
        Assert.AreEqual(457_200, end.X, 1e-3);
        Assert.AreEqual(0, end.Y, 1e-3);
        IsBinding(end.Second, "adj2", 0, 21_599_999);
    }

    [TestMethod]
    public void Handles_FollowTheDeclaredAdjustValues()
    {
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.Pie).WithAdjustment("adj1", 5_400_000);
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, s_inch, s_inch);

        // 90 degrees clockwise from +x is straight down.
        Assert.AreEqual(457_200, g.Handles[0].X, 1e-3);
        Assert.AreEqual(914_400, g.Handles[0].Y, 1e-3);
    }

    [TestMethod]
    public void HandleIndex_OfTheAdjustmentInfoIsAPositionInHandles()
    {
        var geometry = PresetGeometry.Create(PresetShape.RightArrow);
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, s_wide, s_inch);

        foreach (AdjustmentInfo info in geometry.DescribeAdjustments(s_wide, s_inch))
        {
            Assert.IsNotNull(info.HandleIndex);
            EvaluatedHandle handle = g.Handles[info.HandleIndex.Value];
            EvaluatedHandleBinding binding = handle.First.Guide == info.Name ? handle.First : handle.Second;
            Assert.AreEqual(info.Name, binding.Guide);
            Assert.AreEqual((double?)info.Minimum, binding.Minimum);
            Assert.AreEqual((double?)info.Maximum, binding.Maximum);
        }
    }

    // ------------------------------------------------------------------ text rectangle

    [TestMethod]
    public void Rectangle_TextRectangleIsTheWholeShape()
    {
        IsRect(Evaluate(PresetShape.Rectangle, s_wide, s_inch).TextRect, 0, 0, 2_743_200, 914_400);
    }

    [TestMethod]
    public void Ellipse_TextRectangleIsTheInscribedRectangle()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Ellipse, s_wide, s_inch);

        double idx = 1_371_600 * Math.Cos(Math.PI / 4);
        double idy = 457_200 * Math.Sin(Math.PI / 4);
        IsRect(g.TextRect, 1_371_600 - idx, 457_200 - idy, 1_371_600 + idx, 457_200 + idy);
    }

    [TestMethod]
    public void FlowChartDecision_TextRectangleIsTheCentralHalf()
    {
        // l = wd4, t = hd4, r = w * 3 / 4, b = h * 3 / 4.
        EvaluatedGeometry g = Evaluate(PresetShape.FlowChartDecision, s_wide, s_inch);

        IsRect(g.TextRect, 685_800, 228_600, 2_057_400, 685_800);
    }

    [TestMethod]
    public void RoundRectangle_TextRectangleFollowsTheCornerRadius()
    {
        // il = x1 * 29289 / 100000 with x1 = ss * a / 100000.
        PresetGeometry geometry = PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", 50_000);
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, s_wide, s_inch);

        double il = 457_200.0 * 29_289 / 100_000;
        IsRect(g.TextRect, il, il, 2_743_200 - il, 914_400 - il);
    }

    [TestMethod]
    public void TextRectangle_IsFullSizeForZeroWidthToo()
    {
        EvaluatedGeometry g = GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.Rectangle), Length.Zero, s_inch);

        IsRect(g.TextRect, 0, 0, 0, 914_400);
        IsSite(g.ConnectionSites[3], 0, 457_200, 0);
    }

    [TestMethod]
    public void TextRectangle_WithoutARectangleIsTheFullShape()
    {
        var body = GeometryBody.Create([], [], null, []);

        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(GuideProgram.Compile([], []), body, 300, 200, null, default);

        IsRect(g.TextRect, 0, 0, 300, 200);
        Assert.IsEmpty(g.ConnectionSites);
        Assert.IsEmpty(g.Handles);
    }

    [TestMethod]
    public void TextRectangle_WithReversedSidesIsNormalized()
    {
        GeometryGuide[] guides = [new("left", GuideFormula.Parse("val 100")), new("bottom", GuideFormula.Parse("val 5"))];
        var program = GuideProgram.Compile([], guides);
        GuideOperand Named(string name)
        {
            Assert.IsTrue(program.TryGetSlot(name, out int slot));
            return GuideOperand.At(slot);
        }

        // l = 100, t = 50, r = 10, b = 5: both pairs are reversed.
        var body = GeometryBody.Create([], [], [Named("left"), GuideOperand.Of(50), GuideOperand.Of(10), Named("bottom")], []);

        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(program, body, 300, 200, null, default);

        Assert.AreEqual(new EvaluatedRect(10, 5, 100, 50), g.TextRect);
    }

    [TestMethod]
    public void PieTextRectangle_UsesTheSidesTheDefinitionNamesAndIsNormalized()
    {
        // The definition of pie has rect l="il" t="ir" r="it" b="ib": at 2743200 x 914400 left (il) is right of right (it) and top (ir)
        // is below bottom (ib), so the evaluation swaps them (FR-SHP-136).
        EvaluatedGeometry g = Evaluate(PresetShape.Pie, s_wide, s_inch);

        Assert.IsTrue(g.TextRect.Left <= g.TextRect.Right);
        Assert.IsTrue(g.TextRect.Top <= g.TextRect.Bottom);
        double idx = 1_371_600 * Math.Cos(Math.PI / 4);
        double idy = 457_200 * Math.Sin(Math.PI / 4);
        IsRect(g.TextRect, 457_200 - idy, 457_200 + idy, 1_371_600 - idx, 1_371_600 + idx);
    }

    // ------------------------------------------------------------------ immutability and limits

    [TestMethod]
    public void Lists_CannotBeChangedThroughTheInterface()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.RightArrow, s_inch, s_inch);

        Assert.IsFalse(g.ConnectionSites is IList<EvaluatedConnectionSite> { IsReadOnly: false });
        Assert.IsFalse(g.Handles is IList<EvaluatedHandle> { IsReadOnly: false });
    }

    [TestMethod]
    public void GuideLimitExceeded_GivesNoSitesAndNoHandlesAndTheFullShape()
    {
        GeometryGuide[] guides = [new("a", GuideFormula.Parse("val 1")), new("b", GuideFormula.Parse("val 2"))];
        var program = GuideProgram.Compile([], guides);
        var body = GeometryBody.Create([], [new CompiledSite(GuideOperand.Of(0), GuideOperand.Of(1), GuideOperand.Of(2))], [GuideOperand.Of(1), GuideOperand.Of(1), GuideOperand.Of(2), GuideOperand.Of(2)], []);
        var context = new GeometryEvaluationContext(null, limits: new ResourceLimits { MaxGeometryGuides = 1 });

        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(program, body, 100, 50, null, context);

        Assert.IsEmpty(g.ConnectionSites);
        Assert.IsEmpty(g.Handles);
        IsRect(g.TextRect, 0, 0, 100, 50);
    }

    [TestMethod]
    public void Directions_AreWithinOneTurn()
    {
        var body = GeometryBody.Create(
            [],
            [
                new CompiledSite(GuideOperand.Of(-5_400_000), GuideOperand.Of(0), GuideOperand.Of(0)),
                new CompiledSite(GuideOperand.Of(21_600_000), GuideOperand.Of(0), GuideOperand.Of(0)),
                new CompiledSite(GuideOperand.Of(27_000_000), GuideOperand.Of(0), GuideOperand.Of(0)),
                new CompiledSite(GuideOperand.Of(-1), GuideOperand.Of(0), GuideOperand.Of(0)),
            ],
            null,
            []);

        EvaluatedGeometry g = GeometryEvaluator.EvaluateDefinition(GuideProgram.Compile([], []), body, 1, 1, null, default);

        AreClose(1.5 * Math.PI, g.ConnectionSites[0].Direction);
        Assert.AreEqual(0.0, g.ConnectionSites[1].Direction);
        AreClose(Math.PI / 2, g.ConnectionSites[2].Direction);
        Assert.IsLessThan(2 * Math.PI, g.ConnectionSites[3].Direction);
        Assert.IsGreaterThan(2 * Math.PI - 1e-6, g.ConnectionSites[3].Direction);
    }

    [TestMethod]
    public void Evaluation_IsRepeatableAndSafeToReadFromManyThreads()
    {
        EvaluatedGeometry g = Evaluate(PresetShape.Ellipse, s_wide, s_inch);
        EvaluatedGeometry again = Evaluate(PresetShape.Ellipse, s_wide, s_inch);

        Parallel.For(0, 64, _ =>
        {
            Assert.HasCount(8, g.ConnectionSites);
            Assert.IsEmpty(g.Handles);
            Assert.AreEqual(again.TextRect, g.TextRect);
        });
        CollectionAssert.AreEqual(again.ConnectionSites.ToArray(), g.ConnectionSites.ToArray());
    }
}
