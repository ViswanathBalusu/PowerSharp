// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.14.04: n-ary operators and limits by the DisplayOperatorMinHeight and Limit constants (MathML Core sections 3.2.4.3 and 3.4.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-185")]
public sealed class NaryLayoutTests
{
    // The summation sign: glyph 3 in text (3.6 wide, 5.2 high) and glyph 12 in display (5.4 wide, 7.6 up, 1.2 down).
    private const int Text = 3;
    private const int Display = 12;

    /// <summary>The operator is centered on the axis (2.5): its middle is at 3.2, so it goes down by 0.7.</summary>
    [TestMethod]
    public void DisplayLimits_StandUnderAndOver()
    {
        MathLayoutBox box = Kit().Layout(true, Sum(MathLimitLocation.UnderOver));

        AssertAt(0, 0.7f, Glyph(box, Display), "operator");
        AssertAt((5.4f - 3.04f) / 2, 0.7f + 1.2f + 1 + 4.16f, Flatten(box).Single(static item => item.Glyph == A && item.FontSize < 9), "lower limit");
        AssertAt((5.4f - 3.68f) / 2, 0.7f - 7.6f - 1.64f, Glyph(box, B), "upper limit");
        AssertAt(5.4f + Thin, 0, Flatten(box).Single(static item => item.Glyph == A && item.FontSize > 9), "body");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void InlineLimits_StandBesideTheTextOperator(bool isPowerPoint)
    {
        MathLayoutBox box = Kit(isPowerPoint ? null : MathLayoutCalibration.Standard).Layout(false, Sum(MathLimitLocation.UnderOver));

        Assert.AreEqual(-0.2f, Glyph(box, Text).Y, Tolerance);
        Drawn upper = Glyph(box, B);
        Assert.AreEqual(isPowerPoint ? 3.6f : (3.68f - 3.68f) / 2, upper.X, Tolerance);
    }

    /// <summary>PowerPoint refuses a display form that is less than 1.3 times as high as the text form (6.4 to 5.2).</summary>
    [TestMethod]
    [DataRow(true, Display)]
    [DataRow(false, 6)]
    public void DisplayOperator_IsTheFirstLargeEnoughForm(bool isPowerPoint, int expected)
    {
        MathLayoutTestKit kit = Kit(isPowerPoint ? null : MathLayoutCalibration.Standard);
        kit.Constants[MathConstant.DisplayOperatorMinHeight] = 600;

        Assert.Contains(item => item.Glyph == expected, Flatten(kit.Layout(true, Sum(MathLimitLocation.UnderOver))));
    }

    [TestMethod]
    public void HiddenLimits_AreLeftOut()
    {
        MathNary sum = Sum(MathLimitLocation.UnderOver);
        sum.HideSubscript = true;
        sum.HideSuperscript = true;

        List<Drawn> drawn = Flatten(Kit().Layout(true, sum));

        CollectionAssert.AreEqual(new[] { Display, A }, drawn.Select(static item => item.Glyph).ToArray());
    }

    /// <summary>The subscript of a slanted operator goes back by the italic correction, and no space follows the limits.</summary>
    [TestMethod]
    public void DisplayLimitsBeside_FollowTheSlant()
    {
        MathLayoutTestKit kit = Kit();
        kit.Italics[Display] = 80;

        MathLayoutBox box = kit.Layout(true, Sum(MathLimitLocation.SubSuperscript));

        Assert.AreEqual(5.4f - 0.8f, Flatten(box).Single(static item => item.Glyph == A && item.FontSize < 9).X, Tolerance);
        Assert.AreEqual(5.4f, Glyph(box, B).X, Tolerance);
        Assert.AreEqual(5.4f + 3.68f, Flatten(box).Single(static item => item.Glyph == A && item.FontSize > 9).X, Tolerance);
    }

    [TestMethod]
    [DataRow(false, 6)]
    [DataRow(true, Display)]
    public void Grow_StretchesToTheBody(bool grows, int expected)
    {
        MathNary sum = With(new MathNary { Operator = "\u2211", Grow = grows, HideSubscript = true, HideSuperscript = true }, (static n => n.Base, Fraction(Run("a"), Run("b"))));
        MathLayoutTestKit kit = Kit(MathLayoutCalibration.PowerPoint with { DisplayOperatorMinRatio = 0 });
        kit.Constants[MathConstant.DisplayOperatorMinHeight] = 600;

        Assert.Contains(item => item.Glyph == expected, Flatten(kit.Layout(true, sum)));
    }

    /// <summary>The upper limit is at least UpperLimitGapMin above the base, or UpperLimitBaselineRiseMin with its baseline.</summary>
    [TestMethod]
    public void LimitStructures_CenterTheLimit()
    {
        MathLayoutBox lower = Kit().Layout(true, With(new MathLowerLimit(), (static l => l.Base, Run("a")), (static l => l.Limit, Run("b"))));
        MathLayoutBox upper = Kit().Layout(true, With(new MathUpperLimit(), (static l => l.Base, Run("b")), (static l => l.Limit, Run("a"))));

        AssertAt((3.8f - 3.68f) / 2, 0.4f + 1 + 5.12f, Glyph(lower, B));
        AssertAt((4.6f - 3.04f) / 2, -(6.4f + 1.5f), Glyph(upper, A));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void AFunction_HasAThinSpaceUnlessADelimiterFollows()
    {
        MathDelimiter parenthesis = new() { Grow = false };
        parenthesis.Arguments[0].Add(Run("a"));
        MathLayoutTestKit kit = Kit();
        kit.Characters['('] = 1;
        kit.Characters[')'] = 1;

        MathLayoutBox plain = kit.Layout(true, With(new MathFunction(), (static f => f.Name, Run("b")), (static f => f.Base, Run("a"))));
        MathLayoutBox delimited = kit.Layout(true, With(new MathFunction(), (static f => f.Name, Run("b")), (static f => f.Base, parenthesis)));

        Assert.AreEqual(4.6f + Thin, Glyph(plain, A).X, Tolerance);
        Assert.AreEqual(4.6f, Glyph(delimited, 1).X, Tolerance);
    }

    private static MathNary Sum(MathLimitLocation location)
    {
        return With(
            new MathNary { Operator = "\u2211", LimitLocation = location },
            (static n => n.Subscript, Run("a")),
            (static n => n.Superscript, Run("b")),
            (static n => n.Base, Run("a")));
    }

    private static MathLayoutTestKit Kit(MathLayoutCalibration? calibration = null)
    {
        return new MathLayoutTestKit
        {
            Calibration = calibration ?? MathLayoutCalibration.PowerPoint,
            Characters = { [0x2211] = Text },
            Vertical = { [Text] = [(Text, 520), (6, 640), (Display, 880)] },
            Constants =
            {
                [MathConstant.AxisHeight] = 250,
                [MathConstant.DisplayOperatorMinHeight] = 700,
                [MathConstant.LowerLimitGapMin] = 100,
                [MathConstant.LowerLimitBaselineDropMin] = 200,
                [MathConstant.UpperLimitGapMin] = 100,
                [MathConstant.UpperLimitBaselineRiseMin] = 150,
            },
        };
    }
}
