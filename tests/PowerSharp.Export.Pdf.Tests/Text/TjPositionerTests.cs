// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using System;
using System.Linq;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.10.01: the positions of glyphs in <c>TJ</c> arrays, read back with the widths of the file.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TjPositionerTests
{
    [TestMethod]
    [Requirement("FR-PDF-203")]
    public void NaturalAdvances_AreOneString()
    {
        // A and B are 600 wide, at size 10 that is 6 pt.
        Assert.Contains("BT\n/F1 10 Tf\n1 0 0 -1 50 100 Tm\n[<000100020001>] TJ\nET\n", Content([1, 2, 1], [6f, 6f, 6f]));
    }

    [TestMethod]
    [Requirement("FR-PDF-203")]
    public void Kerning_IsAnAdjustmentInThousandths()
    {
        // 0.5 pt to the left are 50 thousandths of 10 pt; the pen follows, so the next glyph needs none.
        Assert.Contains("[<0001>50<00020001>] TJ", Content([1, 2, 1], [5.5f, 6f, 6f]));
        Assert.Contains("[<0001>-25<0002>] TJ", Content([1, 2], [6.25f, 6f]));
    }

    [TestMethod]
    public void NegativeAdvance_MovesBack()
    {
        // The pen is at 6 and the next glyph at -6: 12 pt back.
        Assert.Contains("[<0001>1200<0002>] TJ", Content([1, 2], [-6f, 6f]));
    }

    [TestMethod]
    public void DistanceThatTheAdjustmentCannotHold_StartsANewMatrix()
    {
        string content = Content([1, 2], [400f, 6f]);
        Assert.Contains("50 100 Tm\n[<0001>] TJ\n1 0 0 -1 450 100 Tm\n[<0002>] TJ", content);
    }

    [TestMethod]
    [Requirement("RR-PDF-005")]
    public void JustifiedRunOfTenThousandGlyphs_StaysWithinTheBound()
    {
        // Advances that no three-decimal adjustment meets exactly, as justification makes them.
        var random = new Random(27);
        uint[] glyphs = [.. Enumerable.Range(0, 10_000).Select(_ => (uint)random.Next(1, 5))];
        float[] advances = [.. glyphs.Select(_ => 5.7f + (float)random.NextDouble())];
        GlyphRun run = TextFiles.Run(glyphs, new string('A', glyphs.Length), advances);
        PageText page = TextFiles.Extract(TextFiles.Write(TextFiles.Page(run)));

        Assert.HasCount(glyphs.Length, page.Codes);
        double x = 50;
        for (int i = 0; i < glyphs.Length; i++)
        {
            Assert.AreEqual((int)glyphs[i], page.Codes[i].Code);
            Assert.AreEqual(x, page.Codes[i].X, 0.001 * run.EmSize, "Glyph " + i);
            Assert.AreEqual(TextFiles.PageSize.Height - 100, page.Codes[i].Y, 1e-4);
            x += advances[i];
        }
    }

    [TestMethod]
    public void Positioner_KeepsThePenAtWhatTheFileSays()
    {
        var positioner = new TjPositioner(10, 0);
        positioner.Show(0, 600);
        Assert.AreEqual(0, positioner.GetAdjustment(6.004));
        double adjustment = positioner.GetAdjustment(6.0123456);
        Assert.AreEqual(-1.235, adjustment);
        positioner.Show(adjustment, 600);
        Assert.AreEqual(12.01235, positioner.Pen, 1e-9);
    }

    private static string Content(uint[] glyphs, float[] advances)
    {
        return TextFiles.Content(TextFiles.Write(TextFiles.Page(TextFiles.Run(glyphs, new string('A', glyphs.Length), advances))));
    }
}
