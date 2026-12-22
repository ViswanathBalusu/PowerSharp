// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.16.03: boxes, phantoms and border boxes (chapter 19 section 6.6.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-192")]
public sealed class BoxLayoutTests
{
    // The rule (0.5) and 3 mu.
    private const float Margin = 0.5f + Thin;

    [TestMethod]
    public void BorderBox_HasARuleOnEachSide()
    {
        MathLayoutBox box = Kit().Layout(true, With(new MathBorderBox(), (static b => b.Base, Run("a"))));

        AssertAt(Margin, 0, Glyph(box, A));
        AssertExtent(3.8f + (2 * Margin), 5.2f + Margin, 0.4f + Margin, box);
        float width = box.Width;
        AssertRule(0, -box.Ascent, width, 0.5f, Rule(box, 0));
        AssertRule(0, box.Descent - 0.5f, width, 0.5f, Rule(box, 1));
        AssertRule(0, -box.Ascent, 0.5f, box.Height, Rule(box, 2));
        AssertRule(width - 0.5f, -box.Ascent, 0.5f, box.Height, Rule(box, 3));
    }

    [TestMethod]
    public void HiddenSides_TakeNoRoom()
    {
        MathBorderBox border = With(new MathBorderBox { HideLeft = true, HideTop = true, HideRight = true, HideBottom = true }, (static b => b.Base, Run("a")));

        AssertExtent(3.8f, 5.2f, 0.4f, Kit().Layout(true, border));
    }

    [TestMethod]
    public void Strikes_AreDrawnThroughTheBox()
    {
        MathBorderBox border = With(
            new MathBorderBox
            {
                HideLeft = true,
                HideTop = true,
                HideRight = true,
                HideBottom = true,
                StrikeHorizontal = true,
                StrikeVertical = true,
                StrikeBottomLeftToTopRight = true,
                StrikeTopLeftToBottomRight = true,
            },
            (static b => b.Base, Run("a")));

        MathLayoutBox box = Kit().Layout(true, border);

        // The middle of the box is 2.4 above the baseline.
        AssertRule(0, -2.4f - 0.25f, 3.8f, 0.5f, Rule(box, 0));
        AssertRule(1.9f - 0.25f, -5.2f, 0.5f, 5.6f, Rule(box, 1));
        Assert.HasCount(2, Flatten(box).Where(static item => item.Glyph == -2).ToArray());
    }

    [TestMethod]
    [DataRow(false, false, false, true, 3.8f, 5.2f, 0.4f, 1)]
    [DataRow(false, false, false, false, 3.8f, 5.2f, 0.4f, 0)]
    [DataRow(true, true, true, true, 0f, 0f, 0f, 1)]
    [DataRow(true, false, false, false, 0f, 5.2f, 0.4f, 0)]
    public void Phantom_KeepsOrDropsMetricsAndContent(bool noWidth, bool noAscent, bool noDescent, bool isShown, float width, float ascent, float descent, int drawn)
    {
        MathPhantom phantom = With(
            new MathPhantom { ZeroWidth = noWidth, ZeroAscent = noAscent, ZeroDescent = noDescent, Show = isShown },
            (static p => p.Base, Run("a")));

        MathLayoutBox box = Kit().Layout(true, phantom);

        AssertExtent(width, ascent, descent, box);
        Assert.HasCount(drawn, Flatten(box));
    }

    /// <summary>A plus sign in a box is still a binary operator between its neighbors.</summary>
    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void ABoxedOperator_KeepsItsSpace()
    {
        MathLayoutBox box = Kit().Layout(true, Run("a"), With(new MathBox(), (static b => b.Base, Run("+"))), Run("b"));

        Assert.AreEqual(3.8f + Medium, Glyph(box, Plus).X, Tolerance);
        Assert.AreEqual(3.8f + Medium + 4.4f + Medium, Glyph(box, B).X, Tolerance);
    }

    [TestMethod]
    public void ADifferential_HasAThinSpaceBeforeIt()
    {
        MathLayoutBox box = Kit().Layout(true, Run("a"), With(new MathBox { Differential = true }, (static b => b.Base, Run("ab"))));

        Assert.AreEqual(3.8f + Thin, Glyph(box, A, 1).X, Tolerance);
    }

    private static MathLayoutTestKit Kit()
    {
        return new MathLayoutTestKit { Constants = { [MathConstant.OverbarRuleThickness] = 50 } };
    }
}
