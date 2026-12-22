// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Scene.Warp;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Text.Warp;

/// <summary>WordArt as it was measured in PowerPoint (chapter 24 section 6.6.5, T24.03.08). The box is 400 × 200 pt at (100, 50).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextWarpEngineTests
{
    private const float Tolerance = 0.1f;

    /// <summary>The ink of the text fills the whole box, whatever the insets are.</summary>
    [TestMethod]
    [Requirement("FR-SCN-144")]
    [DataRow("Hxp")]
    [DataRow("Hxp\nmore")]
    public void Plain_StretchesTheInkToTheBox(string text)
    {
        using TestSceneEnvironment scene = NewScene(text, TextWarpPreset.Plain, out AutoShape shape);
        shape.TextBody!.Properties.InsetLeft = Length.FromPoints(30);
        shape.TextBody.Properties.InsetTop = Length.FromPoints(20);

        RectangleF ink = Unite(GetOutlines(scene.BuildSlide(0)));

        Assert.AreEqual(100, ink.Left, Tolerance);
        Assert.AreEqual(500, ink.Right, Tolerance);
        Assert.AreEqual(50, ink.Top, Tolerance);
        Assert.AreEqual(250, ink.Bottom, Tolerance);
    }

    /// <summary>A path of its own bends the text without stretching it: glyphs are turned, and the text begins, stands in the middle or ends with the path.</summary>
    [TestMethod]
    [Requirement("FR-SCN-144")]
    [DataRow(TextAlignment.Left)]
    [DataRow(TextAlignment.Center)]
    [DataRow(TextAlignment.Right)]
    public void ArchUp_KeepsTheSizeAndFollowsTheAlignment(TextAlignment alignment)
    {
        using TestSceneEnvironment scene = NewScene("HHH", TextWarpPreset.ArchUp, out AutoShape shape);
        shape.TextBody!.Paragraphs[0].Properties.Alignment = alignment;

        RectangleF ink = Unite(GetOutlines(scene.BuildSlide(0)));

        float middle = ink.X + (ink.Width / 2);
        switch (alignment)
        {
            case TextAlignment.Left:
                Assert.IsLessThan(200f, ink.Right);
                break;
            case TextAlignment.Right:
                Assert.IsGreaterThan(400f, ink.Left);
                break;
            default:
                Assert.AreEqual(300, middle, 1);
                Assert.IsLessThan(80f, ink.Width);

                // The path touches the upper edge; the letters stand on both sides of it.
                Assert.IsLessThan(50f, ink.Top);
                Assert.IsGreaterThan(50f, ink.Bottom);
                break;
        }
    }

    /// <summary>Text that is longer than its path gets smaller.</summary>
    [TestMethod]
    [Requirement("FR-SCN-144")]
    public void ArchUp_ShrinksLongText()
    {
        using TestSceneEnvironment small = NewScene("HHHH", TextWarpPreset.ArchUp, out _);
        using TestSceneEnvironment large = NewScene(new string('H', 80), TextWarpPreset.ArchUp, out _);

        RectangleF ink = Unite(GetOutlines(large.BuildSlide(0)));

        // The ends of the half ellipse are at (100, 150) and (500, 150).
        Assert.AreEqual(150, ink.Bottom, 1);
        Assert.IsGreaterThan(80f, ink.Left);
        Assert.IsLessThan(520f, ink.Right);
        Assert.IsLessThan(Unite(GetOutlines(small.BuildSlide(0))).Bottom, ink.Top);
    }

    /// <summary>The lines are dealt out to the paths or bands, more to the first ones.</summary>
    [TestMethod]
    [DataRow(1, 3, "1 0 0")]
    [DataRow(4, 3, "2 1 1")]
    [DataRow(5, 3, "2 2 1")]
    [DataRow(5, 2, "3 2")]
    [DataRow(3, 1, "3")]
    public void Lines_AreDealtOut(int lines, int groups, string expected)
    {
        var counts = new List<int>();
        int next = 0;
        for (int i = 0; i < groups; i++)
        {
            (int first, int end) = TextWarpEngine.GetLines(lines, groups, i);
            Assert.AreEqual(next, first);
            counts.Add(end - first);
            next = end;
        }

        Assert.AreEqual(lines, next);
        Assert.AreEqual(expected, string.Join(' ', counts));
    }

    /// <summary>Four paths are two bands: two lines fill the box together, one fills the upper band.</summary>
    [TestMethod]
    [Requirement("FR-SCN-144")]
    public void DeflateInflate_HasTwoBands()
    {
        using TestSceneEnvironment one = NewScene("HHH", TextWarpPreset.DeflateInflate, out _);
        using TestSceneEnvironment two = NewScene("HHH\nHHH", TextWarpPreset.DeflateInflate, out _);

        RectangleF upper = Unite(GetOutlines(one.BuildSlide(0)));
        Path[] lines = GetOutlines(two.BuildSlide(0));

        Assert.HasCount(2, lines);
        Assert.IsLessThan(200f, upper.Bottom);
        AssertSame(upper, lines[0].Bounds);
        Assert.AreEqual(250, lines[1].Bounds.Bottom, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-SCN-144")]
    [DataRow(TextWarpPreset.ArchUp, "OnePath")]
    [DataRow(TextWarpPreset.Triangle, "TwoPaths")]
    [DataRow(TextWarpPreset.DeflateInflate, "FourPaths")]
    public void Presets_MatchTheirSnapshots(TextWarpPreset preset, string name)
    {
        using TestSceneEnvironment scene = NewScene("L\nL", preset, out _);

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), name);
    }

    /// <summary>The glyph runs come after the outlines, without paint, over the place of the bent text.</summary>
    [TestMethod]
    [Requirement("FR-SCN-145")]
    [DataRow(TextWarpPreset.ArchUp)]
    [DataRow(TextWarpPreset.Wave1)]
    public void InvisibleRuns_KeepTheText(TextWarpPreset preset)
    {
        using TestSceneEnvironment scene = NewScene("Hello world", preset, out _);
        ScenePage page = scene.BuildSlide(0);

        DrawGlyphRunView[] runs = [.. page.Commands(Opcode.DrawGlyphRun).Select(command => command.AsDrawGlyphRun(page.DisplayList.Payloads))];

        Assert.AreEqual("Hello world", string.Concat(runs.Select(run => ((GlyphRun)page.DisplayList.Resources.GlyphRuns[run.GlyphRun]).SourceText)));
        Assert.IsTrue(runs.All(static run => run.FillPaint is null && run.StrokePaint is null));
        Assert.IsNotEmpty(page.Commands(Opcode.FillPath));
    }

    [TestMethod]
    [Requirement("FR-SCN-144")]
    public void UnknownPreset_IsReported_AndLeavesTheTextPlain()
    {
        using TestSceneEnvironment unknown = NewScene("Hello", TextWarpPreset.NoShape, out AutoShape shape);
        shape.TextBody!.Properties.Warp = TextWarp.FromToken("textFromTheFuture", []);
        using TestSceneEnvironment none = NewScene("Hello", TextWarpPreset.NoShape, out _);

        Assert.AreEqual(TestSceneEnvironment.Text(none.BuildSlide(0)), TestSceneEnvironment.Text(unknown.BuildSlide(0)));
        none.Sink.AssertNone("PS2412");
        unknown.Sink.AssertCount("PS2412", 1);
    }

    /// <summary>The lengths of effects stay as they are, and runs with the same effects share a layer across the lines.</summary>
    [TestMethod]
    [Requirement("FR-SCN-143")]
    public void Effects_KeepTheirLengths()
    {
        using TestSceneEnvironment scene = NewScene("One\ntwo", TextWarpPreset.Wave1, out AutoShape shape);
        foreach (Run run in shape.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Items.OfType<Run>()))
        {
            RunXml.Declare(run.Properties, "<a:effectLst><a:glow rad=\"127000\"><a:srgbClr val=\"0000FF\"/></a:glow></a:effectLst>");
        }

        ScenePage page = scene.BuildSlide(0);

        LayerParams layer = page.Commands(Opcode.PushLayer).Single().AsPushLayer(page.DisplayList.Payloads).Parameters;
        Assert.AreEqual(10f, ((GlowEffect)layer.Effects![0]).Radius, 1e-4f);
    }

    /// <summary>The fitted curves are compared with a dense sample of the exact mapping.</summary>
    [TestMethod]
    public void Mapping_IsWithinATenthOfAPoint()
    {
        var source = new PathBuilder()
            .MoveTo(new Vector2(0, 0))
            .LineTo(new Vector2(100, 0))
            .QuadTo(new Vector2(130, 30), new Vector2(100, 60))
            .CubicTo(new Vector2(70, 90), new Vector2(30, 20), new Vector2(0, 60))
            .Close()
            .ToPath();
        var builder = new PathBuilder();
        WarpMapping.Append(builder, source, Map);

        List<Vector2> bent = Sample(builder.ToPath(), 40);
        foreach (Vector2 point in Sample(source, 200).Select(Map))
        {
            Assert.IsLessThan(0.1f, GetDistance(bent, point), point.ToString());
        }

        static Vector2 Map(Vector2 point)
        {
            return new Vector2(point.X * 3, (point.Y * 2) + (40 * MathF.Sin(point.X / 15)));
        }
    }

    private static List<Vector2> Sample(Path path, int steps)
    {
        var points = new List<Vector2>();
        ReadOnlySpan<Vector2> source = path.Points;
        int next = 0;
        Vector2 last = default;
        Vector2 start = default;
        foreach (PathVerb verb in path.Verbs)
        {
            (Vector2 a, Vector2 b, Vector2 end) = verb switch
            {
                PathVerb.QuadTo => (Vector2.Lerp(last, source[next], 2f / 3), Vector2.Lerp(source[next + 1], source[next], 2f / 3), source[next + 1]),
                PathVerb.CubicTo => (source[next], source[next + 1], source[next + 2]),
                PathVerb.Close => (last, start, start),
                _ => (last, source[next], source[next]),
            };
            next += verb switch { PathVerb.QuadTo => 2, PathVerb.CubicTo => 3, PathVerb.Close => 0, _ => 1 };
            if (verb == PathVerb.MoveTo)
            {
                last = start = end;
                continue;
            }

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                float s = 1 - t;
                points.Add((s * s * s * last) + (3 * s * s * t * a) + (3 * s * t * t * b) + (t * t * t * end));
            }

            last = end;
        }

        return points;
    }

    private static float GetDistance(List<Vector2> line, Vector2 point)
    {
        float distance = float.PositiveInfinity;
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 way = line[i] - line[i - 1];
            float t = way.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(point - line[i - 1], way) / way.LengthSquared(), 0, 1) : 0;
            distance = Math.Min(distance, Vector2.Distance(point, line[i - 1] + (t * way)));
        }

        return distance;
    }

    private static void AssertSame(RectangleF expected, RectangleF actual)
    {
        Assert.AreEqual(expected.Left, actual.Left, Tolerance);
        Assert.AreEqual(expected.Top, actual.Top, Tolerance);
        Assert.AreEqual(expected.Right, actual.Right, Tolerance);
        Assert.AreEqual(expected.Bottom, actual.Bottom, Tolerance);
    }

    /// <summary>Gets the outlines on the page; the text rectangle is the box of the shape, which only moves it.</summary>
    private static Path[] GetOutlines(ScenePage page)
    {
        return [.. page.Commands(Opcode.FillPath).Select(command => PathTransform.Transform(page.DisplayList.Resources.Paths[command.AsFillPath().Path], Matrix3x2.CreateTranslation(100, 50)))];
    }

    private static RectangleF Unite(Path[] paths)
    {
        return RectangleF.FromEdges(paths.Min(static path => path.Bounds.Left), paths.Min(static path => path.Bounds.Top), paths.Max(static path => path.Bounds.Right), paths.Max(static path => path.Bounds.Bottom));
    }

    private static TestSceneEnvironment NewScene(string text, TextWarpPreset preset, out AutoShape shape)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing };
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
        shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 50, 400, 200), "x");
        TextBody body = shape.TextBody!;
        body.Properties.Warp = new TextWarp(preset);
        body.Properties.Wrap = TextWrapping.None;
        string[] lines = text.Split('\n');
        body.Paragraphs[0].RemoveItemAt(0);
        for (int i = 0; i < lines.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            paragraph.Properties.Alignment = TextAlignment.Left;
            _ = paragraph.AppendRun(lines[i], new RunProperties { Language = "en-US", Size = Length.FromPoints(24), Latin = new TextFont(TestFonts.DefaultRegularFamily) });
        }

        return scene;
    }
}
