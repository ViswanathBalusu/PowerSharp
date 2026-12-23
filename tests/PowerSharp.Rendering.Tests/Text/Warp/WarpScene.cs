// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Text.Warp;

/// <summary>
/// WordArt in a shape that is its text rectangle, at the corner of the slide, so that the coordinates of the page are those of the envelope. The letter l
/// of the test font is an upright rectangle: the unit square of these tests.
/// </summary>
internal static class WarpScene
{
    internal static TestSceneEnvironment New(string text, TextWarpPreset? preset, float width, float height, TextAlignment alignment = TextAlignment.Left)
    {
        SceneComponents components = SceneComponents.Default with { Fill = TestPart.Nothing, Line = TestPart.Nothing };
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider, Builder = new SceneBuilder(components) };
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(0, 0, width, height), "x");
        TextBody body = shape.TextBody!;
        if (preset is { } warp)
        {
            body.Properties.Warp = new TextWarp(warp);
        }

        body.Properties.Wrap = TextWrapping.None;
        string[] lines = text.Split('\n');
        body.Paragraphs[0].RemoveItemAt(0);
        for (int i = 0; i < lines.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph();
            paragraph.Properties.Alignment = alignment;
            _ = paragraph.AppendRun(lines[i], new RunProperties { Language = "en-US", Size = Length.FromPoints(24), Latin = new TextFont(TestFonts.DefaultRegularFamily) });
        }

        return scene;
    }

    /// <summary>Gets the filled outlines of a page in the order in which they are drawn.</summary>
    internal static Path[] GetOutlines(ScenePage page)
    {
        return [.. page.Commands(Opcode.FillPath).Select(command => page.DisplayList.Resources.Paths[command.AsFillPath().Path])];
    }

    /// <summary>Gets points on an outline, close to each other.</summary>
    internal static List<Vector2> Sample(Path path, int steps = 64)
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
                PathVerb.Close => (Vector2.Lerp(last, start, 1f / 3), Vector2.Lerp(last, start, 2f / 3), start),
                _ => (Vector2.Lerp(last, source[next], 1f / 3), Vector2.Lerp(last, source[next], 2f / 3), source[next]),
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

    /// <summary>Gets the distance of a point from a line through points.</summary>
    internal static float GetDistance(IReadOnlyList<Vector2> line, Vector2 point)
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
}
