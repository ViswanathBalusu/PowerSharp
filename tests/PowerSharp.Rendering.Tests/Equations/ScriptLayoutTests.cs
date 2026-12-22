// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// T19.14.03: scripts by the Subscript and Superscript constants (MathML Core section 3.4.1). The script b at 80 percent is 3.68 wide, 5.12 high and
/// 0.64 deep.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-186")]
public sealed class ScriptLayoutTests
{
    [TestMethod]
    public void Subscript_StaysBelowSubscriptTopMax()
    {
        MathLayoutBox box = Kit().Layout(true, With(new MathSubscript(), (static s => s.Base, Run("a")), (static s => s.Subscript, Run("b"))));

        AssertAt(3.8f, 5.12f - 3, Glyph(box, B));
        Assert.AreEqual(8, Glyph(box, B).FontSize, Tolerance);
        AssertExtent(3.8f + 3.68f + 0.5f, 5.2f, 2.12f + 0.64f, box);
    }

    [TestMethod]
    public void Superscript_IsShiftedAndMovesByTheItalicCorrection()
    {
        MathLayoutTestKit kit = Kit(kit => kit.Italics[A] = 60);

        AssertAt(3.8f + 0.6f, -4, Glyph(kit.Layout(true, Sup()), B));
    }

    [TestMethod]
    public void CrampedSuperscript_IsLower()
    {
        MathLayoutBox box = Kit().Layout(true, With(new MathRadical { HideDegree = true }, (static r => r.Base, Sup())));

        Assert.AreEqual(-3, Glyph(box, B).Y, Tolerance);
    }

    /// <summary>The gap is 4 - 0.64 + 2.12 - 5.12 = 0.36 of the 1.5 it must be.</summary>
    [TestMethod]
    public void BothScripts_MoveApart()
    {
        MathLayoutBox powerPoint = Kit().Layout(true, SubSup());
        MathLayoutBox standard = Kit(calibration: MathLayoutCalibration.Standard).Layout(true, SubSup());

        Assert.AreEqual(2.12f + 0.57f, Glyph(powerPoint, B, 0).Y, Tolerance);
        Assert.AreEqual(-(4 + 0.57f), Glyph(powerPoint, B, 1).Y, Tolerance);

        // MathML Core raises the superscript until its bottom is at 3.5, that is by 0.14, and lowers the subscript by the rest.
        Assert.AreEqual(2.12f + 1, Glyph(standard, B, 0).Y, Tolerance);
        Assert.AreEqual(-(4 + 0.14f), Glyph(standard, B, 1).Y, Tolerance);
    }

    [TestMethod]
    [DataRow(false, 3.8f, 4.4f)]
    [DataRow(true, 4.4f, 4.4f)]
    public void AlignedScripts_StartTogether(bool isAligned, float subscript, float superscript)
    {
        MathSubSuperscript node = SubSup();
        node.AlignScripts = isAligned;

        MathLayoutBox box = Kit(kit => kit.Italics[A] = 60).Layout(true, node);

        Assert.AreEqual(subscript, Glyph(box, B, 0).X, Tolerance);
        Assert.AreEqual(superscript, Glyph(box, B, 1).X, Tolerance);
    }

    /// <summary>
    /// The top of the subscript is 3 above the baseline, where a kerns by -0.2; at the bottom of a (-0.4) it kerns by -1. OpenType takes the smaller one and
    /// PowerPoint the first.
    /// </summary>
    [TestMethod]
    public void Kerning_IsReadAtTheEdgesOfTheScriptAndTheBase()
    {
        MathSubscript node = With(new MathSubscript(), (static s => s.Base, Run("a")), (static s => s.Subscript, Run("b")));
        static void Kern(MathLayoutTestKit kit)
        {
            kit.Kerns[A] = new() { [MathKernCorner.BottomRight] = ([200], [-100, -20]) };
        }

        Assert.AreEqual(3.8f - 0.2f, Glyph(Kit(Kern).Layout(true, node), B).X, Tolerance);
        Assert.AreEqual(3.8f - 1, Glyph(Kit(Kern, MathLayoutCalibration.Standard).Layout(true, node), B).X, Tolerance);
    }

    [TestMethod]
    public void Kerning_AddsThatOfTheScript()
    {
        MathLayoutTestKit kit = Kit(kit =>
        {
            kit.Kerns[A] = new() { [MathKernCorner.TopRight] = ([], [-50]) };
            kit.Kerns[B] = new() { [MathKernCorner.BottomLeft] = ([], [100]) };
        });

        Assert.AreEqual(3.8f - 0.5f + (0.8f * 1), Glyph(kit.Layout(true, Sup()), B).X, Tolerance);
    }

    /// <summary>Beside a structure the subscript is at least SubscriptBaselineDropMin below its bottom, and the superscript close to its top.</summary>
    [TestMethod]
    public void ScriptsOfAStructure_FollowItsEdges()
    {
        MathBox inner = With(new MathBox(), (static b => b.Base, Run("a")));
        MathSubSuperscript node = With(new MathSubSuperscript(), (static s => s.Base, inner), (static s => s.Subscript, Run("b")), (static s => s.Superscript, Run("b")));
        MathLayoutTestKit kit = Kit(kit =>
        {
            kit.Constants[MathConstant.SubscriptBaselineDropMin] = 300;
            kit.Constants[MathConstant.SuperscriptBaselineDropMax] = 50;
        });

        MathLayoutBox box = kit.Layout(true, node);

        Assert.AreEqual(0.4f + 3, Glyph(box, B, 0).Y, Tolerance);
        Assert.AreEqual(-(5.2f - 0.5f), Glyph(box, B, 1).Y, Tolerance);
    }

    [TestMethod]
    public void PreScripts_StandBeforeTheBase()
    {
        MathPreSubSuperscript node = With(new MathPreSubSuperscript(), (static s => s.Base, Run("a")), (static s => s.Subscript, Run("b")), (static s => s.Superscript, Run("a")));

        MathLayoutBox box = Kit().Layout(true, node);

        // The space after scripts comes before them, and both end at the base.
        Assert.AreEqual(0.5f, Glyph(box, B).X, Tolerance);
        Assert.AreEqual(0.5f + 3.68f - 3.04f, Flatten(box).Single(static item => item.Glyph == A && item.FontSize < 9).X, Tolerance);
        Assert.AreEqual(0.5f + 3.68f, Flatten(box).Single(static item => item.Glyph == A && item.FontSize > 9).X, Tolerance);
    }

    [TestMethod]
    public void EmptyScripts_LeaveTheBase()
    {
        AssertExtent(3.8f, 5.2f, 0.4f, Kit().Layout(true, With(new MathSubSuperscript(), (static s => s.Base, Run("a")))));
    }

    private static MathSuperscript Sup()
    {
        return With(new MathSuperscript(), (static s => s.Base, Run("a")), (static s => s.Superscript, Run("b")));
    }

    private static MathSubSuperscript SubSup()
    {
        return With(new MathSubSuperscript(), (static s => s.Base, Run("a")), (static s => s.Subscript, Run("b")), (static s => s.Superscript, Run("b")));
    }

    private static MathLayoutTestKit Kit(Action<MathLayoutTestKit>? change = null, MathLayoutCalibration? calibration = null)
    {
        var kit = new MathLayoutTestKit
        {
            Calibration = calibration ?? MathLayoutCalibration.PowerPoint,
            Constants =
            {
                [MathConstant.SubscriptShiftDown] = 200,
                [MathConstant.SubscriptTopMax] = 300,
                [MathConstant.SuperscriptShiftUp] = 400,
                [MathConstant.SuperscriptShiftUpCramped] = 300,
                [MathConstant.SuperscriptBottomMin] = 100,
                [MathConstant.SuperscriptBottomMaxWithSubscript] = 350,
                [MathConstant.SubSuperscriptGapMin] = 150,
                [MathConstant.SpaceAfterScript] = 50,
            },
        };
        change?.Invoke(kit);
        return kit;
    }
}
