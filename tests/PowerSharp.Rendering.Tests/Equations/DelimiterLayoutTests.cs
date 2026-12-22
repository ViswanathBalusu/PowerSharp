// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.15.02: delimiters that grow with their content (chapter 19 sections 6.6.4 and 6.6.6).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-185")]
public sealed class DelimiterLayoutTests
{
    /// <summary>
    /// The content is a at twice the size: 10.4 up and 0.8 down. Around the axis (2.5) that is 7.9 above and 3.3 below, so the delimiter would have to cover
    /// 15.8 and only has to in low content; here it covers 11.2 less 1.55, for which the form of 9.8 is enough. The axis divides that form like the content.
    /// </summary>
    [TestMethod]
    public void PowerPoint_DividesTheFormLikeTheContent()
    {
        MathLayoutTestKit kit = Kit(MathLayoutCalibration.PowerPoint with { SymmetricDelimiterMaxEm = 1 });
        kit.Vertical[1] = [(1, 440), (12, 980)];
        MathLayoutBox box = kit.Layout(true, Delimiter(Large("a")));

        // Glyph 12 is drawn 7.6 up and 1.2 down: its middle is 3.2 above its baseline.
        float middle = 2.5f + (8.8f * (7.9f - 3.3f) / (2 * 11.2f));
        AssertAt(0, 3.2f - middle, Glyph(box, 12, 0), "begin");
        AssertAt(5.4f, 0, Glyph(box, A), "content");
        AssertAt(5.4f + 7.6f, 3.2f - middle, Glyph(box, 12, 1), "end");
    }

    /// <summary>
    /// The symmetric height of a at 13 pt is 2 * (6.76 - 2.5) = 8.52, and that of a at 12 pt 7.48: less 1.55 the form of 6.4 covers the second only. The
    /// height of the first, 7.28, would be covered too, which decides when low content does not have to be symmetric.
    /// </summary>
    [TestMethod]
    [DataRow(12f, 1.85f, 6)]
    [DataRow(13f, 1.85f, 12)]
    [DataRow(13f, 0.5f, 6)]
    public void LowContent_IsCoveredEvenlyAroundTheAxis(float size, float symmetricMax, int expected)
    {
        MathLayoutTestKit kit = Kit(MathLayoutCalibration.PowerPoint with { SymmetricDelimiterMaxEm = symmetricMax });

        Assert.AreEqual(expected, Flatten(kit.Layout(true, Delimiter(Large("a", size))))[0].Glyph);
    }

    [TestMethod]
    public void Standard_IsSymmetricAroundTheAxis()
    {
        MathLayoutBox box = Kit(MathLayoutCalibration.Standard).Layout(true, Delimiter(Run("a")));

        Assert.AreEqual(2.6f - 2.5f, Glyph(box, 6).Y, Tolerance);
    }

    [TestMethod]
    public void WithoutGrow_KeepsTheCharacter()
    {
        MathDelimiter node = Delimiter(Run("a"));
        node.Grow = false;

        Assert.AreEqual(2.1f - 2.5f, Glyph(Kit().Layout(true, node), 1).Y, Tolerance);
    }

    /// <summary>A delimiter without a partner is higher than a structure in it: 6.4 is not enough for 5.6 and a tenth of an em.</summary>
    [TestMethod]
    [DataRow("{", "", true, 12)]
    [DataRow("(", "", true, 12)]
    [DataRow("(", ")", true, 1)]
    [DataRow("(", "", false, 1)]
    public void OneSidedDelimiters_AreTaller(string begin, string end, bool isStructure, int expected)
    {
        MathDelimiter node = Delimiter(isStructure ? With(new MathBox(), (static b => b.Base, Run("a"))) : Run("a"));
        node.BeginCharacter = begin;
        node.EndCharacter = end;

        Assert.AreEqual(expected, Flatten(Kit().Layout(true, node))[0].Glyph);
    }

    [TestMethod]
    public void EmptyCharacters_DrawNothing()
    {
        MathDelimiter node = Delimiter(Run("a"));
        node.BeginCharacter = string.Empty;
        node.EndCharacter = string.Empty;

        AssertExtent(3.8f, 5.2f, 0.4f, Kit().Layout(true, node));
    }

    [TestMethod]
    public void Separators_StandBetweenTheArguments()
    {
        MathDelimiter node = Delimiter(Run("a"));
        node.AddArgument().Add(Run("a"));
        node.AddArgument().Add(Run("a"));

        MathLayoutBox box = Kit().Layout(true, node);

        // Glyph 5 is the bar: 4 wide, without a taller form.
        Assert.AreEqual(3.2f + 3.8f, Glyph(box, 5, 0).X, Tolerance);
        Assert.AreEqual(3.2f + 3.8f + 4 + 3.8f, Glyph(box, 5, 1).X, Tolerance);
    }

    /// <summary>With separators PowerPoint sets the arguments in text style at full size.</summary>
    [TestMethod]
    public void SeparatedFractions_AreInTextStyle()
    {
        MathLayoutTestKit kit = Kit();
        kit.Constants[MathConstant.FractionNumeratorDisplayStyleShiftUp] = 900;
        kit.Constants[MathConstant.FractionNumeratorShiftUp] = 700;
        MathDelimiter one = Delimiter(Fraction(Run("a"), Run("a")));
        MathDelimiter two = Delimiter(Fraction(Run("a"), Run("a")));
        two.AddArgument().Add(Run("b"));

        Assert.AreEqual(-9, Glyph(kit.Layout(true, one), A).Y, Tolerance);
        Assert.AreEqual(-7, Glyph(kit.Layout(true, two), A).Y, Tolerance);
        Assert.AreEqual(Size, Glyph(kit.Layout(true, two), A).FontSize, Tolerance);
    }

    private static MathRun Large(string text, float size = 20)
    {
        MathRun run = Run(text);
        run.GetOrCreateDrawingProperties().Size = Length.FromPoints(size);
        return run;
    }

    private static MathDelimiter Delimiter(MathNode content)
    {
        var node = new MathDelimiter();
        node.Arguments[0].Add(content);
        node.ControlProperties!.Size = Length.FromPoints(Size);
        return node;
    }

    private static MathLayoutTestKit Kit(MathLayoutCalibration? calibration = null)
    {
        return new MathLayoutTestKit
        {
            Calibration = calibration ?? MathLayoutCalibration.PowerPoint,
            Characters = { ['('] = 1, [')'] = 1, ['{'] = 1, ['|'] = 5 },
            Vertical = { [1] = [(1, 440), (6, 640), (12, 880)], [5] = [(5, 600)] },
            Constants = { [MathConstant.AxisHeight] = 250 },
        };
    }
}
