// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Options;

/// <summary>The line-end cropping switch (T24.12.06, FR-SCN-367).</summary>
[TestClass]
public sealed class LineEndCroppingTests
{
    [TestMethod]
    [DataRow(LineEndType.Triangle)]
    [DataRow(LineEndType.Stealth)]
    public void Switch_LetsTheStrokeRunToTheTip(LineEndType type)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape line = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Line, TestSceneEnvironment.Box(10, 20, 200, 0), "x");
        line.Format.Line = new LineProperties(Length.FromPoints(4), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), tail: new LineEnd(type));

        ScenePage cropped = scene.BuildSlide(0);
        ScenePage full = scene.BuildSlide(0, new RenderOptions { DisableLineEndCropping = true });

        Assert.AreEqual(200f, Stroked(full).Bounds.Right, 1e-3f);
        Assert.IsLessThan(199f, Stroked(cropped).Bounds.Right);
        CollectionAssert.AreEqual(Heads(cropped), Heads(full));
    }

    private static PowerSharp.Graphics.Paths.Path Stroked(ScenePage page)
    {
        Command stroke = page.Commands(Opcode.StrokePath).Single();
        return page.DisplayList.Resources.Paths[stroke.AsStrokePath().Path];
    }

    private static Vector2[] Heads(ScenePage page)
    {
        return [.. page.Commands(Opcode.FillPath).SelectMany(command => page.DisplayList.Resources.Paths[command.AsFillPath().Path].Points.ToArray())];
    }
}
