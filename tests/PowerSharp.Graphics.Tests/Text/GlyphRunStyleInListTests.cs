// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Text;

/// <summary>
/// The synthetic style of a glyph run in the display list (T03.07.07, FR-DLS-063): the builder keeps it and interns runs by it, the debug
/// text writes it as the clauses <c>bold</c> and <c>oblique</c> of docs/formats/psdl-text.md section 5.9 and reads it back, the structural
/// comparer and the content hash see it. The binary format and the bounds are covered by the tests of their own areas.
/// </summary>
/// <remarks>
/// The text form rounds every number to 1/4096, so the styles of these tests use values that are exact in it: 1/16 = 256/4096 and 1/4 =
/// 1024/4096.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-063")]
public sealed class GlyphRunStyleInListTests
{
    private const string Header = "psdl-text 1\npage Slide 0 \"\"\nsize 100 100\nbackground none\n";

    private static readonly SyntheticStyle s_style = new(0.0625f, 0.25f);

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private static GlyphRun Run(SyntheticStyle style = default, string text = "ab")
    {
        uint[] ids = [1u, 2u];
        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            10f,
            ids,
            GlyphPositions.FromAdvances([6f, 6f]),
            new PointF(50f, 60f),
            GlyphOrientation.Horizontal,
            0,
            null,
            text,
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)],
            new VerticalGlyphForm[2],
            style);
    }

    private static DisplayList ListOf(params GlyphRun[] runs)
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        foreach (GlyphRun run in runs)
        {
            builder.DrawGlyphRun(builder.AddGlyphRun(run), red);
        }

        return builder.Build();
    }

    private static string[] BlockOf(string text)
    {
        string[] lines = text.Split('\n');
        int start = Array.FindIndex(lines, static line => line.Contains("GlyphRun {", StringComparison.Ordinal));
        int end = Array.FindIndex(lines, start, static line => line.Trim() == "}");
        return [.. lines[(start + 1)..end].Select(static line => line.Trim())];
    }

    private sealed class Faces : IFontFaceResolver
    {
        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            return identity.Equals(BoxGlyphFontFace.Default.Identity) ? BoxGlyphFontFace.Default : null;
        }
    }

    [TestMethod]
    public void TheBuilder_InternsRunsByTheirStyleToo()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));

        GlyphRunId plain = builder.AddGlyphRun(Run());
        GlyphRunId bold = builder.AddGlyphRun(Run(new SyntheticStyle(0.0625f, 0f)));
        GlyphRunId oblique = builder.AddGlyphRun(Run(new SyntheticStyle(0f, 0.25f)));
        GlyphRunId both = builder.AddGlyphRun(Run(s_style));

        Assert.AreEqual(plain, builder.AddGlyphRun(Run()));
        Assert.AreEqual(both, builder.AddGlyphRun(Run(new SyntheticStyle(0.0625f, 0.25f))));
        Assert.AreEqual(4, new[] { plain, bold, oblique, both }.Distinct().Count());
    }

    [TestMethod]
    public void TheBuilder_KeepsTheStyleOfTheRunInTheList()
    {
        DisplayList list = ListOf(Run(s_style));

        var run = (GlyphRun)list.Resources[new GlyphRunId(0)];

        Assert.AreEqual(s_style, run.SyntheticStyle);
    }

    [TestMethod]
    public void TheText_WritesBoldAndObliqueBetweenTheLanguageAndTheText_OnlyWhenTheyAreNotZero()
    {
        string plain = DisplayListTextWriter.ToText(ListOf(Run()));
        string styled = DisplayListTextWriter.ToText(ListOf(Run(s_style)));
        string boldOnly = DisplayListTextWriter.ToText(ListOf(Run(new SyntheticStyle(0.0625f, 0f))));
        string obliqueOnly = DisplayListTextWriter.ToText(ListOf(Run(new SyntheticStyle(0f, 0.25f))));

        Assert.IsFalse(plain.Contains("bold", StringComparison.Ordinal) || plain.Contains("oblique", StringComparison.Ordinal));
        Assert.AreEqual("face face1|em 10|origin (50 60)|bold 0.0625|oblique 0.25|text \"ab\"|glyph 1 6 (0 0) 0 1|glyph 2 6 (0 0) 1 1", string.Join('|', BlockOf(styled)));
        Assert.AreEqual("face face1|em 10|origin (50 60)|bold 0.0625|text \"ab\"|glyph 1 6 (0 0) 0 1|glyph 2 6 (0 0) 1 1", string.Join('|', BlockOf(boldOnly)));
        Assert.AreEqual("face face1|em 10|origin (50 60)|oblique 0.25|text \"ab\"|glyph 1 6 (0 0) 0 1|glyph 2 6 (0 0) 1 1", string.Join('|', BlockOf(obliqueOnly)));
    }

    [TestMethod]
    public void TheText_LeavesOutAStyleThatRoundsToZero()
    {
        // 0.0001 rounds to 0 in 1/4096: the clause is a default and is omitted, so that the text is the one that it reads back to.
        string text = DisplayListTextWriter.ToText(ListOf(Run(new SyntheticStyle(0.0001f, 0.0001f))));

        Assert.IsFalse(text.Contains("bold", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("oblique", StringComparison.Ordinal));
        Assert.AreEqual(text, DisplayListTextWriter.ToText(DisplayListTextReader.Read(text, new Faces())));
    }

    [TestMethod]
    public void TheText_RoundTripsTheStyle()
    {
        DisplayList list = ListOf(Run(), Run(s_style), Run(new SyntheticStyle(0.125f, -0.5f), "cd"));
        string text = DisplayListTextWriter.ToText(list);

        DisplayList read = DisplayListTextReader.Read(text, new Faces());

        Assert.AreEqual(3, read.Resources.GlyphRunCount);
        Assert.AreEqual(SyntheticStyle.None, ((GlyphRun)read.Resources[new GlyphRunId(0)]).SyntheticStyle);
        Assert.AreEqual(s_style, ((GlyphRun)read.Resources[new GlyphRunId(1)]).SyntheticStyle);
        Assert.AreEqual(new SyntheticStyle(0.125f, -0.5f), ((GlyphRun)read.Resources[new GlyphRunId(2)]).SyntheticStyle);
        Assert.AreEqual(text, DisplayListTextWriter.ToText(read));
        Assert.IsNull(DisplayListComparer.FindFirstDifference(list, read));
        Assert.AreEqual(list.ContentHash, read.ContentHash);
    }

    [TestMethod]
    public void TheTextReader_AcceptsTheClausesInAnyOrder_AndRestatedZeros()
    {
        string text = DisplayListTextWriter.ToText(ListOf(Run(s_style)));
        string reordered = text.Replace("bold 0.0625\n  oblique 0.25\n", "oblique 0.25\n  bold 0.0625\n", StringComparison.Ordinal);
        Assert.AreNotEqual(text, reordered);
        string restated = DisplayListTextWriter.ToText(ListOf(Run())).Replace("text \"ab\"", "oblique 0\n  bold 0\n  text \"ab\"", StringComparison.Ordinal);

        Assert.AreEqual(s_style, ((GlyphRun)DisplayListTextReader.Read(reordered, new Faces()).Resources[new GlyphRunId(0)]).SyntheticStyle);
        Assert.AreEqual(SyntheticStyle.None, ((GlyphRun)DisplayListTextReader.Read(restated, new Faces()).Resources[new GlyphRunId(0)]).SyntheticStyle);
    }

    [TestMethod]
    [DataRow("bold -0.5", "bold")]
    [DataRow("oblique 1.6", "oblique")]
    [DataRow("oblique -2", "oblique")]
    public void TheTextReader_RejectsAStyleOutOfRange_AtItsNumber(string clause, string keyword)
    {
        string text = DisplayListTextWriter.ToText(ListOf(Run())).Replace("text \"ab\"", clause + "\n  text \"ab\"", StringComparison.Ordinal);

        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(() => DisplayListTextReader.Read(text, new Faces()));

        string line = text.Split('\n')[error.Line - 1];
        Assert.IsTrue(line.Trim().StartsWith(keyword, StringComparison.Ordinal), error.Message);
        Assert.AreEqual(line.IndexOf(clause[(keyword.Length + 1)..], StringComparison.Ordinal) + 1, error.Column, error.Message);
    }

    [TestMethod]
    public void TheTextReader_RejectsAClauseGivenTwice()
    {
        string text = DisplayListTextWriter.ToText(ListOf(Run(s_style))).Replace("text \"ab\"", "bold 0.125\n  text \"ab\"", StringComparison.Ordinal);

        DisplayListTextException error = Assert.ThrowsExactly<DisplayListTextException>(() => DisplayListTextReader.Read(text, new Faces()));

        Assert.IsTrue(error.Message.Contains("bold", StringComparison.Ordinal), error.Message);
        Assert.IsTrue(text.Split('\n')[error.Line - 1].Trim().StartsWith("bold 0.125", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheComparer_ReportsADifferenceInTheStyle()
    {
        DisplayList plain = ListOf(Run());

        DisplayListDifference? bold = DisplayListComparer.FindFirstDifference(plain, ListOf(Run(new SyntheticStyle(0.0625f, 0f))));
        DisplayListDifference? oblique = DisplayListComparer.FindFirstDifference(plain, ListOf(Run(new SyntheticStyle(0f, 0.25f))));

        Assert.IsNotNull(bold);
        Assert.AreEqual("glyphRun.boldWidth", bold.Field);
        Assert.AreEqual("0", bold.LeftValue);
        Assert.AreEqual("0.0625", bold.RightValue);
        Assert.IsNotNull(oblique);
        Assert.AreEqual("glyphRun.obliqueAngle", oblique.Field);
        Assert.AreEqual("0.25", oblique.RightValue);
        Assert.IsNull(DisplayListComparer.FindFirstDifference(ListOf(Run(s_style)), ListOf(Run(new SyntheticStyle(0.0625f, 0.25f)))));
    }

    [TestMethod]
    public void TheContentHash_DependsOnTheStyle()
    {
        UInt128 plain = ListOf(Run()).ContentHash;
        UInt128 styled = ListOf(Run(s_style)).ContentHash;

        Assert.AreNotEqual(plain, styled);
        Assert.AreNotEqual(styled, ListOf(Run(new SyntheticStyle(0.0625f, 0f))).ContentHash);
        Assert.AreNotEqual(styled, ListOf(Run(new SyntheticStyle(0f, 0.25f))).ContentHash);
        Assert.AreEqual(styled, ListOf(Run(new SyntheticStyle(0.0625f, 0.25f))).ContentHash);
    }
}
