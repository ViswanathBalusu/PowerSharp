// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.16.02: equation arrays (chapter 19 section 6.6.5): rows on their alignment points.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-191")]
public sealed class EquationArrayLayoutTests
{
    [TestMethod]
    public void RowsWithoutPoints_AreCentered()
    {
        MathLayoutBox box = new MathLayoutTestKit().Layout(true, Array("a", "ab"));

        Assert.AreEqual(4.6f / 2, Glyph(box, A, 0).X, Tolerance);
        Assert.AreEqual(0, Glyph(box, A, 1).X, Tolerance);
        Assert.AreEqual(10, Glyph(box, A, 1).Y - Glyph(box, A, 0).Y, Tolerance);
    }

    /// <summary>The first parts end at the point (at 8.4) and the second begin there; the marks are not drawn.</summary>
    [TestMethod]
    public void AlignmentMarks_StandUnderOneAnother()
    {
        MathLayoutBox box = new MathLayoutTestKit().Layout(true, Array("a&b", "ab&a"));

        List<Drawn> drawn = Flatten(box);
        CollectionAssert.AreEqual(new[] { A, B, A, B, A }, drawn.Select(static item => item.Glyph).ToArray());
        float[] expected = [8.4f - 3.8f, 8.4f, 0, 3.8f, 8.4f];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], drawn[i].X, Tolerance, "glyph " + i);
        }

        Assert.AreEqual(8.4f + 4.6f, box.Width, Tolerance);
    }

    /// <summary>The space of the operator after the point stays before the point, so the operators align.</summary>
    [TestMethod]
    public void OperatorsAfterPoints_Align()
    {
        MathLayoutBox box = new MathLayoutTestKit().Layout(true, Array("a&+b", "ab&+b"));

        Assert.AreEqual(8.4f + Medium, Glyph(box, Plus, 0).X, Tolerance);
        Assert.AreEqual(8.4f + Medium, Glyph(box, Plus, 1).X, Tolerance);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MarkedRuns_AlignInTheStandardLayoutOnly(bool isPowerPoint)
    {
        var array = new MathEquationArray();
        while (array.Rows.Count < 2)
        {
            array.InsertRow(array.Rows.Count);
        }

        array.Rows[0].Add(Run("a"));
        array.Rows[0].Add(Marked("b"));
        array.Rows[1].Add(Run("ab"));
        array.Rows[1].Add(Marked("b"));

        MathLayoutBox box = new MathLayoutTestKit { Calibration = isPowerPoint ? MathLayoutCalibration.PowerPoint : MathLayoutCalibration.Standard }.Layout(true, array);

        Assert.AreEqual(isPowerPoint ? 2.3f : 4.6f, Glyph(box, A, 0).X, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-194")]
    public void ManyMarks_AreLimited()
    {
        MathLayoutBox box = new MathLayoutTestKit().Layout(true, Array(string.Concat(Enumerable.Repeat("a&", 2000)) + "a"));

        Assert.HasCount(2001, Flatten(box));
    }

    private static MathRun Marked(string text)
    {
        var run = new MathRun(text);
        run.Properties.AlignmentPoint = true;
        return run;
    }

    private static MathEquationArray Array(params string[] rows)
    {
        var array = new MathEquationArray();
        while (array.Rows.Count < rows.Length)
        {
            array.InsertRow(array.Rows.Count);
        }

        for (int i = 0; i < rows.Length; i++)
        {
            array.Rows[i].Add(Run(rows[i]));
        }

        return array;
    }
}
