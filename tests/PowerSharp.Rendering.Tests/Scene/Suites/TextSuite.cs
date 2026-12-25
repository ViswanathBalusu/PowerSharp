// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// The texts of shapes (T24.25.05, TR-SCN-007, spec 24 sections 6.2, 6.6 and 6.20): snapshots, and next to them where the specification puts the text. The snapshots
/// of the underlines belong to <see cref="Text.DecorationEmitterTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-007")]
public sealed class TextSuite
{
    private const double Tolerance = 0.01;

    // The insets of the schema. A line of 20 points is 1.2 × 20 = 24 high, which the ascent and the descent of Noto Sans, 1.069 and 0.293 of the size, share in
    // proportion (spec 12 section 6.11.2).
    private const float Side = 7.2f;
    private const float Top = 3.6f;
    private const float FontHeight = 20 * (1.069f + 0.293f);
    private const float Ascent = 24 * 20 * 1.069f / FontHeight;
    private const float Descent = 24 - Ascent;

    [TestMethod]
    [Requirement("TR-SCN-001")]
    public void Group_MatchesItsSnapshots()
    {
        SuiteRunner.Run("text");
    }

    /// <summary>
    /// The post table of Noto Sans puts the top of an underline 0.1 of the size below the baseline and makes it 0.05 thick, which are 2 points and 1 point here. The
    /// expected values are the number of lines, 0 for dashes, the first dash, the gap after it, and the height and the top of the whole, by the table of spec 12 section 6.15.1,
    /// where the double line goes from one thickness above to one below the top of a single line.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-138")]
    [DataRow(TextUnderline.Single, 1, null, null, 1.0, 2.0)]
    [DataRow(TextUnderline.Double, 2, null, null, 2.0, 1.0)]
    [DataRow(TextUnderline.Heavy, 1, null, null, 1.5, 1.0)]
    [DataRow(TextUnderline.Dotted, 0, 1.0, 1.0, 1.0, 2.0)]
    [DataRow(TextUnderline.DottedHeavy, 0, 1.0, 1.0, 1.5, 1.0)]
    [DataRow(TextUnderline.Dash, 0, 3.0, 2.0, 1.0, 2.0)]
    [DataRow(TextUnderline.DashLong, 0, 7.0, 4.0, 1.0, 2.0)]
    [DataRow(TextUnderline.DotDash, 0, 3.0, 2.0, 1.0, 2.0)]
    [DataRow(TextUnderline.DotDotDash, 0, 3.0, 2.0, 1.0, 2.0)]
    [DataRow(TextUnderline.Words, 2, null, null, 1.0, 2.0)]
    public void Underline_HasTheLinesOfItsStyle(TextUnderline style, int lines, double? dash, double? gap, double? height, double? top)
    {
        using SuitePage page = Draw("aaaa bbbb", format => format.Underline = style);
        DrawnCommand line = page.Drawn.Single(static command => command.Opcode == Opcode.FillPath);
        Vector2 baseline = page.Drawn.Single(static command => command.Opcode == Opcode.DrawGlyphRun).Origin;

        RectangleF[] parts = GetParts(line);

        if (lines > 0)
        {
            Assert.HasCount(lines, parts);
        }

        if (dash is { } length)
        {
            Assert.AreEqual(length, parts[0].Width, Tolerance);
            Assert.AreEqual(gap!.Value, parts[1].Left - parts[0].Right, Tolerance);
        }

        if (style == TextUnderline.Double)
        {
            Assert.AreEqual((0.5, 0.5), (Math.Round(parts[0].Height, 2), Math.Round(parts[1].Height, 2)));
        }

        Assert.AreEqual(baseline.X, line.Bounds.Left, Tolerance);
        if (height is { } expectedHeight)
        {
            Assert.AreEqual(expectedHeight, line.Bounds.Height, Tolerance);
        }

        if (top is { } expectedTop)
        {
            Assert.AreEqual(expectedTop, line.Bounds.Top - baseline.Y, Tolerance);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-137")]
    [Requirement("FR-SCN-139")]
    [Requirement("FR-SCN-140")]
    public void Decorations_LieBehindOrAboveTheirText()
    {
        using SuitePage page = SuiteRunner.Open("text", "Decorations");

        // Strikethroughs cross the lower half of the letters, one bar or two.
        foreach ((string name, int bars) in new[] { ("strike", 1), ("doubleStrike", 2) })
        {
            DrawnCommand[] drawn = page.Of(name);
            Assert.AreEqual("DrawGlyphRun FillPath", Order(drawn), name);
            Assert.HasCount(bars, GetParts(drawn[1]), name);
            double above = drawn[0].Origin.Y - (drawn[1].Bounds.Top + (drawn[1].Bounds.Height / 2));
            Assert.IsTrue(above is > 4 and < 8, $"{name} {above}");
        }

        // The highlight lies below the glyphs, ends at the descent of the line and is as high as the font (spec 12 section 6.15.2).
        DrawnCommand[] highlight = page.Of("highlight");
        Assert.AreEqual("FillPath DrawGlyphRun", Order(highlight));
        Assert.AreEqual("FFFF00", highlight[0].Color);
        Assert.AreEqual(highlight[1].Origin.X, highlight[0].Bounds.Left, Tolerance);
        Assert.AreEqual(highlight[1].Origin.Y + Descent - FontHeight, highlight[0].Bounds.Top, Tolerance);
        Assert.AreEqual(highlight[1].Origin.Y + Descent, highlight[0].Bounds.Bottom, Tolerance);

        // The underline has a fill and a line of its own, not the paint of the text.
        DrawnCommand[] painted = page.Of("ownPaints");
        Assert.AreEqual("DrawGlyphRun FillPath StrokePath", Order(painted));
        Assert.AreEqual(("000000", "00FF00", "0000FF", 2f), (painted[0].Color, painted[1].Color, painted[2].Color, painted[2].Stroke!.Width));
    }

    /// <summary>The bullet starts at the inset and the text behind the margin of 30 points. A picture is 11/16 of the text size high and stands on the baseline.</summary>
    [TestMethod]
    [Requirement("FR-SCN-141")]
    public void Bullets_StandBeforeTheText()
    {
        using SuitePage page = SuiteRunner.Open("text", "Bullets");

        DrawnCommand[] character = page.Of("character");
        Assert.AreEqual("\u2022 Hi", string.Join(' ', character.Select(static command => command.Run!.SourceText)));
        Assert.AreEqual(("FF0000", 10f), (character[0].Color, character[0].Run!.EmSize));
        AssertPoint(50 + Side, 50 + Top + Ascent, character[0].Origin);
        AssertPoint(50 + Side + 30, 50 + Top + Ascent, character[1].Origin);

        DrawnCommand[] picture = page.Of("picture");
        Assert.AreEqual("DrawImage DrawGlyphRun", Order(picture));
        Assert.AreEqual(200 + Side, picture[0].Bounds.Left, Tolerance);
        Assert.AreEqual(50 + Top + Ascent, picture[0].Bounds.Bottom, Tolerance);
        Assert.AreEqual((27.5, 13.75), (Math.Round(picture[0].Bounds.Width, 3), Math.Round(picture[0].Bounds.Height, 3)));
    }

    /// <summary>A deeper level does not interrupt the numbers of the level above it, another kind of number on the same level does.</summary>
    [TestMethod]
    [Requirement("FR-SCN-141")]
    public void Numbers_CountOnTheirLevel()
    {
        using SuitePage page = SuiteRunner.Open("text", "Numbers");

        Assert.AreEqual("3. a A) b 4. c (i) d (ii) e", string.Join(' ', page.Of("numbers").Select(static command => command.Run!.SourceText)));
    }

    /// <summary>
    /// Boxes of 100 by 50 points. The text of a turned shape turns, that of a mirrored one does not mirror, that of one upside down turns by 180°, and <c>upright</c>
    /// leaves the text upright in the rectangle of 50 by 100 on the page. Vertical text keeps the insets on the sides of the shape.
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-131")]
    [Requirement("FR-SCN-132")]
    [Requirement("TR-SCN-004")]
    public void Frames_TurnButNeverMirror()
    {
        using SuitePage page = SuiteRunner.Open("text", "Frames");

        // From the middle of a box to the first baseline of upright text.
        var start = new Vector2(Side - 50, Top + Ascent - 25);
        AssertText("plain", 0, new Vector2(100, 75) + start);
        AssertText("turned", 30, new Vector2(250, 75) + Turn(start, 30));
        AssertText("mirrored", 0, new Vector2(400, 75) + start);
        AssertText("upsideDown", 180, new Vector2(550, 75) - start);
        AssertText("upright", 0, new Vector2(700, 75) + new Vector2(Side - 25, Top + Ascent - 50));
        AssertText("turnedInTheShape", 45, new Vector2(100, 225) + Turn(start, 45));
        AssertText("down", 90, new Vector2(300 - Side - Ascent, 200 + Top));
        AssertText("up", 270, new Vector2(350 + Side + Ascent, 250 - Top));

        void AssertText(string name, double degrees, Vector2 origin)
        {
            DrawnCommand run = page.Of(name).Single();
            Assert.AreEqual(Math.Cos(degrees * Math.PI / 180), run.ToPage.M11, 1e-4, name);
            Assert.AreEqual(Math.Sin(degrees * Math.PI / 180), run.ToPage.M12, 1e-4, name);
            Assert.AreEqual(1, run.ToPage.GetDeterminant(), 1e-4, name);
            Assert.AreEqual(0, Vector2.Distance(origin, run.Origin), Tolerance, $"{name} {origin} {run.Origin}");
        }

        static Vector2 Turn(Vector2 offset, double degrees)
        {
            return Vector2.Transform(offset, Matrix3x2.CreateRotation((float)(degrees * Math.PI / 180)));
        }
    }

    /// <summary>How the second paragraph lies to the first: below it, or in the next column to the left or to the right.</summary>
    [TestMethod]
    [Requirement("FR-SCN-132")]
    [DataRow(VerticalTextKind.Horizontal, 0, 1)]
    [DataRow(VerticalTextKind.Vertical, -1, 0)]
    [DataRow(VerticalTextKind.Vertical270, 1, 0)]
    [DataRow(VerticalTextKind.EastAsianVertical, -1, 0)]
    [DataRow(VerticalTextKind.MongolianVertical, 1, 0)]
    [DataRow(VerticalTextKind.WordArtVertical, 1, 0)]
    [DataRow(VerticalTextKind.WordArtVerticalRtl, -1, 0)]
    public void Direction_DecidesWhereTheNextLineIs(VerticalTextKind kind, int right, int down)
    {
        using SuitePage page = SuiteRunner.Open("text", "Direction-" + kind);
        DrawnCommand[] runs = [.. page.Drawn.Where(static command => command.Opcode == Opcode.DrawGlyphRun)];
        Vector2 next = GetPlace(runs.Single(static run => run.Run!.SourceText!.EndsWith('b'))) - GetPlace(runs.Single(static run => run.Run!.SourceText!.EndsWith('a')));

        // The letters are not equally wide, which shows where they are centred.
        Assert.AreEqual(right, Math.Abs(next.X) > 2 ? Math.Sign(next.X) : 0, $"{next}");
        Assert.AreEqual(down, Math.Abs(next.Y) > 2 ? Math.Sign(next.Y) : 0, $"{next}");
        if (kind is not (VerticalTextKind.WordArtVertical or VerticalTextKind.WordArtVerticalRtl))
        {
            Assert.AreEqual(24, next.Length(), Tolerance);
        }
    }

    /// <summary>The box starts at 50; its two columns are (240 − 14.4 − 20) ÷ 2 = 102.8 wide and the first holds two paragraphs.</summary>
    [TestMethod]
    [Requirement("FR-SCN-133")]
    [DataRow("Columns", 57.2, 180)]
    [DataRow("Columns_RightToLeft", 180, 57.2)]
    public void Columns_StartWhereTheyShould(string fixture, double first, double second)
    {
        using SuitePage page = SuiteRunner.Open("text", fixture);
        DrawnCommand[] runs = page.Of("text");

        // 52.8 points hold two lines of 24.
        Assert.AreEqual("one two three", string.Join(' ', runs.Select(static run => run.Run!.SourceText)));
        AssertPoint(first, 50 + Top + Ascent, runs[0].Origin);
        AssertPoint(first, 50 + Top + Ascent + 24, runs[1].Origin);
        AssertPoint(second, 50 + Top + Ascent, runs[2].Origin);
    }

    /// <summary><c>clip</c> and <c>ellipsis</c> cut the text at the top and the bottom of its rectangle before the insets, at 50 and 110; <c>overflow</c> does not.</summary>
    [TestMethod]
    [Requirement("FR-SCN-134")]
    [Requirement("RR-SCN-018")]
    [DataRow(TextVerticalOverflow.Overflow, false, "seven")]
    [DataRow(TextVerticalOverflow.Clip, true, null)]
    [DataRow(TextVerticalOverflow.Ellipsis, true, "\u2026")]
    public void VerticalOverflow_CutsAtTheRectangle(TextVerticalOverflow overflow, bool isClipped, string? end)
    {
        using SuitePage page = SuiteRunner.Open("text", "Overflow-" + overflow);
        DrawnCommand[] runs = page.Of("text");

        foreach (DrawnCommand run in runs)
        {
            Assert.HasCount(isClipped ? 1 : 0, run.Clips);
            if (isClipped)
            {
                Assert.AreEqual((50.0, 110.0), (Math.Round(run.Clips[0].Top, 3), Math.Round(run.Clips[0].Bottom, 3)));
                Assert.IsTrue(run.Clips[0] is { Left: < 0, Right: > 960 }, "The sides are not cut.");
            }
        }

        if (end is not null)
        {
            Assert.IsTrue(runs[^1].Run!.SourceText!.TrimEnd().EndsWith(end, StringComparison.Ordinal), runs[^1].Run!.SourceText);
        }
    }

    [TestMethod]
    [Requirement("FR-SCN-134")]
    public void HorizontalOverflow_CutsAtTheSides()
    {
        using SuitePage page = SuiteRunner.Open("text", "Overflow-Horizontal");

        RectangleF clip = page.Of("clipped").Single().Clips.Single();
        Assert.AreEqual((50.0, 150.0), (Math.Round(clip.Left, 3), Math.Round(clip.Right, 3)));
        Assert.IsTrue(clip is { Top: < 0, Bottom: > 540 }, "The top and the bottom are not cut.");
        Assert.IsEmpty(page.Of("whole").Single().Clips);
    }

    /// <summary>The clock of the options shows 2024-01-15 and the first slide has the number 10.</summary>
    [TestMethod]
    [Requirement("FR-SCN-142")]
    [Requirement("FR-SCN-023")]
    public void Fields_ShowTheirValues()
    {
        using SuitePage page = SuiteRunner.Open("text", "Fields");

        Assert.AreEqual("11|1/15/2024|15.01.2024|cached", string.Join('|', page.Drawn.Select(static command => command.Run!.SourceText)));
        Assert.AreEqual("11", page.Page.DisplayList.Info.Label);
    }

    /// <summary>
    /// The markers with the text that is drawn directly after them. Finer levels cut the glyph runs, and Arabic letters come from the left to the right,
    /// so the last one is first. Every ideograph is a word (UAX #29).
    /// </summary>
    [TestMethod]
    [Requirement("FR-SCN-501")]
    [Requirement("FR-SCN-502")]
    [Requirement("FR-SCN-503")]
    [DataRow("Latin", ElementMarkerLevel.Shape, "[ab ][cd]")]
    [DataRow("Latin", ElementMarkerLevel.Paragraph, "para:0[ab ][cd]")]
    [DataRow("Latin", ElementMarkerLevel.Run, "para:0 run:0[ab ] run:1[cd]")]
    [DataRow("Latin", ElementMarkerLevel.Word, "para:0 run:0 0..2[ab][ ] run:1 3..5[cd]")]
    [DataRow("Latin", ElementMarkerLevel.Letter, "para:0 run:0 0..2 0..1[a] 1..2[b] 2..3[ ] run:1 3..5 3..4[c] 4..5[d]")]
    [DataRow("Bidi", ElementMarkerLevel.Shape, "[ab ][\u0633\u0644\u0627\u0645]")]
    [DataRow("Bidi", ElementMarkerLevel.Paragraph, "para:0[ab ][\u0633\u0644\u0627\u0645]")]
    [DataRow("Bidi", ElementMarkerLevel.Run, "para:0 run:0[ab ][\u0633\u0644\u0627\u0645]")]
    [DataRow("Bidi", ElementMarkerLevel.Word, "para:0 run:0 0..2[ab][ ] 3..7[\u0633\u0644\u0627\u0645]")]
    [DataRow("Bidi", ElementMarkerLevel.Letter, "para:0 run:0 0..2 0..1[a] 1..2[b] 2..3[ ] 3..7 6..7[\u0645] 5..6[\u0627] 4..5[\u0644] 3..4[\u0633]")]
    [DataRow("Cjk", ElementMarkerLevel.Shape, "[\u6F22\u5B57]")]
    [DataRow("Cjk", ElementMarkerLevel.Paragraph, "para:0[\u6F22\u5B57]")]
    [DataRow("Cjk", ElementMarkerLevel.Run, "para:0 run:0[\u6F22\u5B57]")]
    [DataRow("Cjk", ElementMarkerLevel.Word, "para:0 run:0 0..1[\u6F22] 1..2[\u5B57]")]
    [DataRow("Cjk", ElementMarkerLevel.Letter, "para:0 run:0 0..1 0..1[\u6F22] 1..2 1..2[\u5B57]")]
    public void Markers_EncloseTheirText(string script, ElementMarkerLevel level, string expected)
    {
        using SuitePage page = SuiteRunner.Open("text", $"Markers-{script}-{level}");
        using SuitePage plain = SuiteRunner.Open("text", $"Markers-{script}-{ElementMarkerLevel.Shape}");

        Assert.AreEqual(expected, GetMarkers(page.Page));

        // The markers move nothing.
        (uint Id, Vector2 Place)[] marked = GetGlyphs(page);
        (uint Id, Vector2 Place)[] unmarked = GetGlyphs(plain);
        Assert.HasCount(unmarked.Length, marked);
        for (int i = 0; i < marked.Length; i++)
        {
            Assert.AreEqual(unmarked[i].Id, marked[i].Id);
            Assert.AreEqual(0, Vector2.Distance(unmarked[i].Place, marked[i].Place), 0.001);
        }
    }

    private static SuitePage Draw(string text, Action<RunProperties> change)
    {
        return new SuitePage(new SceneFixture(nameof(Draw), scene =>
        {
            Slide slide = scene.AddSlide();
            RunProperties format = TextFixtures.Format();
            change(format);
            _ = TextFixtures.AddBox(slide, "text", 50, 50, 200).TextBody!.Paragraphs[0].AppendRun(text, format);
            return slide;
        })
        { HasFonts = true });
    }

    private static string Order(DrawnCommand[] commands)
    {
        return string.Join(' ', commands.Select(static command => command.Opcode));
    }

    // The boxes of the closed figures of a path, in the space of the command, which is that of the page but for a shift.
    private static RectangleF[] GetParts(DrawnCommand command)
    {
        var parts = new List<RectangleF>();
        foreach (Subpath part in command.Path!.EnumerateSubpaths())
        {
            Vector2 low = part.Points[0];
            Vector2 high = low;
            foreach (Vector2 point in part.Points)
            {
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }

            parts.Add(RectangleF.FromEdges(low.X, low.Y, high.X, high.Y));
        }

        return [.. parts];
    }

    // The origin of the first glyph on the page.
    private static Vector2 GetPlace(DrawnCommand run)
    {
        return Vector2.Transform(Vector2.Zero, GlyphRunGeometry.GetGlyphTransforms(run.Run!)[0] * run.ToPage);
    }

    private static (uint Id, Vector2 Place)[] GetGlyphs(SuitePage page)
    {
        return
        [
            .. page.Drawn.Where(static command => command.Opcode == Opcode.DrawGlyphRun).SelectMany(static command =>
                GlyphRunGeometry.GetGlyphTransforms(command.Run!).Select((matrix, i) => (command.Run!.GetGlyphId(i), Vector2.Transform(Vector2.Zero, matrix * command.ToPage)))),
        ];
    }

    private static string GetMarkers(ScenePage page)
    {
        DisplayList list = page.DisplayList;
        string text = string.Empty;
        foreach (Command command in list.Commands)
        {
            if (command.Opcode == Opcode.BeginElement && command.AsBeginElement(list.Payloads).ElementRef.Split("/text/") is [_, var marker])
            {
                text += " " + marker[(marker.LastIndexOfAny(['/', '@']) + 1)..];
            }
            else if (command.Opcode == Opcode.DrawGlyphRun)
            {
                text += "[" + ((GlyphRun)list.Resources.GlyphRuns[command.AsDrawGlyphRun(list.Payloads).GlyphRun]).SourceText + "]";
            }
        }

        return text.Trim();
    }

    private static void AssertPoint(double x, double y, Vector2 point)
    {
        Assert.AreEqual(x, point.X, Tolerance, $"{point}");
        Assert.AreEqual(y, point.Y, Tolerance, $"{point}");
    }
}
