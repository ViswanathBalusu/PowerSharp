// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Text.Warp;

/// <summary>What warped text leaves in the display list (T12.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WarpedTextEmitterTests
{
    /// <summary>
    /// textInflate of 300 by 200 with its adjust value 18750: the edges are cubic curves with the ends at 37.5 from the upper and the lower side and the
    /// control points 12.5 outside of the box at a third and two thirds of its width, so that they touch the box in the middle.
    /// </summary>
    [TestMethod]
    [Requirement("FR-LYT-283")]
    [Requirement("RR-LYT-005")]
    public void Inflate_IsAFilledOutlineWithTheTextBehindIt()
    {
        using TestSceneEnvironment scene = WarpScene.New("l", TextWarpPreset.Inflate, 300, 200);
        ScenePage page = scene.BuildSlide(0);

        List<Vector2> outline = WarpScene.Sample(Assert.ContainsSingle(WarpScene.GetOutlines(page)));
        for (int i = 0; i <= 20; i++)
        {
            float t = i / 20f;
            float bend = ((1 - t) * (1 - t) * (1 - t) * 37.5f) - (3 * t * (1 - t) * 12.5f) + (t * t * t * 37.5f);
            Assert.IsLessThan(0.05f, WarpScene.GetDistance(outline, new Vector2(300 * t, bend)), "upper edge " + i);
            Assert.IsLessThan(0.05f, WarpScene.GetDistance(outline, new Vector2(300 * t, 200 - bend)), "lower edge " + i);
        }

        // The outline is painted; the run behind it only carries the text.
        DrawGlyphRunView run = Assert.ContainsSingle(page.Commands(Opcode.DrawGlyphRun)).AsDrawGlyphRun(page.DisplayList.Payloads);
        Assert.IsTrue(run.FillPaint is null && run.StrokePaint is null);
        Assert.AreEqual("l", ((GlyphRun)page.DisplayList.Resources.GlyphRuns[run.GlyphRun]).SourceText);
    }

    [TestMethod]
    [Requirement("FR-LYT-283")]
    public void NoShape_IsDrawnLikeTextWithoutAWarp()
    {
        using TestSceneEnvironment plain = WarpScene.New("Two\nlines", null, 300, 200);
        using TestSceneEnvironment scene = WarpScene.New("Two\nlines", TextWarpPreset.NoShape, 300, 200);
        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(TestSceneEnvironment.Text(plain.BuildSlide(0)), TestSceneEnvironment.Text(page));
        Assert.IsEmpty(page.Commands(Opcode.FillPath));
    }

    /// <summary>Every other preset gives outlines in or, with lines that stand on a path, a block of lines around the box, and the text of all lines in reading order.</summary>
    [TestMethod]
    [Requirement("FR-LYT-280")]
    [Requirement("FR-LYT-282")]
    [Requirement("RR-LYT-005")]
    public void EveryPreset_GivesOutlinesAndItsText()
    {
        TextWarpPreset[] presets = [.. Enum.GetValues<TextWarpPreset>().Where(static preset => preset is not (TextWarpPreset.NoShape or TextWarpPreset.Unknown))];
        Assert.HasCount(40, presets);
        foreach (TextWarpPreset preset in presets)
        {
            using TestSceneEnvironment scene = WarpScene.New("One\ntwo\nthree", preset, 300, 200);
            ScenePage page = scene.BuildSlide(0);

            Path[] outlines = WarpScene.GetOutlines(page);
            Assert.HasCount(3, outlines, preset.ToString());
            Assert.IsTrue(outlines.All(static path => path.Bounds is { Left: > -110, Top: > -110, Right: < 410, Bottom: < 310 }), preset.ToString());
            string text = string.Concat(page.Commands(Opcode.DrawGlyphRun).Select(command => ((GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).SourceText));
            Assert.AreEqual("Onetwothree", text, preset.ToString());
        }
    }
}
