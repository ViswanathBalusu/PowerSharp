// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.14.02: radicals by the Radical constants (MathML Core section 3.3.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-185")]
public sealed class RadicalLayoutTests
{
    private const int Sign = 12;

    /// <summary>
    /// The radicand is 5.2 high and 0.4 deep, the gap 1.5, the bar 0.4: the sign covers 7.5 with its form of 8.8 (7.6 up and 1.2 down), and its top is
    /// the top of the bar.
    /// </summary>
    [TestMethod]
    public void Display_AlignsTheSignWithTheBar()
    {
        MathLayoutBox box = Kit(MathLayoutCalibration.Standard).Layout(true, Radical());

        AssertAt(0, 7.6f - 7.1f, Glyph(box, Sign), "sign");
        AssertAt(5.4f, 0, Glyph(box, A), "radicand");
        AssertRule(5.4f, -7.1f, 3.8f, 0.4f, Rule(box));
        AssertExtent(5.4f + 3.8f, 7.1f + 0.3f, 1.7f, box);
    }

    [TestMethod]
    public void Text_HasTheSmallerGap()
    {
        MathLayoutBox box = Kit(MathLayoutCalibration.Standard).Layout(false, Radical());

        AssertRule(5.4f, -(5.2f + 0.8f + 0.4f), 3.8f, 0.4f, Rule(box));
    }

    /// <summary>The sign is 2 higher than the radicand, the text gap and the bar, and PowerPoint puts half of that above the radicand.</summary>
    [TestMethod]
    public void PowerPoint_RaisesTheBarOfATallSign()
    {
        MathLayoutBox box = Kit(MathLayoutCalibration.PowerPoint).Layout(true, Radical());

        AssertRule(5.4f, -(5.2f + 0.8f + 0.4f + 1), 3.8f, 0.4f, Rule(box));
        Assert.AreEqual(7.6f - 7.4f, Glyph(box, Sign).Y, Tolerance);
    }

    /// <summary>The degree is at 60 percent; its bottom is 60 percent of the height of the sign above the bottom of the sign.</summary>
    [TestMethod]
    public void Degree_IsKernedAndRaised()
    {
        MathRadical radical = Radical();
        radical.Degree.Add(Run("b"));

        MathLayoutBox box = Kit(MathLayoutCalibration.Standard).Layout(true, radical);

        Drawn degree = Glyph(box, B);
        Assert.AreEqual(6, degree.FontSize, Tolerance);
        AssertAt(1, 1.7f - (0.6f * 8.8f) - 0.48f, degree);
        Assert.AreEqual(1 + 2.76f - 2, Glyph(box, Sign).X, Tolerance);
    }

    [TestMethod]
    public void HiddenDegree_TakesNoRoom()
    {
        MathRadical radical = Radical();
        radical.Degree.Add(Run("b"));
        radical.HideDegree = true;

        MathLayoutBox box = Kit(MathLayoutCalibration.Standard).Layout(true, radical);

        Assert.AreEqual(0, Glyph(box, Sign).X);
        Assert.DoesNotContain(static item => item.Glyph == B, Flatten(box));
    }

    private static MathRadical Radical()
    {
        return With(new MathRadical(), (static r => r.Base, Run("a")));
    }

    private static MathLayoutTestKit Kit(MathLayoutCalibration calibration)
    {
        return new MathLayoutTestKit
        {
            Calibration = calibration,
            Characters = { [0x221A] = 1 },
            Vertical = { [1] = [(1, 440), (6, 640), (Sign, 880)] },
            Constants =
            {
                [MathConstant.RadicalRuleThickness] = 40,
                [MathConstant.RadicalDisplayStyleVerticalGap] = 150,
                [MathConstant.RadicalVerticalGap] = 80,
                [MathConstant.RadicalExtraAscender] = 30,
                [MathConstant.RadicalKernBeforeDegree] = 100,
                [MathConstant.RadicalKernAfterDegree] = -200,
                [MathConstant.RadicalDegreeBottomRaisePercent] = 60,
            },
        };
    }
}
