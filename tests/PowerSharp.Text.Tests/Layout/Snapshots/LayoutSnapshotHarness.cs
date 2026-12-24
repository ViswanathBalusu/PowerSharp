// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout.Snapshots;

/// <summary>
/// Writes a <see cref="TextLayout"/> as JSON with every number rounded to 1/4096 pt and compares it with a committed snapshot
/// (T12.23.01, TR-LYT-005). Run the tests with <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> to write the snapshots of a reviewed change.
/// </summary>
internal static class LayoutSnapshotHarness
{
    /// <summary>Compares the layout with <c>Snapshots/TestClass.TestMethod.name.json</c> next to the file of the test.</summary>
    internal static void Match(TextLayout layout, string? name = null, [CallerFilePath] string callerFilePath = "", [CallerMemberName] string callerMemberName = "")
    {
        Snapshot.Match(ToJson(layout), name, ".json", callerFilePath, callerMemberName);
    }

    internal static string ToJson(TextLayout layout)
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            Box(json, "content", layout.ContentBounds);
            json.WriteStartArray("lines");
            foreach (LayoutLine line in layout.Lines)
            {
                json.WriteStartObject();
                json.WriteNumber("paragraph", line.ParagraphIndex);
                Range(json, line.Start, line.Length);
                Box(json, "bounds", line.Bounds);
                Number(json, "baseline", line.BaselinePt);
                Number(json, "ascent", line.AscentPt);
                Number(json, "descent", line.DescentPt);
                json.WriteString("end", line.EndReason.ToString());
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("runs");
            foreach (PositionedGlyphRun run in layout.GlyphRuns)
            {
                Run(json, run);
            }

            json.WriteEndArray();
            json.WriteStartArray("bullets");
            foreach (PositionedBullet bullet in layout.Bullets)
            {
                json.WriteStartObject();
                json.WriteNumber("line", bullet.LineIndex);
                Box(json, "bounds", bullet.Bounds);
                json.WriteNumber("style", bullet.StyleKey);
                json.WriteNumber("picture", bullet.PictureId);
                json.WriteStartArray("runs");
                foreach (PositionedGlyphRun run in bullet.GlyphRuns)
                {
                    Run(json, run);
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("objects");
            foreach (PositionedInlineObject inline in layout.InlineObjects)
            {
                json.WriteStartObject();
                json.WriteNumber("line", inline.LineIndex);
                Box(json, "bounds", inline.Bounds);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("decorations");
            foreach (TextDecoration decoration in layout.GetDecorations())
            {
                json.WriteStartObject();
                json.WriteString("kind", decoration.Kind.ToString());
                json.WriteNumber("line", decoration.LineIndex);
                json.WriteNumber("style", decoration.StyleKey);
                Box(json, "bounds", decoration.Outline.Bounds);
                json.WriteNumber("contours", decoration.Outline.SubpathCount);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            Box(json, layout);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // What the box makes of the text; left out where it does nothing.
    private static void Box(Utf8JsonWriter json, TextLayout layout)
    {
        if (!layout.FrameTransform.IsIdentity)
        {
            Matrix3x2 frame = layout.FrameTransform;
            json.WriteStartArray("frame");
            foreach (float value in (ReadOnlySpan<float>)[frame.M11, frame.M12, frame.M21, frame.M22, frame.M31, frame.M32])
            {
                json.WriteNumberValue(Round(value));
            }

            json.WriteEndArray();
        }

        if (layout.Columns.Count > 1)
        {
            json.WriteStartArray("columns");
            foreach (LayoutColumn column in layout.Columns)
            {
                json.WriteStartObject();
                json.WriteNumber("line", column.FirstLine);
                json.WriteNumber("lines", column.LineCount);
                Box(json, "bounds", column.Bounds);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        }

        OverflowInfo overflow = layout.Overflow;
        if (!overflow.Fits || overflow.HiddenLineCount > 0 || overflow.ClipRectangle is not null)
        {
            json.WriteStartObject("overflow");
            Pair(json, "excess", overflow.ExcessWidthPt, overflow.ExcessHeightPt);
            json.WriteNumber("hiddenLines", overflow.HiddenLineCount);
            json.WriteNumber("hiddenParagraph", overflow.FirstHiddenParagraph);
            json.WriteNumber("hiddenOffset", overflow.FirstHiddenOffset);
            if (overflow.ClipRectangle is { } clip)
            {
                Box(json, "clip", clip);
            }

            json.WriteEndObject();
        }

        if (layout.Autofit is { } autofit)
        {
            json.WriteStartObject("autofit");
            json.WriteString("kind", autofit.Kind.ToString());
            Number(json, "fontScale", autofit.FontScale);
            Number(json, "lineSpacingReduction", autofit.LineSpacingReduction);
            if (autofit is { RequiredWidthPt: { } width, RequiredHeightPt: { } height })
            {
                Pair(json, "required", width, height);
            }

            json.WriteEndObject();
        }
    }

    private static void Run(Utf8JsonWriter json, PositionedGlyphRun run)
    {
        json.WriteStartObject();
        json.WriteNumber("line", run.LineIndex);
        Range(json, run.Start, run.Length);
        json.WriteString("text", run.Run.SourceText);
        json.WriteString("face", (run.Run.Face as FontFace)?.FamilyName);
        Number(json, "size", run.Run.EmSize);
        Pair(json, "origin", run.Run.Origin.X, run.Run.Origin.Y);
        json.WriteNumber("level", run.Run.BidiLevel);
        json.WriteString("orientation", run.Run.Orientation.ToString());
        json.WriteBoolean("upright", run.IsUpright);
        json.WriteString("language", run.Run.Language);
        json.WriteString("synthetic", run.Run.SyntheticStyle.IsNone ? null : run.Run.SyntheticStyle.ToString());
        json.WriteNumber("style", run.Style.StyleKey);
        json.WriteStartArray("glyphs");
        for (int i = 0; i < run.Run.GlyphCount; i++)
        {
            json.WriteStartArray();
            json.WriteNumberValue(run.Run.GlyphIds[i]);
            json.WriteNumberValue(Round(run.Run.Positions.Advances[i]));
            PointF offset = run.Run.Positions.Offsets[i];
            json.WriteNumberValue(Round(offset.X));
            json.WriteNumberValue(Round(offset.Y));
            json.WriteNumberValue(run.Run.Clusters[i].Start);
            json.WriteNumberValue(run.Run.Clusters[i].Length);
            json.WriteEndArray();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static double Round(float value)
    {
        return Math.Round(value * 4096d) / 4096d;
    }

    private static void Number(Utf8JsonWriter json, string name, float value)
    {
        json.WriteNumber(name, Round(value));
    }

    private static void Range(Utf8JsonWriter json, int start, int length)
    {
        json.WriteNumber("start", start);
        json.WriteNumber("length", length);
    }

    private static void Pair(Utf8JsonWriter json, string name, float x, float y)
    {
        json.WriteStartArray(name);
        json.WriteNumberValue(Round(x));
        json.WriteNumberValue(Round(y));
        json.WriteEndArray();
    }

    private static void Box(Utf8JsonWriter json, string name, RectangleF box)
    {
        json.WriteStartArray(name);
        json.WriteNumberValue(Round(box.Left));
        json.WriteNumberValue(Round(box.Top));
        json.WriteNumberValue(Round(box.Width));
        json.WriteNumberValue(Round(box.Height));
        json.WriteEndArray();
    }
}

/// <summary>The self-test of <see cref="LayoutSnapshotHarness"/> and the first layout snapshots.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LayoutSnapshotHarnessTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh.0123456789", 500), (" ", 250), ("\u05D0\u05D1\u05D2", 400));

    [TestMethod]
    [Requirement("TR-LYT-005")]
    public void TheJsonIsTheSameEachTime_AndRoundsToA4096thOfAPoint()
    {
        string first = LayoutSnapshotHarness.ToJson(Layout("wrap"));

        Assert.AreEqual(first, LayoutSnapshotHarness.ToJson(Layout("wrap")));
        using var document = JsonDocument.Parse(first);
        double baseline = document.RootElement.GetProperty("lines")[0].GetProperty("baseline").GetDouble();
        Assert.AreEqual(0d, baseline * 4096 % 1);
        Assert.AreEqual(2, document.RootElement.GetProperty("lines").GetArrayLength());
    }

    [TestMethod]
    [Requirement("TR-LYT-005")]
    [DataRow("wrap")]
    [DataRow("tabs")]
    [DataRow("bullet")]
    [DataRow("justify")]
    [DataRow("rtl")]
    public void Fixture_MatchesItsSnapshot(string fixture)
    {
        LayoutSnapshotHarness.Match(Layout(fixture), fixture);
    }

    private static TextLayout Layout(string fixture)
    {
        using FontProvider provider = Provider(s_font);
        LayoutRunStyle style = Style("Latin");
        var paragraph = new LayoutParagraphStyle();
        string text = "abcd efgh abcd";
        LayoutBullet? bullet = null;
        switch (fixture)
        {
            case "tabs":
                text = "a\tb\t12.5";
                paragraph = paragraph with { TabStops = [new LayoutTabStop(20, LayoutTabAlignment.Right), new LayoutTabStop(40, LayoutTabAlignment.Decimal)] };
                break;
            case "bullet":
                paragraph = paragraph with { MarginLeftPt = 12, IndentPt = -12 };
                bullet = new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "a.", LogicalText = "a.", Style = style with { StyleKey = 3 } };
                break;
            case "justify":
                paragraph = paragraph with { Alignment = LayoutAlignment.Justify };
                break;
            case "rtl":
                paragraph = paragraph with { RightToLeft = true };
                text = "\u05D0\u05D1 ab \u05D2";
                break;
        }

        var input = new TextLayoutInput
        {
            TextRectangle = new SizeF(60, 100),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = [Paragraph(paragraph, (text, style)) with { Bullet = bullet }],
        };
        return TextLayoutEngine.Layout(input, provider);
    }
}
