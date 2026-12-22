// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.16.04: lines of a display equation (chapter 19 section 6.6.7). a, + and b are 3.8, 4.4 and 4.6 wide, with 2.22 on both sides of the sign.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-190")]
public sealed class MathLineBreakerTests
{
    private const int Equal = 6;

    [TestMethod]
    public void AnEquationThatFits_StaysOnOneLine()
    {
        Assert.HasCount(1, Starts("a+b+a", 100));
        Assert.HasCount(1, Starts("a+b+a", 0));
    }

    /// <summary>a + b is 17.24 wide and + a needs 12.64 more.</summary>
    [TestMethod]
    public void Lines_BreakBeforeTheOperator()
    {
        Assert.AreEqual("0,3,5", string.Join(',', Starts("a+b+a+b", 20)));
    }

    /// <summary>Between a relation and a later sign PowerPoint breaks at the relation.</summary>
    [TestMethod]
    [DataRow(true, 1)]
    [DataRow(false, 3)]
    public void Relations_ArePreferredInPowerPoint(bool prefersRelations, int expected)
    {
        Assert.AreEqual(expected, Starts("a=b+a", 22, prefersRelations)[1]);
    }

    /// <summary>What moves to the next line can be too wide for that line as well: = b + a is 24.2 wide.</summary>
    [TestMethod]
    public void WhatMovesToTheNextLine_IsBrokenAgain()
    {
        Assert.AreEqual("0,1,3,5", string.Join(',', Starts("a=b+a+b", 22)));
    }

    [TestMethod]
    public void AWideAtom_IsNotBroken()
    {
        Assert.AreEqual("0,1,3", string.Join(',', Starts("a+b+a", 1)));
    }

    [TestMethod]
    public void ManualBreaks_StartALine()
    {
        MathRun second = Run("+b");
        second.Properties.Break = new MathBreak(null);

        MathLayoutBox box = Lines(new MathLayoutTestKit(), 100, Run("a"), second);

        AssertAt(0, 10, Glyph(box, Plus));
    }

    /// <summary>A manual break can align the line with an operator of the first line.</summary>
    [TestMethod]
    public void ManualBreaks_AlignWithAnOperator()
    {
        MathRun second = Run("+b");
        second.Properties.Break = new MathBreak(1);

        MathLayoutBox box = Lines(new MathLayoutTestKit(), 100, Run("a+b"), second);

        Assert.AreEqual(3.8f + Medium, Glyph(box, Plus, 1).X, Tolerance);
    }

    /// <summary>The lines are spaced as text: 2 below and 8 above the baseline, or more for tall content, with MathLeading above that.</summary>
    [TestMethod]
    public void Lines_AreSpacedAsText()
    {
        var kit = new MathLayoutTestKit { Constants = { [MathConstant.MathLeading] = 100, [MathConstant.FractionNumeratorDisplayStyleShiftUp] = 900 } };

        MathLayoutBox plain = Lines(kit, 10, Run("a+b"));
        MathLayoutBox tall = Lines(kit, 10, Run("a+"), Fraction(Run("b"), Run("b")));

        Assert.AreEqual(10, Glyph(plain, Plus).Y, Tolerance);
        Assert.AreEqual(2 + 1 + 9 + 6.4f, Glyph(tall, Plus).Y, Tolerance);
    }

    [TestMethod]
    public void TheStandardLayout_IndentsLines()
    {
        MathLayoutBox box = Lines(new MathLayoutTestKit { Calibration = MathLayoutCalibration.Standard }, 100, Run("a"), Broken());

        Assert.AreEqual(MathDefaults.WrapIndent / 20f, Glyph(box, Plus).X, Tolerance);

        static MathRun Broken()
        {
            MathRun run = Run("+b");
            run.Properties.Break = new MathBreak(null);
            return run;
        }
    }

    private static List<int> Starts(string text, float width, bool prefersRelations = true)
    {
        var kit = new MathLayoutTestKit { Characters = { ['='] = Equal } };
        var row = MathRow.Create(kit.NewContext(), Zone(Run(text)).Nodes, MathStyleLevel.Display);
        return MathLineBreaker.GetLineStarts(row, width, 0, prefersRelations);
    }

    private static MathLayoutBox Lines(MathLayoutTestKit kit, float width, params MathNode[] nodes)
    {
        MathLayoutContext context = kit.NewContext();
        return MathLineBreaker.Layout(context, MathRow.Create(context, Zone(nodes).Nodes, MathStyleLevel.Display), width, MathStyleLevel.Display);
    }
}
