// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The degraded math layout (T19.12.03, FR-MTH-181, RR-MTH-009): the constants of chapter 19 section 6.7 row by row, derived from the text
/// font; large operators scaled to the display height; stretchy delimiters, radicals, braces and arrows synthesized as paths (compared as
/// text); and PS1906 once per render. The equation layout that renders whole equations (T19.13 onward) does not exist yet, so these tests
/// go through the pieces that the layout engine calls: <see cref="DegradedMathConstants"/>, <see cref="SynthesizedMathGlyphs"/> and
/// <see cref="DegradedMathGlyphSource"/> with the font that <see cref="MathFontSelector"/> chooses. The text font is built by the test
/// (<see cref="TextFont"/>), so that its metrics and glyphs are known numbers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DegradedMathTests
{
    // The geometry used by the path snapshots: 10 pt font, rule thickness 0.4 pt (0.04 em), axis at 2.5 pt (0.25 em), stretched to 12 pt.
    private const float FontSize = 10;
    private const float Theta = 0.4f;
    private const float Axis = 2.5f;
    private const float Size = 12;

    // The vertical delimiters, the radical signs and arrows that stretch in height; the others stretch in width.
    private static readonly int[] s_vertical =
    [
        0x28, 0x29, 0x5B, 0x5D, 0x7B, 0x7D, 0x7C, 0x2223, 0x2016, 0x2225, 0x2308, 0x2309, 0x230A, 0x230B, 0x27E8, 0x27E9, 0x2329, 0x232A,
        0x221A, 0x221B, 0x221C, 0x2191, 0x2193, 0x2195, 0x21D1, 0x21D3, 0x21D5,
    ];

    private static readonly int[] s_horizontal =
    [
        0x2190, 0x2192, 0x2194, 0x21D0, 0x21D2, 0x21D4, 0x27F5, 0x27F6, 0x27F7, 0x27F8, 0x27F9, 0x27FA, 0x23B4, 0x23B5, 0x23DC, 0x23DD, 0x23DE, 0x23DF,
    ];

    // The constants of the table of section 6.7 and of the rules that stand in for the rows it does not list, in em (percentages in percent),
    // with θ the rule thickness, x the x-height and cap the cap height. Written out here so that the test does not compare the code with itself.
    private static Dictionary<MathConstant, double> Expected(double theta, double x, double cap)
    {
        return new Dictionary<MathConstant, double>
        {
            [MathConstant.ScriptPercentScaleDown] = 70,
            [MathConstant.ScriptScriptPercentScaleDown] = 50,
            [MathConstant.DelimitedSubFormulaMinHeight] = 1.01,
            [MathConstant.DisplayOperatorMinHeight] = 1.4,
            [MathConstant.MathLeading] = 0.1,
            [MathConstant.AxisHeight] = 0.25,
            [MathConstant.AccentBaseHeight] = x,
            [MathConstant.FlattenedAccentBaseHeight] = cap,
            [MathConstant.SubscriptShiftDown] = 0.15,
            [MathConstant.SubscriptTopMax] = 0.8 * x,
            [MathConstant.SubscriptBaselineDropMin] = 0.05,
            [MathConstant.SuperscriptShiftUp] = 0.413,
            [MathConstant.SuperscriptShiftUpCramped] = 0.289,
            [MathConstant.SuperscriptBottomMin] = x / 4,
            [MathConstant.SuperscriptBaselineDropMax] = 0.386,
            [MathConstant.SubSuperscriptGapMin] = 4 * theta,
            [MathConstant.SuperscriptBottomMaxWithSubscript] = 0.8 * x,
            [MathConstant.SpaceAfterScript] = 0.056,
            [MathConstant.UpperLimitGapMin] = 0.111,
            [MathConstant.UpperLimitBaselineRiseMin] = 0.2,
            [MathConstant.LowerLimitGapMin] = 0.167,
            [MathConstant.LowerLimitBaselineDropMin] = 0.6,
            [MathConstant.StackTopShiftUp] = 0.444,
            [MathConstant.StackTopDisplayStyleShiftUp] = 0.677,
            [MathConstant.StackBottomShiftDown] = 0.345,
            [MathConstant.StackBottomDisplayStyleShiftDown] = 0.686,
            [MathConstant.StackGapMin] = 3 * theta,
            [MathConstant.StackDisplayStyleGapMin] = 7 * theta,
            [MathConstant.StretchStackTopShiftUp] = 0.2,
            [MathConstant.StretchStackBottomShiftDown] = 0.6,
            [MathConstant.StretchStackGapAboveMin] = 0.111,
            [MathConstant.StretchStackGapBelowMin] = 0.167,
            [MathConstant.FractionNumeratorShiftUp] = 0.394,
            [MathConstant.FractionNumeratorDisplayStyleShiftUp] = 0.677,
            [MathConstant.FractionDenominatorShiftDown] = 0.345,
            [MathConstant.FractionDenominatorDisplayStyleShiftDown] = 0.686,
            [MathConstant.FractionNumeratorGapMin] = theta,
            [MathConstant.FractionNumDisplayStyleGapMin] = 3 * theta,
            [MathConstant.FractionRuleThickness] = theta,
            [MathConstant.FractionDenominatorGapMin] = theta,
            [MathConstant.FractionDenomDisplayStyleGapMin] = 3 * theta,
            [MathConstant.SkewedFractionHorizontalGap] = 0,
            [MathConstant.SkewedFractionVerticalGap] = theta,
            [MathConstant.OverbarVerticalGap] = 3 * theta,
            [MathConstant.OverbarRuleThickness] = theta,
            [MathConstant.OverbarExtraAscender] = theta,
            [MathConstant.UnderbarVerticalGap] = 3 * theta,
            [MathConstant.UnderbarRuleThickness] = theta,
            [MathConstant.UnderbarExtraDescender] = theta,
            [MathConstant.RadicalVerticalGap] = 1.25 * theta,
            [MathConstant.RadicalDisplayStyleVerticalGap] = theta + (x / 4),
            [MathConstant.RadicalRuleThickness] = theta,
            [MathConstant.RadicalExtraAscender] = theta,
            [MathConstant.RadicalKernBeforeDegree] = 5.0 / 18,
            [MathConstant.RadicalKernAfterDegree] = -10.0 / 18,
            [MathConstant.RadicalDegreeBottomRaisePercent] = 60,
        };
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_WithoutATextFont_AreTheRowsOfSection67WithTheTexRuleThickness()
    {
        // θ is 0.04 em and x is 0.431 em (the x-height of the TeX fonts), the cap height 0.683 em.
        Dictionary<MathConstant, double> expected = Expected(0.04, 0.431, 0.683);
        var constants = new DegradedMathConstants(null);

        AssertAllRows(constants, expected);
        Assert.AreEqual(0.04f, constants.RuleThickness, 1e-6f);
        Assert.AreEqual(0.431f, constants.XHeight, 1e-6f);
        Assert.AreEqual(0.04f, DegradedMathConstants.Default.RuleThickness, 1e-6f);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_ListEveryMathConstantOfTheFont()
    {
        // The test table has a row for every constant of the MATH table (56), so that a constant added to the enumeration is noticed.
        Assert.HasCount(56, Enum.GetValues<MathConstant>());
        Assert.HasCount(56, Expected(0.04, 0.5, 0.7));
        foreach (MathConstant constant in Enum.GetValues<MathConstant>())
        {
            Assert.IsTrue(Expected(0.04, 0.5, 0.7).ContainsKey(constant), constant.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_FromTheTextFont_UseItsUnderlineThicknessAndXHeight()
    {
        // Underline thickness 60, x-height 460 and cap height 680 units of a 1000-unit em.
        FontFace face = TextFont.Load(underlineThickness: 60, xHeight: 460, capHeight: 680);
        var constants = new DegradedMathConstants(face);

        Assert.AreEqual(0.06f, constants.RuleThickness, 1e-6f);
        Assert.AreEqual(0.46f, constants.XHeight, 1e-6f);
        Assert.AreEqual(0.68f, constants.CapHeight, 1e-6f);
        AssertAllRows(constants, Expected(0.06, 0.46, 0.68));

        // The rows that name θ and x follow the font: the fraction gap of display style is 3 θ, the radical gap θ + x / 4.
        Assert.AreEqual(0.18f, constants.GetEmValue(MathConstant.FractionNumDisplayStyleGapMin), 1e-6f);
        Assert.AreEqual(0.06f + 0.115f, constants.GetEmValue(MathConstant.RadicalDisplayStyleVerticalGap), 1e-6f);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_FontWithoutThicknessOrXHeight_UseTheDefaults()
    {
        // A font whose post and OS/2 tables give 0 has no underline thickness and no x-height.
        FontFace face = TextFont.Load(underlineThickness: 0, xHeight: 0, capHeight: 0);
        var constants = new DegradedMathConstants(face);

        AssertAllRows(constants, Expected(0.04, 0.431, 0.683));
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_FontWithoutPostAndOs2_UseTheMetricsThatTheFaceDerives()
    {
        // Chapter 12 section 6.1.3: without post a twentieth of the em, without OS/2 the glyph x or half the em, the glyph H or 0.7 em.
        FontFace face = TextFont.Load(underlineThickness: null, xHeight: null, capHeight: null);
        var constants = new DegradedMathConstants(face);

        Assert.AreEqual(face.Metrics.UnderlineThickness / (float)face.UnitsPerEm, constants.RuleThickness, 1e-6f);
        Assert.AreEqual(face.Metrics.XHeight / (float)face.UnitsPerEm, constants.XHeight, 1e-6f);
        Assert.AreEqual(face.Metrics.CapHeight / (float)face.UnitsPerEm, constants.CapHeight, 1e-6f);
        Assert.IsGreaterThan(0f, constants.RuleThickness);
        Assert.IsGreaterThan(0f, constants.XHeight);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_ThicknessBeyondATenthOfTheEm_IsClamped()
    {
        FontFace face = TextFont.Load(underlineThickness: 250, xHeight: 460, capHeight: 680);

        Assert.AreEqual(0.1f, new DegradedMathConstants(face).RuleThickness, 1e-6f);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void GetConstant_ScalesToTheFontSize_ButNotThePercentages()
    {
        var constants = new DegradedMathConstants(null);

        Assert.AreEqual(5f, constants.GetConstant(MathConstant.AxisHeight, 20), 1e-5f);
        Assert.AreEqual(28f, constants.GetConstant(MathConstant.DisplayOperatorMinHeight, 20), 1e-5f);
        Assert.AreEqual(0.8f, constants.GetConstant(MathConstant.RadicalRuleThickness, 20), 1e-5f);
        Assert.AreEqual(70f, constants.GetConstant(MathConstant.ScriptPercentScaleDown, 20));
        Assert.AreEqual(50f, constants.GetConstant(MathConstant.ScriptScriptPercentScaleDown, 20));
        Assert.AreEqual(60f, constants.GetConstant(MathConstant.RadicalDegreeBottomRaisePercent, 20));
        Assert.AreEqual(0f, constants.GetConstant(MathConstant.AxisHeight, 0));
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void GetConstant_ScriptScalesAgreeWithTheEngineSizesWithoutAMathFont()
    {
        var constants = new DegradedMathConstants(null);

        // The engine scales scripts by the defaults when it has no math font: 70 and 50 percent.
        Assert.AreEqual(constants.GetConstant(MathConstant.ScriptPercentScaleDown, 10) / 100 * 10, MathLayoutEngine.GetFontSize(10, MathStyleLevel.Script, null), 1e-5f);
        Assert.AreEqual(constants.GetConstant(MathConstant.ScriptScriptPercentScaleDown, 10) / 100 * 10, MathLayoutEngine.GetFontSize(10, MathStyleLevel.ScriptScript, null), 1e-5f);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Constants_InvalidArguments_Throw()
    {
        var constants = new DegradedMathConstants(null);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => constants.GetConstant(MathConstant.AxisHeight, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => constants.GetConstant(MathConstant.AxisHeight, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => constants.GetConstant(MathConstant.AxisHeight, float.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => constants.GetEmValue((MathConstant)999));
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void CreateLargeOperator_InDisplayStyle_IsScaledUniformlyToTheDisplayOperatorHeight()
    {
        var source = new DegradedMathGlyphSource(TextFont.Load(underlineThickness: 50, xHeight: 500, capHeight: 700));

        // The sum sign has ink from -200 to 900 (1100 units) at the 1000-unit em: at 10 pt the display height 1.4 em = 14 pt, a factor 14 / 1100.
        MathShape sum = source.CreateLargeOperator(0x2211, 10, isDisplayStyle: true)!;

        Assert.AreEqual(14f, sum.Height, 1e-3f);
        Assert.AreEqual(900 * 14f / 1100, sum.Ascent, 1e-3f);
        Assert.AreEqual(200 * 14f / 1100, sum.Descent, 1e-3f);
        Assert.AreEqual(900 * 14f / 1100, sum.Width, 1e-3f, "The advance scales with the glyph.");
        Assert.AreEqual(-sum.Ascent, sum.Path.Bounds.Top, 1e-3f, "The path is in points, y down.");
        Assert.AreEqual(sum.Descent, sum.Path.Bounds.Bottom, 1e-3f);
        Assert.AreEqual(50 * 14f / 1100, sum.Path.Bounds.Left, 1e-3f, "Uniform: the width scales with the same factor.");
        Assert.AreEqual(850 * 14f / 1100, sum.Path.Bounds.Right, 1e-3f);
        Assert.AreEqual(source.GetConstant(MathConstant.DisplayOperatorMinHeight, 10), sum.Height, 1e-3f);

        // A taller glyph (ink 2000 units, from -500 to 1500) is scaled down to the same height.
        MathShape integral = source.CreateLargeOperator(0x222B, 10, isDisplayStyle: true)!;
        Assert.AreEqual(14f, integral.Height, 1e-3f);
        Assert.AreEqual(10.5f, integral.Ascent, 1e-3f);
        Assert.AreEqual(3.5f, integral.Descent, 1e-3f);
        Assert.AreEqual(4.2f, integral.Width, 1e-3f);
        Assert.AreEqual(0.7f, integral.Path.Bounds.Left, 1e-3f);
        Assert.AreEqual(3.5f, integral.Path.Bounds.Right, 1e-3f);

        // The height follows the font size.
        Assert.AreEqual(28f, source.CreateLargeOperator(0x2211, 20, isDisplayStyle: true)!.Height, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void CreateLargeOperator_InTextStyle_IsDrawnAtTheFontSize()
    {
        var source = new DegradedMathGlyphSource(TextFont.Load(underlineThickness: 50, xHeight: 500, capHeight: 700));

        MathShape sum = source.CreateLargeOperator(0x2211, 10, isDisplayStyle: false)!;

        Assert.AreEqual(9f, sum.Ascent, 1e-4f);
        Assert.AreEqual(2f, sum.Descent, 1e-4f);
        Assert.AreEqual(9f, sum.Width, 1e-4f);
        Assert.AreEqual(0.5f, sum.Path.Bounds.Left, 1e-4f);
        Assert.AreEqual(8.5f, sum.Path.Bounds.Right, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void CreateLargeOperator_WithoutAGlyph_IsNull()
    {
        var withFont = new DegradedMathGlyphSource(TextFont.Load(underlineThickness: 50, xHeight: 500, capHeight: 700));

        Assert.IsNull(withFont.CreateLargeOperator('A', 10, isDisplayStyle: true), "The font has no glyph for A.");
        Assert.IsNull(withFont.CreateLargeOperator(0x2210, 10, isDisplayStyle: true), "The glyph of U+2210 has no outline.");
        Assert.IsNull(new DegradedMathGlyphSource(null).CreateLargeOperator(0x2211, 10, isDisplayStyle: true));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => withFont.CreateLargeOperator(0x2211, 0, isDisplayStyle: true));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => withFont.CreateLargeOperator(0x2211, float.NaN, isDisplayStyle: false));
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_Bar_IsARectangle()
    {
        // Stroke 1.5 θ = 0.6 pt; width 0.28 em = 2.8 pt; the bar spans 12 pt centered on the axis at 2.5 pt: from -3.5 to 8.5 above the baseline.
        MathShape bar = SynthesizedMathGlyphs.Synthesize(0x7C, Size, FontSize, Theta, Axis)!;

        Assert.AreEqual("M 1.1 3.5 L 1.7 3.5 L 1.7 -8.5 L 1.1 -8.5 Z", Snapshot(bar.Path));
        Assert.AreEqual(2.8f, bar.Width, 1e-4f);
        Assert.AreEqual(8.5f, bar.Ascent, 1e-4f);
        Assert.AreEqual(3.5f, bar.Descent, 1e-4f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_RightBracket_IsTheMirrorImageOfTheLeftBracketAsRectangles()
    {
        MathShape right = SynthesizedMathGlyphs.Synthesize(0x5D, Size, FontSize, Theta, Axis)!;

        // A stem with a serif at both ends, the stem on the right of the ink (x from 0.6 to 2.4 in a width of 3).
        Assert.AreEqual("M 0.6 -8.5 L 2.4 -8.5 L 2.4 3.5 L 0.6 3.5 L 0.6 2.9 L 1.8 2.9 L 1.8 -7.9 L 0.6 -7.9 Z", Snapshot(right.Path));
        Assert.AreEqual(3f, right.Width, 1e-4f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_Parenthesis_IsATaperedArc()
    {
        // Two parabolic arcs (cubics with controls at thirds) between the same end points at x 2.8: the outer bulges to 0.7, the inner to 1.3,
        // 0.6 pt thicker in the middle.
        MathShape paren = SynthesizedMathGlyphs.Synthesize(0x28, Size, FontSize, Theta, Axis)!;

        Assert.AreEqual("M 2.8 -8.5 C 0 -4.5 0 -0.5 2.8 3.5 C 0.8 -0.5 0.8 -4.5 2.8 -8.5 Z", Snapshot(paren.Path));
        Assert.AreEqual(3.5f, paren.Width, 1e-4f);
        Assert.AreEqual(0.7f, paren.Path.Bounds.Left, 1e-3f, "The outer arc reaches 0.2 of the width at the middle.");
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_RightArrow_IsAShaftWithATriangularHead()
    {
        // 12 pt long, centered on the axis: a shaft 0.6 pt thick that ends 2.4 pt before the tip, and a head 3 pt long and 3 pt wide.
        MathShape arrow = SynthesizedMathGlyphs.Synthesize(0x2192, Size, FontSize, Theta, Axis)!;

        Assert.AreEqual("M 0 -2.2 L 9.6 -2.2 L 9.6 -2.8 L 0 -2.8 Z M 9 -1 L 12 -2.5 L 9 -4 Z", Snapshot(arrow.Path));
        Assert.AreEqual(12f, arrow.Width, 1e-4f);
        Assert.AreEqual(4f, arrow.Ascent, 1e-4f);
        Assert.AreEqual(-1f, arrow.Descent, 1e-4f, "The arrow lies above the baseline.");
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void SynthesizeRadical_IsATickAndTwoDiagonalsJoinedToTheOverbar()
    {
        // Ascent 10 pt and descent 2 pt: the sign is 12 pt high and 8.33 pt wide; the bar at the top is 0.4 pt thick and ends at the right edge.
        MathShape radical = SynthesizedMathGlyphs.SynthesizeRadical(10, 2, FontSize, Theta);

        Assert.AreEqual(
            "M 0 -2 L 1 -2.8 L 3.165 2 L 4.165 2 L 8.33 -9.6 L 8.33 -10 L 7.53 -10 L 3.967 1.56 L 2.18 -2.4 Z",
            Snapshot(radical.Path));
        Assert.AreEqual(8.33f, radical.Width, 1e-3f);
        Assert.AreEqual(10f, radical.Ascent, 1e-4f);
        Assert.AreEqual(2f, radical.Descent, 1e-4f);
        Assert.AreEqual(-10f, radical.Path.Bounds.Top, 1e-3f, "The top edge of the bar is the top of the sign.");
        Assert.AreEqual(2f, radical.Path.Bounds.Bottom, 1e-3f);
        Assert.AreEqual(radical.Width, radical.Path.Bounds.Right, 1e-3f, "The overbar of the layout continues from the right edge.");
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void SynthesizeRadical_BelowTheMinimumHeight_GrowsDownward()
    {
        MathShape radical = SynthesizedMathGlyphs.SynthesizeRadical(1, 1, FontSize, Theta);

        Assert.AreEqual(1f, radical.Ascent, 1e-4f);
        Assert.AreEqual(5f, radical.Descent, 1e-4f);
        Assert.AreEqual(6f, radical.Height, 1e-4f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_RadicalCharacter_IsCenteredOnTheAxisLikeTheOtherVerticalShapes()
    {
        MathShape radical = SynthesizedMathGlyphs.Synthesize(0x221A, 20, FontSize, Theta, Axis)!;

        Assert.AreEqual(20f, radical.Height, 1e-4f);
        Assert.AreEqual(Axis, (radical.Ascent - radical.Descent) / 2, 1e-4f);
        Assert.AreEqual(8.33f, radical.Width, 1e-3f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_EveryCharacter_FillsItsBoxExactly()
    {
        float target = 20;
        foreach (int codePoint in s_vertical.Concat(s_horizontal))
        {
            bool isVertical = s_vertical.Contains(codePoint);
            string name = "U+" + codePoint.ToString("X4", CultureInfo.InvariantCulture);
            Assert.IsTrue(SynthesizedMathGlyphs.CanSynthesize(codePoint), name);
            Assert.IsTrue(SynthesizedMathGlyphs.TryGetDirection(codePoint, out MathStretchDirection direction), name);
            Assert.AreEqual(isVertical ? MathStretchDirection.Vertical : MathStretchDirection.Horizontal, direction, name);

            MathShape shape = SynthesizedMathGlyphs.Synthesize(codePoint, target, FontSize, Theta, Axis)!;
            Assert.IsNotNull(shape, name);
            Assert.IsFalse(shape.Path.IsEmpty, name);
            Assert.AreEqual(PathVerb.Close, shape.Path.Verbs[^1], name);
            Assert.AreEqual(shape.Path.SubpathCount, shape.Path.Verbs.ToArray().Count(static verb => verb == PathVerb.Close), name + ": every contour is closed.");

            InkBox ink = Box(shape.Path);
            Assert.AreEqual(-shape.Ascent, ink.Top, 1e-3f, name + ": the ink reaches the ascent.");
            Assert.AreEqual(shape.Descent, ink.Bottom, 1e-3f, name + ": the ink reaches the descent.");
            if (isVertical)
            {
                Assert.AreEqual(target, shape.Height, 1e-3f, name);
                Assert.AreEqual(Axis, (shape.Ascent - shape.Descent) / 2, 1e-3f, name + ": centered on the axis.");
                Assert.IsGreaterThanOrEqualTo(-1e-3f, ink.Left, name);
                Assert.IsLessThanOrEqualTo(shape.Width + 1e-3f, ink.Right, name);
            }
            else
            {
                Assert.AreEqual(target, shape.Width, 1e-3f, name);
                Assert.AreEqual(0f, ink.Left, 1e-3f, name + ": the ink starts at the left end.");
                Assert.AreEqual(target, ink.Right, 1e-3f, name + ": the ink reaches the right end.");
            }
        }
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_RightHandForms_AreMirrorImagesOfTheLeftHandForms()
    {
        (int Left, int Right)[] pairs = [(0x28, 0x29), (0x5B, 0x5D), (0x7B, 0x7D), (0x2308, 0x2309), (0x230A, 0x230B), (0x27E8, 0x27E9), (0x2329, 0x232A)];
        foreach ((int leftCode, int rightCode) in pairs)
        {
            MathShape left = SynthesizedMathGlyphs.Synthesize(leftCode, Size, FontSize, Theta, Axis)!;
            MathShape right = SynthesizedMathGlyphs.Synthesize(rightCode, Size, FontSize, Theta, Axis)!;

            Assert.AreEqual(left.Width, right.Width, 1e-5f);
            CollectionAssert.AreEqual(left.Path.Verbs.ToArray(), right.Path.Verbs.ToArray());
            for (int i = 0; i < left.Path.PointCount; i++)
            {
                Assert.AreEqual(left.Width - left.Path.Points[i].X, right.Path.Points[i].X, 1e-4f, "U+" + rightCode.ToString("X4", CultureInfo.InvariantCulture));
                Assert.AreEqual(left.Path.Points[i].Y, right.Path.Points[i].Y, 1e-4f);
            }
        }
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_OverAndUnderBraces_AreTheBraceTurnedAQuarterTurn()
    {
        float length = 20;
        float width = 0.5f * FontSize;

        // With the axis at half the length the brace spans from 0 to 20 above the baseline: its points are (u, -v) for the frame (u across, v along).
        MathShape brace = SynthesizedMathGlyphs.Synthesize(0x7B, length, FontSize, Theta, length / 2)!;
        MathShape over = SynthesizedMathGlyphs.Synthesize(0x23DE, length, FontSize, Theta, 0)!;
        MathShape under = SynthesizedMathGlyphs.Synthesize(0x23DF, length, FontSize, Theta, 0)!;

        Assert.AreEqual(brace.Path.PointCount, over.Path.PointCount);
        Assert.AreEqual(brace.Path.PointCount, under.Path.PointCount);
        CollectionAssert.AreEqual(brace.Path.Verbs.ToArray(), over.Path.Verbs.ToArray());
        CollectionAssert.AreEqual(brace.Path.Verbs.ToArray(), under.Path.Verbs.ToArray());
        for (int i = 0; i < brace.Path.PointCount; i++)
        {
            Vector2 b = brace.Path.Points[i];
            Assert.AreEqual(-b.Y, over.Path.Points[i].X, 1e-4f, "Over: x = v.");
            Assert.AreEqual(b.X - (0.8f * width), over.Path.Points[i].Y, 1e-4f, "Over: the hooks on the baseline, the point above.");
            Assert.AreEqual(length + b.Y, under.Path.Points[i].X, 1e-4f, "Under: x = length - v.");
            Assert.AreEqual((0.8f * width) - b.X, under.Path.Points[i].Y, 1e-4f, "Under: the hooks on the baseline, the point below.");
        }

        Assert.AreEqual(3f, over.Ascent, 1e-4f);
        Assert.AreEqual(0f, over.Descent, 1e-4f);
        Assert.AreEqual(0f, under.Ascent, 1e-4f);
        Assert.AreEqual(3f, under.Descent, 1e-4f);
        Assert.AreEqual(length, over.Width, 1e-4f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_DoubleArrows_HaveTwoShaftsAndOneHead()
    {
        MathShape single = SynthesizedMathGlyphs.Synthesize(0x2192, 20, FontSize, Theta, Axis)!;
        MathShape doubleArrow = SynthesizedMathGlyphs.Synthesize(0x21D2, 20, FontSize, Theta, Axis)!;
        MathShape both = SynthesizedMathGlyphs.Synthesize(0x21D4, 20, FontSize, Theta, Axis)!;

        Assert.AreEqual(2, single.Path.SubpathCount, "A shaft and a head.");
        Assert.AreEqual(3, doubleArrow.Path.SubpathCount, "Two shafts and a head.");
        Assert.AreEqual(4, both.Path.SubpathCount, "Two shafts and two heads.");
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_ArrowsHeadTheRightWay()
    {
        // The head tip is the point at the end that the arrow points to: the ink reaches the axis there.
        MathShape right = SynthesizedMathGlyphs.Synthesize(0x2192, 20, FontSize, Theta, Axis)!;
        MathShape left = SynthesizedMathGlyphs.Synthesize(0x2190, 20, FontSize, Theta, Axis)!;
        MathShape up = SynthesizedMathGlyphs.Synthesize(0x2191, 20, FontSize, Theta, Axis)!;
        MathShape down = SynthesizedMathGlyphs.Synthesize(0x2193, 20, FontSize, Theta, Axis)!;

        Assert.IsTrue(right.Path.Points.ToArray().Contains(new Vector2(20, -Axis)));
        Assert.IsTrue(left.Path.Points.ToArray().Contains(new Vector2(0, -Axis)));
        Assert.IsFalse(right.Path.Points.ToArray().Contains(new Vector2(0, -Axis)));

        // Vertical: the up arrow's tip is at the top (y = -(axis + 10)), the down arrow's at the bottom.
        float centerX = up.Width / 2;
        Assert.IsTrue(up.Path.Points.ToArray().Contains(new Vector2(centerX, -(Axis + 10))));
        Assert.IsFalse(up.Path.Points.ToArray().Contains(new Vector2(centerX, -(Axis - 10))));
        Assert.IsTrue(down.Path.Points.ToArray().Contains(new Vector2(centerX, -(Axis - 10))));
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_TinyTargets_ReadAsSixTenthsOfAnEm()
    {
        MathShape bar = SynthesizedMathGlyphs.Synthesize(0x7C, 1, FontSize, Theta, Axis)!;
        MathShape arrow = SynthesizedMathGlyphs.Synthesize(0x2192, 0, FontSize, Theta, Axis)!;

        Assert.AreEqual(6f, bar.Height, 1e-4f);
        Assert.AreEqual(6f, arrow.Width, 1e-4f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_ThickRuleOrNone_KeepsAWorkableStroke()
    {
        // θ = 0 draws a stroke of 0.02 em; a thick rule is limited to 0.1 em.
        MathShape thin = SynthesizedMathGlyphs.Synthesize(0x7C, Size, FontSize, 0, Axis)!;
        MathShape thick = SynthesizedMathGlyphs.Synthesize(0x7C, Size, FontSize, 5, Axis)!;

        Assert.AreEqual(0.2f, Box(thin.Path).Width, 1e-4f);
        Assert.AreEqual(1f, Box(thick.Path).Width, 1e-4f);
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_OtherCharacters_AreNotSynthesized()
    {
        Assert.IsFalse(SynthesizedMathGlyphs.CanSynthesize('A'));
        Assert.IsFalse(SynthesizedMathGlyphs.CanSynthesize(0x2211));
        Assert.IsFalse(SynthesizedMathGlyphs.TryGetDirection(0x2211, out _));
        Assert.IsNull(SynthesizedMathGlyphs.Synthesize(0x2211, Size, FontSize, Theta, Axis));
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.Synthesize(0x28, -1, FontSize, Theta, Axis));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.Synthesize(0x28, float.NaN, FontSize, Theta, Axis));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.Synthesize(0x28, Size, 0, Theta, Axis));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.Synthesize(0x28, Size, float.PositiveInfinity, Theta, Axis));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.Synthesize(0x28, Size, FontSize, -0.1f, Axis));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.Synthesize(0x28, Size, FontSize, Theta, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.SynthesizeRadical(float.NaN, 1, FontSize, Theta));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SynthesizedMathGlyphs.SynthesizeRadical(1, 1, 0, Theta));
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void Synthesize_IsDeterministic()
    {
        foreach (int codePoint in s_vertical.Concat(s_horizontal))
        {
            MathShape first = SynthesizedMathGlyphs.Synthesize(codePoint, 17.3f, 11.5f, 0.46f, 2.875f)!;
            MathShape second = SynthesizedMathGlyphs.Synthesize(codePoint, 17.3f, 11.5f, 0.46f, 2.875f)!;

            Assert.AreEqual(first.Path, second.Path);
        }
    }

    [TestMethod]
    [Requirement("RR-MTH-009")]
    public void GlyphSource_StretchyAndRadical_UseTheConstantsOfTheTextFont()
    {
        // θ = 0.04 em and the axis at 0.25 em of a 10 pt font: the source gives the geometry of the snapshots above.
        var source = new DegradedMathGlyphSource(TextFont.Load(underlineThickness: 40, xHeight: 500, capHeight: 700));

        MathShape bar = source.CreateStretchy(0x7C, Size, FontSize)!;
        MathShape radical = source.CreateRadical(10, 2, FontSize);

        Assert.AreEqual("M 1.1 3.5 L 1.7 3.5 L 1.7 -8.5 L 1.1 -8.5 Z", Snapshot(bar.Path));
        Assert.AreEqual(
            "M 0 -2 L 1 -2.8 L 3.165 2 L 4.165 2 L 8.33 -9.6 L 8.33 -10 L 7.53 -10 L 3.967 1.56 L 2.18 -2.4 Z",
            Snapshot(radical.Path));
        Assert.IsNull(source.CreateStretchy(0x2211, Size, FontSize));
        Assert.IsTrue(source.IsDegraded);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Notice_ReportsPS1906OncePerRender()
    {
        var sink = new RecordingDiagnosticsSink();
        var notice = new DegradedMathNotice(new DiagnosticsReporter(sink));

        Assert.IsFalse(notice.IsReported);
        Assert.IsTrue(notice.Report(), "The first report of a render reports.");
        Assert.IsFalse(notice.Report());
        Assert.IsFalse(notice.Report());

        Assert.IsTrue(notice.IsReported);
        sink.AssertCount(1);
        sink.AssertCount("PS1906", 1);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("No font with a MATH table available; degraded layout used.", diagnostic.Message);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Notice_EachRenderReportsItsOwn()
    {
        var firstSink = new RecordingDiagnosticsSink();
        var secondSink = new RecordingDiagnosticsSink();
        var first = new DegradedMathNotice(new DiagnosticsReporter(firstSink));
        var second = new DegradedMathNotice(new DiagnosticsReporter(secondSink));

        _ = first.Report();
        _ = second.Report();
        _ = first.Report();
        _ = second.Report();

        firstSink.AssertCount("PS1906", 1);
        secondSink.AssertCount("PS1906", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Notice_WithoutAReporter_StillLatches()
    {
        var notice = new DegradedMathNotice(null);

        Assert.IsTrue(notice.Report());
        Assert.IsFalse(notice.Report());
        Assert.IsTrue(notice.IsReported);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Notice_SuppressedByTheReporter_DoesNotReport()
    {
        var sink = new RecordingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink, suppressed: [DiagnosticCode.Parse("PS1906")]);
        var notice = new DegradedMathNotice(reporter);

        Assert.IsTrue(notice.Report());
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Notice_ConcurrentReports_ReportOnce()
    {
        var sink = new RecordingDiagnosticsSink();
        var notice = new DegradedMathNotice(new DiagnosticsReporter(sink));
        int winners = 0;

        Parallel.For(0, 200, _ =>
        {
            if (notice.Report())
            {
                Interlocked.Increment(ref winners);
            }
        });

        Assert.AreEqual(1, winners);
        sink.AssertCount("PS1906", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void GlyphSource_EveryUse_ReportsPS1906OnceForTheRender()
    {
        var sink = new RecordingDiagnosticsSink();
        var notice = new DegradedMathNotice(new DiagnosticsReporter(sink));
        var source = new DegradedMathGlyphSource(TextFont.Load(underlineThickness: 50, xHeight: 500, capHeight: 700), notice);
        sink.AssertNone();

        _ = source.GetConstant(MathConstant.AxisHeight, 10);
        _ = source.CreateLargeOperator(0x2211, 10, isDisplayStyle: true);
        _ = source.CreateStretchy(0x28, 12, 10);
        _ = source.CreateRadical(10, 2, 10);
        _ = source.GetConstant(MathConstant.FractionRuleThickness, 10);

        sink.AssertCount("PS1906", 1);
        sink.AssertCount(1);

        // Another source of the same render shares the latch; another render reports again.
        var sibling = new DegradedMathGlyphSource(null, notice);
        _ = sibling.GetConstant(MathConstant.AxisHeight, 10);
        sink.AssertCount("PS1906", 1);

        var nextSink = new RecordingDiagnosticsSink();
        var next = new DegradedMathGlyphSource(null, new DegradedMathNotice(new DiagnosticsReporter(nextSink)));
        _ = next.CreateRadical(10, 2, 10);
        nextSink.AssertCount("PS1906", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void DegradedSelection_OfATextFont_DrivesTheSourceAndReportsPS1906Once()
    {
        // The provider has the run's text font (no MATH table) and no math font at all: the selector chooses the degraded layout and leaves PS1906 to the layout.
        FontFace text = TextFont.Load(underlineThickness: 50, xHeight: 500, capHeight: 700);
        var provider = new TextOnlyProvider(text);
        var sink = new RecordingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var selector = new MathFontSelector(provider, reporter: reporter);

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));
        Assert.AreEqual(MathFontSource.Degraded, selection.Source);
        sink.AssertNone();

        var notice = new DegradedMathNotice(reporter);
        var source = DegradedMathGlyphSource.Create(selection, notice);

        Assert.AreSame(text, selection.TextFace);
        UseThroughTheSeam(source);
        sink.AssertCount("PS1906", 1);
        sink.AssertCount(1);
    }

    // What the layout engine does with the glyph source of a run: it only knows the interface.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The test is about the interface that the layout engine sees.")]
    private static void UseThroughTheSeam(IMathGlyphSource seam)
    {
        Assert.IsTrue(seam.IsDegraded);
        Assert.AreEqual(0.05f * 12, seam.GetConstant(MathConstant.FractionRuleThickness, 12), 1e-5f);
        Assert.AreEqual(14f, seam.CreateLargeOperator(0x2211, 10, isDisplayStyle: true)!.Height, 1e-3f);
        Assert.IsNotNull(seam.CreateStretchy(0x2192, 30, 12));
        Assert.IsNotNull(seam.CreateRadical(9, 3, 12));
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Create_ForASelectionWithAMathFont_Throws()
    {
        FontFace math = Assert.ContainsSingle(FontFace.Load(MathTestFont.Create(MathTestFont.Table()), new FontLoadOptions()));
        MathFontSelection selection = new MathFontSelector(new TextOnlyProvider(math)).Select(new FontRequest("Calibri"));

        Assert.AreEqual(MathFontSource.RunFont, selection.Source);
        Assert.ThrowsExactly<ArgumentException>(() => DegradedMathGlyphSource.Create(selection));
        Assert.ThrowsExactly<ArgumentNullException>(() => DegradedMathGlyphSource.Create(null!));
    }

    private static void AssertAllRows(DegradedMathConstants constants, Dictionary<MathConstant, double> expected)
    {
        foreach ((MathConstant constant, double value) in expected)
        {
            Assert.AreEqual((float)value, constants.GetEmValue(constant), 1e-5f, constant.ToString());

            // At 20 pt the lengths double and the percentages stay.
            float atTwenty = constants.GetConstant(constant, 20);
            float want = MathFontData.IsPercentage(constant) ? (float)value : (float)(value * 20);
            Assert.AreEqual(want, atTwenty, 1e-4f, constant.ToString() + " at 20 pt");
        }
    }

    // The path as text with the coordinates rounded to thousandths, so that the snapshots do not depend on the last bit of a float.
    private static string Snapshot(GraphicsPath path)
    {
        var text = new StringBuilder();
        int point = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            if (text.Length != 0)
            {
                text.Append(' ');
            }

            text.Append(verb switch
            {
                PathVerb.MoveTo => 'M',
                PathVerb.LineTo => 'L',
                PathVerb.QuadTo => 'Q',
                PathVerb.CubicTo => 'C',
                _ => 'Z',
            });
            for (int i = 0; i < verb.PointCount(); i++)
            {
                Vector2 p = path.Points[point++];
                text.Append(' ').Append(Round(p.X)).Append(' ').Append(Round(p.Y));
            }
        }

        return text.ToString();
    }

    private static string Round(float value)
    {
        // Adding 0 turns a negative zero into a zero.
        return (Math.Round((double)value, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static InkBox Box(GraphicsPath path)
    {
        PowerSharp.Primitives.Geometry.RectangleF bounds = path.Bounds;
        return new InkBox(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    private readonly record struct InkBox(float Left, float Top, float Right, float Bottom)
    {
        public float Width => Right - Left;
    }

    /// <summary>A provider that has one face, under any family, and nothing else.</summary>
    private sealed class TextOnlyProvider : IFontProvider
    {
        private readonly FontFace _face;

        public TextOnlyProvider(FontFace face)
        {
            _face = face;
        }

        public long Version => 1;

        public FontResolution Resolve(in FontRequest request)
        {
            return new FontResolution(string.Equals(request.Family, "Calibri", StringComparison.OrdinalIgnoreCase) ? _face : null, request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return null;
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return [];
        }
    }

    /// <summary>
    /// A TrueType font that the test builds, with 1000 font units per em, four glyphs and the tables that give the metrics: glyph 1 is the sum
    /// sign U+2211 (a rectangle from (50, -200) to (850, 900), advance 900), glyph 2 the integral U+222B (from (100, -500) to (500, 1500),
    /// advance 600) and glyph 3 U+2210 without an outline (advance 700). There is no <c>MATH</c> table.
    /// </summary>
    private static class TextFont
    {
        private const int UnitsPerEm = 1000;

        public static FontFace Load(int? underlineThickness, int? xHeight, int? capHeight)
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(Create(underlineThickness, xHeight, capHeight), new FontLoadOptions());
            return Assert.ContainsSingle(faces);
        }

        // The OS/2 and post tables are added when any of the three values is given; a missing value is 0.
        private static byte[] Create(int? underlineThickness, int? xHeight, int? capHeight)
        {
            byte[] sum = Rectangle(50, -200, 850, 900);
            byte[] integral = Rectangle(100, -500, 500, 1500);

            var glyf = new Writer();
            glyf.Bytes(sum);
            glyf.Bytes(integral);

            var loca = new Writer();
            loca.U32(0);
            loca.U32(0);
            loca.U32((uint)sum.Length);
            loca.U32((uint)(sum.Length + integral.Length));
            loca.U32((uint)(sum.Length + integral.Length));

            var hmtx = new Writer();
            hmtx.U16(500, 0, 900, 50, 600, 100, 700, 0);

            var tables = new List<(string Tag, byte[] Data)>
            {
                ("head", Head()),
                ("hhea", Hhea()),
                ("hmtx", hmtx.ToArray()),
                ("maxp", Maxp()),
                ("cmap", Cmap()),
                ("name", Name()),
                ("loca", loca.ToArray()),
                ("glyf", glyf.ToArray()),
            };
            if (underlineThickness is not null || xHeight is not null || capHeight is not null)
            {
                tables.Add(("OS/2", Os2(xHeight ?? 0, capHeight ?? 0)));
                tables.Add(("post", Post(underlineThickness ?? 0)));
            }

            return Sfnt(tables);
        }

        // A simple glyph with one rectangular contour.
        private static byte[] Rectangle(int xMin, int yMin, int xMax, int yMax)
        {
            var w = new Writer();
            w.U16(1, xMin, yMin, xMax, yMax);
            w.U16(3, 0);
            w.Bytes([1, 1, 1, 1]);
            w.U16(xMin, xMax - xMin, 0, xMin - xMax);
            w.U16(yMin, 0, yMax - yMin, 0);
            while (w.Position % 4 != 0)
            {
                w.Bytes([0]);
            }

            return w.ToArray();
        }

        private static byte[] Head()
        {
            var w = new Writer();
            w.U16(1, 0);
            w.U32(0x00010000);
            w.U32(0);
            w.U32(0x5F0F3CF5);
            w.U16(0, UnitsPerEm);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U16(0, -500, 1000, 1500);
            w.U16(0, 8, 2);
            w.U16(1, 0);
            return w.ToArray();
        }

        private static byte[] Hhea()
        {
            var w = new Writer();
            w.U32(0x00010000);
            w.U16(800, -200, 0, 900, 0, 0, 900, 1, 0, 0, 0, 0, 0, 0, 0, 4);
            return w.ToArray();
        }

        private static byte[] Maxp()
        {
            var w = new Writer();
            w.U32(0x00010000);
            w.U16(4, 4, 1, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0);
            return w.ToArray();
        }

        private static byte[] Os2(int xHeight, int capHeight)
        {
            var w = new Writer();
            w.U16(2, 500, 400, 5, 0);                        // version, xAvgCharWidth, usWeightClass, usWidthClass, fsType
            w.U16(0, 0, 0, 0, 0, 0, 0, 0);                   // subscript and superscript size and offset
            w.U16(50, 300, 0);                               // yStrikeoutSize, yStrikeoutPosition, sFamilyClass
            w.Bytes(new byte[10]);                           // panose
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U32(0);                                        // ulUnicodeRange1 to 4
            w.Bytes([0x4E, 0x4F, 0x4E, 0x45]);               // achVendID
            w.U16(0x40, 0x2210, 0x2211);                     // fsSelection (regular), usFirstCharIndex, usLastCharIndex
            w.U16(800, -200, 0, 800, 200);                   // sTypoAscender, sTypoDescender, sTypoLineGap, usWinAscent, usWinDescent
            w.U32(0);
            w.U32(0);                                        // ulCodePageRange1 and 2
            w.U16(xHeight, capHeight, 0, 32, 0);             // sxHeight, sCapHeight, usDefaultChar, usBreakChar, usMaxContext
            return w.ToArray();
        }

        private static byte[] Post(int underlineThickness)
        {
            var w = new Writer();
            w.U32(0x00030000);
            w.U32(0);                                        // italicAngle
            w.U16(-100, underlineThickness);                 // underlinePosition, underlineThickness
            w.U32(0);                                        // isFixedPitch
            w.U32(0);
            w.U32(0);
            w.U32(0);
            w.U32(0);
            return w.ToArray();
        }

        private static byte[] Name()
        {
            (int Id, string Value)[] records = [(1, "Text Test"), (2, "Regular"), (4, "Text Test"), (6, "TextTest-Regular")];
            var w = new Writer();
            w.U16(0, records.Length, 6 + (12 * records.Length));
            int offset = 0;
            foreach ((int id, string value) in records)
            {
                int length = value.Length * 2;
                w.U16(3, 1, 0x409, id, length, offset);
                offset += length;
            }

            foreach ((_, string value) in records)
            {
                w.Bytes(Encoding.BigEndianUnicode.GetBytes(value));
            }

            return w.ToArray();
        }

        // Format 4: U+2210 to glyph 3, U+2211 to glyph 1, U+222B to glyph 2.
        private static byte[] Cmap()
        {
            var w = new Writer();
            w.U16(0, 1, 3, 1);
            w.U32(12);
            w.U16(4, 48, 0, 8, 8, 2, 0);
            w.U16(0x2210, 0x2211, 0x222B, 0xFFFF, 0);
            w.U16(0x2210, 0x2211, 0x222B, 0xFFFF);
            w.U16((3 - 0x2210) & 0xFFFF, (1 - 0x2211) & 0xFFFF, (2 - 0x222B) & 0xFFFF, 1);
            w.U16(0, 0, 0, 0);
            return w.ToArray();
        }

        private static byte[] Sfnt(List<(string Tag, byte[] Data)> tables)
        {
            tables.Sort(static (left, right) => string.CompareOrdinal(left.Tag, right.Tag));
            int count = tables.Count;
            int dataStart = 12 + (16 * count);
            var body = new List<byte>();
            var directory = new Writer();
            directory.U32(0x00010000);
            int searchRange = 16;
            int entrySelector = 4;
            while (searchRange * 2 <= count * 16)
            {
                searchRange *= 2;
                entrySelector++;
            }

            directory.U16(count, searchRange, entrySelector, (count * 16) - searchRange);
            int headChecksumPosition = -1;
            foreach ((string tag, byte[] data) in tables)
            {
                if (tag == "head")
                {
                    headChecksumPosition = dataStart + body.Count + 8;
                }

                directory.Bytes(Encoding.ASCII.GetBytes(tag));
                directory.U32(Checksum(data));
                directory.U32((uint)(dataStart + body.Count));
                directory.U32((uint)data.Length);
                body.AddRange(data);
                while (body.Count % 4 != 0)
                {
                    body.Add(0);
                }
            }

            byte[] font = [.. directory.ToArray(), .. body];

            // The checkSumAdjustment of head makes the sum of the whole file 0xB1B0AFBA; the table checksum of head counts it as zero.
            uint adjustment = unchecked(0xB1B0AFBA - Checksum(font));
            font[headChecksumPosition] = (byte)(adjustment >> 24);
            font[headChecksumPosition + 1] = (byte)(adjustment >> 16);
            font[headChecksumPosition + 2] = (byte)(adjustment >> 8);
            font[headChecksumPosition + 3] = (byte)adjustment;
            return font;
        }

        private static uint Checksum(byte[] data)
        {
            uint sum = 0;
            for (int i = 0; i < data.Length; i += 4)
            {
                uint word = 0;
                for (int k = 0; k < 4; k++)
                {
                    word = (word << 8) | (i + k < data.Length ? data[i + k] : (uint)0);
                }

                sum = unchecked(sum + word);
            }

            return sum;
        }

        private sealed class Writer
        {
            private readonly List<byte> _bytes = [];

            public int Position => _bytes.Count;

            public void U16(params int[] values)
            {
                foreach (int value in values)
                {
                    _bytes.Add((byte)(value >> 8));
                    _bytes.Add((byte)value);
                }
            }

            public void U32(uint value)
            {
                _bytes.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
            }

            public void Bytes(byte[] value)
            {
                _bytes.AddRange(value);
            }

            public byte[] ToArray()
            {
                return [.. _bytes];
            }
        }
    }
}
