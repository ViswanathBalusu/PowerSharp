// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The layout boxes, styles, <c>m:argSz</c> and size scaling of the math layout (T19.12.04, FR-MTH-182). The expected styles are the
/// rows of the style table of chapter 19 §6.6.1 and the sizes are the percentages applied by hand (for example 12 pt at 70 percent is 8.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathStyleTests
{
    private const float Tolerance = 0.0001f;

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void ForZone_DisplayMathStartsInDisplayStyleAndInlineMathInTextStyle()
    {
        MathStyleLevel display = MathLayoutEngine.GetZoneStyle(true);
        MathStyleLevel text = MathLayoutEngine.GetZoneStyle(false);

        Assert.AreEqual(MathLayoutStyle.Display, display.Style);
        Assert.IsTrue(display.IsDisplay);
        Assert.AreEqual(0, display.ScriptLevel);
        Assert.IsFalse(display.IsCramped);
        Assert.AreEqual(MathLayoutStyle.Text, text.Style);
        Assert.IsFalse(text.IsDisplay);
        Assert.AreEqual(0, text.ScriptLevel);
        Assert.AreEqual(MathStyleLevel.Display, display);
        Assert.AreEqual(MathStyleLevel.Text, text);
        Assert.AreNotEqual(display, text);
        Assert.AreEqual(text, default(MathStyleLevel));
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void Style_ReportsTheFourStylesByLevel()
    {
        Assert.AreEqual(MathLayoutStyle.Script, MathStyleLevel.Script.Style);
        Assert.AreEqual(1, MathStyleLevel.Script.ScriptLevel);
        Assert.AreEqual(MathLayoutStyle.ScriptScript, MathStyleLevel.ScriptScript.Style);
        Assert.AreEqual(2, MathStyleLevel.ScriptScript.ScriptLevel);

        // A flag for display style is meaningless from level 1 up and is dropped.
        Assert.AreEqual(MathStyleLevel.Script, MathStyleLevel.Create(1, isDisplay: true));
        Assert.AreEqual(MathLayoutStyle.Display, MathStyleLevel.Create(-1, isDisplay: true).Style);
        Assert.AreEqual(MathLayoutStyle.Text, MathStyleLevel.Create(-2).Style);
        Assert.Throws<ArgumentOutOfRangeException>(() => MathStyleLevel.Create(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathStyleLevel.Create(-3));
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void FractionParts_AreOneStepSmallerAndTheDenominatorIsCramped()
    {
        // Display -> text -> script -> script-script, which stays.
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.FractionNumerator), MathLayoutStyle.Text, 0, false);
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.FractionDenominator), MathLayoutStyle.Text, 0, true);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.FractionNumerator), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.FractionDenominator), MathLayoutStyle.Script, 1, true);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.FractionNumerator), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.FractionDenominator), MathLayoutStyle.ScriptScript, 2, true);
        AssertStyle(MathStyleLevel.ScriptScript.GetChild(MathStyleRole.FractionNumerator), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.ScriptScript.GetChild(MathStyleRole.FractionDenominator), MathLayoutStyle.ScriptScript, 2, true);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void SkewedAndLinearFractionParts_FollowTheirRows()
    {
        // Linear parts keep the style; skewed parts are script style (the default of SkewedFractionStyle).
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.Same), MathLayoutStyle.Display, 0, false);
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.SkewedFractionPart), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.SkewedFractionPart), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.SkewedFractionPart), MathLayoutStyle.ScriptScript, 2, false);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void RadicalParts_BaseIsCrampedAndDegreeIsScriptScript()
    {
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.RadicalBase), MathLayoutStyle.Display, 0, true);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.RadicalBase), MathLayoutStyle.Script, 1, true);
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.RadicalDegree), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.Text.Cramped().GetChild(MathStyleRole.RadicalDegree), MathLayoutStyle.ScriptScript, 2, false);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void Scripts_AreOneScriptLevelDeeperAndSubscriptsAreCramped()
    {
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.Superscript), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.Subscript), MathLayoutStyle.Script, 1, true);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.Superscript), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.Subscript), MathLayoutStyle.Script, 1, true);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.Superscript), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.Subscript), MathLayoutStyle.ScriptScript, 2, true);
        AssertStyle(MathStyleLevel.ScriptScript.GetChild(MathStyleRole.Superscript), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.ScriptScript.GetChild(MathStyleRole.Subscript), MathLayoutStyle.ScriptScript, 2, true);

        // A superscript inside a cramped style stays cramped.
        AssertStyle(MathStyleLevel.Text.Cramped().GetChild(MathStyleRole.Superscript), MathLayoutStyle.Script, 1, true);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void AccentAndBarBases_KeepTheStyleCramped()
    {
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.AccentBase), MathLayoutStyle.Display, 0, true);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.AccentBase), MathLayoutStyle.Text, 0, true);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.AccentBase), MathLayoutStyle.Script, 1, true);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void TableCells_AreTextStyleInDisplayAndOtherwiseTheSame()
    {
        AssertStyle(MathStyleLevel.Display.GetChild(MathStyleRole.TableCell), MathLayoutStyle.Text, 0, false);
        AssertStyle(MathStyleLevel.Text.GetChild(MathStyleRole.TableCell), MathLayoutStyle.Text, 0, false);
        AssertStyle(MathStyleLevel.Script.GetChild(MathStyleRole.TableCell), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Display.Cramped().GetChild(MathStyleRole.TableCell), MathLayoutStyle.Text, 0, true);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void SameRole_KeepsEveryStyle()
    {
        foreach (MathStyleLevel style in new[] { MathStyleLevel.Display, MathStyleLevel.Text.Cramped(), MathStyleLevel.Script, MathStyleLevel.ScriptScript.Cramped() })
        {
            Assert.AreEqual(style, style.GetChild(MathStyleRole.Same));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => MathStyleLevel.Text.GetChild((MathStyleRole)99));
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void WithArgumentSize_ChangesTheScriptLevelByMinusTheSize()
    {
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(0), MathLayoutStyle.Text, 0, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(-1), MathLayoutStyle.Script, 1, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(-2), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(1), MathLayoutStyle.Text, -1, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(2), MathLayoutStyle.Text, -2, false);
        AssertStyle(MathStyleLevel.Script.WithArgumentSize(-1), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.Script.WithArgumentSize(1), MathLayoutStyle.Text, 0, false);
        AssertStyle(MathStyleLevel.Script.WithArgumentSize(2), MathLayoutStyle.Text, -1, false);
        AssertStyle(MathStyleLevel.ScriptScript.WithArgumentSize(2), MathLayoutStyle.Text, 0, false);
        AssertStyle(MathStyleLevel.Text.Cramped().WithArgumentSize(-1), MathLayoutStyle.Script, 1, true);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void WithArgumentSize_ClampsTheLevelAndTheSize()
    {
        AssertStyle(MathStyleLevel.Script.WithArgumentSize(-2), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.ScriptScript.WithArgumentSize(-1), MathLayoutStyle.ScriptScript, 2, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(1).WithArgumentSize(2), MathLayoutStyle.Text, -2, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(7), MathLayoutStyle.Text, -2, false);
        AssertStyle(MathStyleLevel.Text.WithArgumentSize(-7), MathLayoutStyle.ScriptScript, 2, false);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void WithArgumentSize_DisplayStyleSurvivesOnlyAtLevelZeroOrLess()
    {
        AssertStyle(MathStyleLevel.Display.WithArgumentSize(0), MathLayoutStyle.Display, 0, false);
        AssertStyle(MathStyleLevel.Display.WithArgumentSize(1), MathLayoutStyle.Display, -1, false);
        AssertStyle(MathStyleLevel.Display.WithArgumentSize(-1), MathLayoutStyle.Script, 1, false);

        // One step smaller from display at a larger size is text style at that size.
        AssertStyle(MathStyleLevel.Display.WithArgumentSize(1).GetChild(MathStyleRole.FractionNumerator), MathLayoutStyle.Text, -1, false);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void GetArgumentStyle_AppliesTheRoleThenTheDeclaredSize()
    {
        var fraction = new MathFraction();
        fraction.Denominator.ArgumentSize = -1;

        // A numerator without a size: display -> text.
        AssertStyle(MathLayoutEngine.GetArgumentStyle(MathStyleLevel.Display, MathStyleRole.FractionNumerator, fraction.Numerator), MathLayoutStyle.Text, 0, false);

        // A denominator of size -1: text (cramped) one level deeper is script.
        AssertStyle(MathLayoutEngine.GetArgumentStyle(MathStyleLevel.Display, MathStyleRole.FractionDenominator, fraction.Denominator), MathLayoutStyle.Script, 1, true);

        fraction.Numerator.ArgumentSize = 2;
        AssertStyle(MathLayoutEngine.GetArgumentStyle(MathStyleLevel.Text, MathStyleRole.FractionNumerator, fraction.Numerator), MathLayoutStyle.Text, -1, false);

        Assert.ThrowsExactly<ArgumentNullException>(() => MathLayoutEngine.GetArgumentStyle(MathStyleLevel.Text, MathStyleRole.Same, null!));
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void GetScale_AppliesThePercentagesOfTheFont()
    {
        // 70 and 50 percent: levels 1 and 2 scale down; negative levels scale by (100 / 70) to the |level|.
        Assert.AreEqual(1f, MathStyleLevel.Text.GetScale(70, 50), Tolerance);
        Assert.AreEqual(1f, MathStyleLevel.Display.GetScale(70, 50), Tolerance);
        Assert.AreEqual(0.7f, MathStyleLevel.Script.GetScale(70, 50), Tolerance);
        Assert.AreEqual(0.5f, MathStyleLevel.ScriptScript.GetScale(70, 50), Tolerance);
        Assert.AreEqual(1.4285714f, MathStyleLevel.Create(-1).GetScale(70, 50), Tolerance);
        Assert.AreEqual(2.0408163f, MathStyleLevel.Create(-2).GetScale(70, 50), Tolerance);

        Assert.AreEqual(0.8f, MathStyleLevel.Script.GetScale(80, 60), Tolerance);
        Assert.AreEqual(0.6f, MathStyleLevel.ScriptScript.GetScale(80, 60), Tolerance);
        Assert.AreEqual(1.25f, MathStyleLevel.Create(-1).GetScale(80, 60), Tolerance);
        Assert.AreEqual(1.5625f, MathStyleLevel.Create(-2).GetScale(80, 60), Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void GetScale_UnusableFontPercentagesReadAsTheDefaults()
    {
        foreach (float bad in new[] { 0f, -5f, float.NaN, float.PositiveInfinity })
        {
            Assert.AreEqual(0.7f, MathStyleLevel.Script.GetScale(bad, bad), Tolerance);
            Assert.AreEqual(0.5f, MathStyleLevel.ScriptScript.GetScale(bad, bad), Tolerance);
            Assert.AreEqual(1.4285714f, MathStyleLevel.Create(-1).GetScale(bad, bad), Tolerance);
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void GetFontSize_ScalesTheBaseSize()
    {
        Assert.AreEqual(12f, MathStyleLevel.Text.GetFontSize(12, 70, 50), Tolerance);
        Assert.AreEqual(8.4f, MathStyleLevel.Script.GetFontSize(12, 70, 50), Tolerance);
        Assert.AreEqual(6f, MathStyleLevel.ScriptScript.GetFontSize(12, 70, 50), Tolerance);
        Assert.AreEqual(17.142857f, MathStyleLevel.Create(-1).GetFontSize(12, 70, 50), Tolerance);
        Assert.AreEqual(24.489796f, MathStyleLevel.Create(-2).GetFontSize(12, 70, 50), Tolerance);
        Assert.AreEqual(0f, MathStyleLevel.Script.GetFontSize(0, 70, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathStyleLevel.Script.GetFontSize(-1, 70, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathStyleLevel.Script.GetFontSize(float.NaN, 70, 50));
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void Engine_GetFontSize_UsesTheMathFontOrTheDegradedPercentages()
    {
        MathFontData data = MathFontData.Create(Assert.ContainsSingle(FontFace.Load(MathTestFont.Create(MathTestFont.Table()), new FontLoadOptions())))!;

        // The test font says 80 and 60 percent.
        Assert.AreEqual(10f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.Display, data), Tolerance);
        Assert.AreEqual(8f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.Script, data), Tolerance);
        Assert.AreEqual(6f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.ScriptScript, data), Tolerance);
        Assert.AreEqual(12.5f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.Create(-1), data), Tolerance);

        // Without a math font the degraded constants (70 and 50) apply.
        Assert.AreEqual(7f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.Script, null), Tolerance);
        Assert.AreEqual(5f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.ScriptScript, null), Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void Engine_GetFontSize_TableWithoutConstantsUsesTheDegradedPercentages()
    {
        byte[] math = MathTestFont.Table();
        math[4] = 0x7F;                                    // the constants offset points beyond the table
        MathFontData data = MathFontData.Create(Assert.ContainsSingle(FontFace.Load(MathTestFont.Create(math), new FontLoadOptions())))!;

        Assert.IsFalse(data.HasConstants);
        Assert.AreEqual(7f, MathLayoutEngine.GetFontSize(10, MathStyleLevel.Script, data), Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void LayoutBox_HoldsItsMetricsAndPositionedChildren()
    {
        var inner = new MathLayoutBox(3, 7, 2, 0.5f);
        var outer = new MathLayoutBox(10, 8, 3, 1.25f, [new MathPositionedBox(2, -1.5f, inner), new MathPositionedBox(6, 0, MathLayoutBox.Empty)]);

        Assert.AreEqual(10f, outer.Width);
        Assert.AreEqual(8f, outer.Ascent);
        Assert.AreEqual(3f, outer.Descent);
        Assert.AreEqual(11f, outer.Height);
        Assert.AreEqual(1.25f, outer.ItalicCorrection);
        Assert.HasCount(2, outer.Children);
        Assert.AreEqual(2f, outer.Children[0].X);
        Assert.AreEqual(-1.5f, outer.Children[0].Y);
        Assert.AreSame(inner, outer.Children[0].Box);
        Assert.AreSame(MathLayoutBox.Empty, outer.Children[1].Box);
        Assert.IsEmpty(inner.Children);
        Assert.AreEqual(0f, MathLayoutBox.Empty.Width);
        Assert.AreEqual(0f, MathLayoutBox.Empty.Height);
    }

    [TestMethod]
    [Requirement("FR-MTH-182")]
    public void LayoutBox_CopiesItsChildrenAndRejectsBadMeasures()
    {
        var list = new List<MathPositionedBox> { new(1, 1, MathLayoutBox.Empty) };
        var box = new MathLayoutBox(1, 1, 1, 0, list);
        list.Add(new MathPositionedBox(2, 2, MathLayoutBox.Empty));

        Assert.HasCount(1, box.Children);

        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(-1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(float.NaN, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(1, float.PositiveInfinity, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(1, 0, float.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(1, 0, 0, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(1, 0, 0, 0, [new MathPositionedBox(float.NaN, 0, MathLayoutBox.Empty)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathLayoutBox(1, 0, 0, 0, [new MathPositionedBox(0, float.PositiveInfinity, MathLayoutBox.Empty)]));
        Assert.Throws<ArgumentException>(() => new MathLayoutBox(1, 0, 0, 0, [new MathPositionedBox(0, 0, null!)]));

        // A box above the baseline has a negative descent; that is a valid measure.
        var raised = new MathLayoutBox(2, 9, -4);
        Assert.AreEqual(5f, raised.Height);
    }

    private static void AssertStyle(MathStyleLevel actual, MathLayoutStyle style, int level, bool cramped)
    {
        Assert.AreEqual(style, actual.Style, actual.ToString());
        Assert.AreEqual(level, actual.ScriptLevel, actual.ToString());
        Assert.AreEqual(cramped, actual.IsCramped, actual.ToString());
        Assert.AreEqual(style == MathLayoutStyle.Display, actual.IsDisplay, actual.ToString());
    }
}
