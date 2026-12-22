// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// T19.16.01: matrices (chapter 19 section 6.6.5). A line of the font is 10 high at 10 pt, and rows of b are 6.4 high and 0.8 deep.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-191")]
public sealed class MatrixLayoutTests
{
    /// <summary>
    /// Columns of 4.6, one em apart, with centered cells; the baselines are a line apart. The rows are 17.2 high and their middle is on the axis (2.5):
    /// the first baseline is (6.4 - 10.8) / 2 - 2.5 from that of the equation.
    /// </summary>
    [TestMethod]
    public void Cells_AreCenteredInTheirColumns()
    {
        MathLayoutBox box = Kit().Layout(true, Matrix());

        AssertAt(0.4f, -4.7f, Glyph(box, A, 0), "a");
        AssertAt(4.6f + 10, -4.7f, Flatten(box).Where(static item => item.Glyph == B).MaxBy(static item => item.X), "b, first row");
        AssertAt(0, 5.3f, Flatten(box).Where(static item => item.Glyph == B).MinBy(static item => item.X), "b, second row");
        AssertExtent(4.6f + 10 + 4.6f, 4.7f + 6.4f, 5.3f + 0.8f, box);
    }

    [TestMethod]
    [DataRow(MathVerticalAlignment.Top, 0f)]
    [DataRow(MathVerticalAlignment.Bottom, -10f)]
    public void BaseJustification_ChoosesTheRowOnTheBaseline(MathVerticalAlignment alignment, float first)
    {
        MathMatrix matrix = Matrix();
        matrix.BaseJustification = alignment;

        Assert.AreEqual(first, Glyph(Kit().Layout(true, matrix), A, 0).Y, Tolerance);
    }

    /// <summary>PowerPoint ignores the spacing rules and the column alignment that the file declares.</summary>
    [TestMethod]
    [DataRow(true, 0.4f, 14.6f, 10f)]
    [DataRow(false, 0.8f, 24.6f, 30f)]
    public void DeclaredSpacingAndAlignment_ApplyInTheStandardLayout(bool isPowerPoint, float firstCell, float secondColumn, float pitch)
    {
        MathMatrix matrix = Matrix();
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Right);
        matrix.RowSpacingRule = MathSpacingRule.Exactly;
        matrix.RowSpacing = 600;
        matrix.ColumnGapRule = MathSpacingRule.Exactly;
        matrix.ColumnGap = 400;

        MathLayoutBox box = Kit(isPowerPoint ? null : MathLayoutCalibration.Standard).Layout(true, matrix);

        List<Drawn> drawn = Flatten(box);
        Assert.AreEqual(firstCell, drawn.Where(static item => item.Glyph == A).Min(static item => item.X), Tolerance);
        Assert.AreEqual(secondColumn, drawn.Where(static item => item.Glyph == B).Max(static item => item.X), Tolerance);
        Assert.AreEqual(pitch, drawn.Max(static item => item.Y) - drawn.Min(static item => item.Y), Tolerance);
    }

    /// <summary>A row of fractions is as far down as their ascent, the gap and the descent above need.</summary>
    [TestMethod]
    public void TallRows_KeepTheGap()
    {
        var matrix = new MathMatrix(2, 1) { BaseJustification = MathVerticalAlignment.Top };
        matrix[0, 0].Add(Run("b"));
        matrix[1, 0].Add(Fraction(Run("b"), Run("b")));
        MathLayoutTestKit kit = Kit();
        kit.Constants[MathConstant.FractionNumeratorDisplayStyleShiftUp] = 800;

        MathLayoutBox box = kit.Layout(true, matrix);

        // Descent 0.8, gap 1, and the numerator: 8 up and 6.4 high; its baseline is 8 above that of the row.
        Assert.AreEqual(0.8f + 1 + 8 + 6.4f - 8, Glyph(box, B, 1).Y, Tolerance);
    }

    [TestMethod]
    public void EmptyCells_TakeTheRoomOfTheirPlaceholderOnly()
    {
        var matrix = new MathMatrix(1, 2);
        matrix[0, 0].Add(Run("a"));
        MathLayoutTestKit kit = Kit();
        kit.Characters[0x2B1A] = 2;

        Assert.AreEqual(3.8f + 10 + 3.4f, kit.Layout(true, matrix).Width, Tolerance);
        matrix.HidePlaceholders = true;
        MathLayoutBox box = kit.Layout(true, matrix);
        Assert.AreEqual(3.8f + 10, box.Width, Tolerance);
        Assert.HasCount(1, Flatten(box));
    }

    private static MathMatrix Matrix()
    {
        var matrix = new MathMatrix(2, 2);
        matrix[0, 0].Add(Run("a"));
        matrix[0, 1].Add(Run("b"));
        matrix[1, 0].Add(Run("b"));
        matrix[1, 1].Add(Run("a"));
        return matrix;
    }

    private static MathLayoutTestKit Kit(MathLayoutCalibration? calibration = null)
    {
        return new MathLayoutTestKit
        {
            Calibration = calibration ?? MathLayoutCalibration.PowerPoint,
            Constants = { [MathConstant.AxisHeight] = 250, [MathConstant.StackDisplayStyleGapMin] = 100 },
        };
    }
}
