// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.14.01: fractions with and without a bar, skewed and linear, by the FractionRule and Stack constants (MathML Core section 3.3.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-185")]
public sealed class FractionLayoutTests
{
    private static readonly Dictionary<MathConstant, int> s_constants = new()
    {
        [MathConstant.AxisHeight] = 250,
        [MathConstant.FractionRuleThickness] = 40,
        [MathConstant.FractionNumeratorShiftUp] = 400,
        [MathConstant.FractionNumeratorDisplayStyleShiftUp] = 600,
        [MathConstant.FractionDenominatorShiftDown] = 300,
        [MathConstant.FractionDenominatorDisplayStyleShiftDown] = 700,
        [MathConstant.FractionNumeratorGapMin] = 50,
        [MathConstant.FractionNumDisplayStyleGapMin] = 100,
        [MathConstant.FractionDenominatorGapMin] = 50,
        [MathConstant.FractionDenomDisplayStyleGapMin] = 100,
        [MathConstant.StackTopDisplayStyleShiftUp] = 300,
        [MathConstant.StackBottomDisplayStyleShiftDown] = 300,
        [MathConstant.StackDisplayStyleGapMin] = 200,
        [MathConstant.SkewedFractionHorizontalGap] = 100,
        [MathConstant.SkewedFractionVerticalGap] = 50,
    };

    [TestMethod]
    public void DisplayBar_UsesTheDisplayShiftsAtFullSize()
    {
        MathLayoutBox box = new MathLayoutTestKit { Constants = s_constants }.Layout(true, Fraction(Run("a"), Run("b")));

        AssertAt(0.4f, -6, Glyph(box, A), "numerator");
        AssertAt(0, 7, Glyph(box, B), "denominator");
        AssertRule(0, -2.7f, 4.6f, 0.4f, Rule(box));
        AssertExtent(4.6f, 6 + 5.2f, 7 + 0.8f, box);
        Assert.AreEqual(Size, Glyph(box, A).FontSize);
    }

    /// <summary>Without shifts the parts keep the gap to the bar: axis 2.5, half the bar 0.2, gap 1, and the descent or ascent of the part.</summary>
    [TestMethod]
    public void DisplayBar_KeepsTheMinimumGaps()
    {
        var constants = new Dictionary<MathConstant, int>(s_constants)
        {
            [MathConstant.FractionNumeratorDisplayStyleShiftUp] = 0,
            [MathConstant.FractionDenominatorDisplayStyleShiftDown] = 0,
        };

        MathLayoutBox box = new MathLayoutTestKit { Constants = constants }.Layout(true, Fraction(Run("a"), Run("b")));

        Assert.AreEqual(-(2.5f + 0.2f + 1 + 0.4f), Glyph(box, A).Y, Tolerance);
        Assert.AreEqual(0.2f + 1 + 6.4f - 2.5f, Glyph(box, B).Y, Tolerance);
    }

    [TestMethod]
    public void TextBar_HasScriptSizedParts()
    {
        MathLayoutBox box = new MathLayoutTestKit { Constants = s_constants }.Layout(false, Fraction(Run("a"), Run("b")));

        Assert.AreEqual(8, Glyph(box, A).FontSize, Tolerance);
        AssertAt((3.68f - 3.04f) / 2, -4, Glyph(box, A), "numerator");
        AssertAt(0, 0.2f + 0.5f + 5.12f - 2.5f, Glyph(box, B), "denominator");
    }

    /// <summary>PowerPoint keeps the size at every depth of a display equation; TeX and MathML Core go to script size in the second.</summary>
    [TestMethod]
    public void NestedFractions_KeepTheirSizeInPowerPointOnly()
    {
        MathFraction Nested()
        {
            return Fraction(Run("a"), Fraction(Run("b"), Run("b")));
        }

        MathLayoutBox powerPoint = new MathLayoutTestKit { Constants = s_constants }.Layout(true, Nested());
        MathLayoutBox standard = new MathLayoutTestKit { Constants = s_constants, Calibration = MathLayoutCalibration.Standard }.Layout(true, Nested());

        Assert.AreEqual(10, Glyph(powerPoint, B).FontSize, Tolerance);
        Assert.AreEqual(8, Glyph(standard, B).FontSize, Tolerance);
    }

    /// <summary>The bar over a lone fraction is 0.05 em wider on both sides and begins 0.1 em earlier.</summary>
    [TestMethod]
    public void BarOverANestedBar_ReachesBeyondIt()
    {
        MathLayoutBox box = new MathLayoutTestKit { Constants = s_constants }.Layout(true, Fraction(Run("a"), Fraction(Run("b"), Run("b"))));

        Drawn inner = Flatten(box).Where(static item => item.Glyph == -1).MinBy(static item => item.Width);
        Drawn outer = Flatten(box).Where(static item => item.Glyph == -1).MaxBy(static item => item.Width);
        Assert.AreEqual((0.5f, 4.6f), (inner.X, inner.Width));
        Assert.AreEqual(-1, outer.X, Tolerance);
        Assert.AreEqual(6.6f, outer.Width, Tolerance);
        Assert.AreEqual(5.6f, box.Width, Tolerance);
    }

    /// <summary>The gap is 3 - 0.4 + 3 - 6.4 = -0.8, so both parts move by half of the 2.8 that are missing.</summary>
    [TestMethod]
    public void NoBar_SplitsTheMissingGap()
    {
        MathLayoutBox box = new MathLayoutTestKit { Constants = s_constants }.Layout(true, Fraction(Run("a"), Run("b"), MathFractionKind.NoBar));

        AssertAt(0.4f, -4.4f, Glyph(box, A));
        AssertAt(0, 4.4f, Glyph(box, B));
        Assert.HasCount(2, Flatten(box));
    }

    /// <summary>The parts are 13.3 high together, so the slash is its largest form (glyph 12, 8.8 high), centered on them.</summary>
    [TestMethod]
    public void Skewed_CentersTheSlashInTheGap()
    {
        var kit = new MathLayoutTestKit { Constants = s_constants, Characters = { [0x2044] = 1 }, Vertical = { [1] = [(1, 440), (6, 640), (12, 880)] } };

        MathLayoutBox box = kit.Layout(true, Fraction(Run("a"), Run("b"), MathFractionKind.Skewed));

        AssertAt(0, -(2.5f + 0.25f + 0.4f), Glyph(box, A));
        AssertAt(3.8f + 1, 0.25f + 6.4f - 2.5f, Glyph(box, B));
        AssertAt(3.8f + ((1 - 5.4f) / 2), 1.5f, Glyph(box, 12));
    }

    [TestMethod]
    public void Linear_PutsTheSlashBetweenThePartsOnTheAxis()
    {
        var kit = new MathLayoutTestKit { Constants = s_constants, Characters = { [0x2044] = 1 } };

        MathLayoutBox box = kit.Layout(true, Fraction(Run("a"), Run("b"), MathFractionKind.Linear));

        AssertAt(0, 0, Glyph(box, A));
        AssertAt(3.8f, -0.4f, Glyph(box, 1));
        AssertAt(3.8f + 3.2f, 0, Glyph(box, B));
        Assert.AreEqual(3.8f + 3.2f + 4.6f, box.Width, Tolerance);
    }

    [TestMethod]
    [Requirement("RR-MTH-005")]
    public void EmptyParts_HaveNoBar()
    {
        MathLayoutBox box = new MathLayoutTestKit { Constants = s_constants }.Layout(true, new MathFraction());

        Assert.AreEqual(0, box.Width);
        Assert.IsEmpty(Flatten(box));
    }
}
