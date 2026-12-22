// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.15.04: bars by the Overbar and Underbar constants, and group characters by the StretchStack constants.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-185")]
public sealed class BarGroupLayoutTests
{
    private const int Brace = 1;

    [TestMethod]
    public void TopBar_LiesAboveTheBase()
    {
        MathLayoutBox box = Kit().Layout(true, With(new MathBar { Position = MathVerticalPosition.Top }, (static b => b.Base, Run("a"))));

        AssertRule(0, -(5.2f + 1 + 0.5f), 3.8f, 0.5f, Rule(box));
        AssertExtent(3.8f, 6.7f + 0.3f, 0.4f, box);
    }

    [TestMethod]
    public void BottomBar_LiesBelowTheBase()
    {
        MathLayoutBox box = Kit().Layout(true, With(new MathBar { Position = MathVerticalPosition.Bottom }, (static b => b.Base, Run("a"))));

        AssertRule(0, 0.4f + 0.8f, 3.8f, 0.6f, Rule(box));
        AssertExtent(3.8f, 5.2f, 1.8f + 0.2f, box);
    }

    /// <summary>The brace (4.3 up, 0.1 down) is moved until it is StretchStackGapAboveMin above a, or StretchStackGapBelowMin below it.</summary>
    [TestMethod]
    public void GroupCharacter_KeepsTheGapToTheBase()
    {
        MathLayoutBox above = Kit().Layout(true, Group(MathVerticalPosition.Top, MathVerticalPosition.Bottom));
        MathLayoutBox below = Kit().Layout(true, Group(MathVerticalPosition.Bottom, MathVerticalPosition.Top));

        AssertAt((3.8f - 3.2f) / 2, -(5.2f + 0.7f + 0.1f), Glyph(above, Brace));
        AssertAt((3.8f - 3.2f) / 2, 0.4f + 0.9f + 4.3f, Glyph(below, Brace));
        Assert.AreEqual(0, Glyph(above, A).Y);
    }

    /// <summary>With the character on the baseline the base goes to script size below or above it.</summary>
    [TestMethod]
    public void GroupCharacterOnTheBaseline_MovesTheBase()
    {
        MathLayoutBox above = Kit().Layout(true, Group(MathVerticalPosition.Top, MathVerticalPosition.Top));
        MathLayoutBox below = Kit().Layout(true, Group(MathVerticalPosition.Bottom, MathVerticalPosition.Bottom));

        Assert.AreEqual(0, Glyph(above, Brace).Y);
        Assert.AreEqual(8, Glyph(above, A).FontSize, Tolerance);
        Assert.AreEqual(6, Glyph(above, A).Y, Tolerance);
        Assert.AreEqual(-7, Glyph(below, A).Y, Tolerance);
    }

    private static MathGroupCharacter Group(MathVerticalPosition position, MathVerticalPosition justification)
    {
        return With(
            new MathGroupCharacter { Character = "\u23DE", Position = position, VerticalJustification = justification },
            (static g => g.Base, Run("a")));
    }

    private static MathLayoutTestKit Kit()
    {
        return new MathLayoutTestKit
        {
            Characters = { [0x23DE] = Brace },
            Horizontal = { [Brace] = [(Brace, 320)] },
            Constants =
            {
                [MathConstant.OverbarVerticalGap] = 100,
                [MathConstant.OverbarRuleThickness] = 50,
                [MathConstant.OverbarExtraAscender] = 30,
                [MathConstant.UnderbarVerticalGap] = 80,
                [MathConstant.UnderbarRuleThickness] = 60,
                [MathConstant.UnderbarExtraDescender] = 20,
                [MathConstant.StretchStackGapAboveMin] = 70,
                [MathConstant.StretchStackGapBelowMin] = 90,
                [MathConstant.StretchStackBottomShiftDown] = 600,
                [MathConstant.StretchStackTopShiftUp] = 700,
            },
        };
    }
}
