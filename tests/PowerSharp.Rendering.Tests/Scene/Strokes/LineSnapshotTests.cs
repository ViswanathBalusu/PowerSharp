// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using DeclaredStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Snapshots of the lines of TR-FMT-006 (T10.08.06): a level line, a rectangle and an ellipse for each case.</summary>
[TestClass]
public sealed class LineSnapshotTests
{
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);
    private static readonly PresetShape[] s_shapes = [PresetShape.Line, PresetShape.Rectangle, PresetShape.Ellipse];

    /// <summary>Each preset with the three caps.</summary>
    [TestMethod]
    public void Dashes()
    {
        SuiteRunner.Run(
            "lines",
            [.. Enum.GetValues<PresetLineDash>().Where(static dash => dash != PresetLineDash.Unknown).Select(static dash => Fixture(
                $"dash-{dash}",
                [.. Enum.GetValues<LineCap>().Select(cap => new LineProperties(Length.FromPoints(4), cap, fill: Fill.Solid(s_black), dash: LineDash.Preset(dash)))]))]);
    }

    /// <summary>Each compound type, centered and inset.</summary>
    [TestMethod]
    public void CompoundTypes()
    {
        SuiteRunner.Run(
            "lines",
            [.. Enum.GetValues<CompoundLine>().Select(static compound => Fixture(
                $"compound-{compound}",
                [.. Enum.GetValues<PenAlignment>().Select(alignment => new LineProperties(Length.FromPoints(9), compound: compound, alignment: alignment, fill: Fill.Solid(s_black)))]))]);
    }

    [TestMethod]
    public void JoinsAndPaints()
    {
        GradientFill gradient = Fill.LinearGradient(Angle.FromDegrees(45), new DeclaredStop(new Ratio(0), s_black), new DeclaredStop(new Ratio(100_000), ColorSpec.FromSrgb(255, 0, 0)));
        var pattern = new PatternFill(PresetPattern.Cross, s_black, ColorSpec.FromSrgb(255, 255, 0));
        SuiteRunner.Run(
            "lines",
            [
                Fixture("joins", [.. new LineJoin[] { LineJoin.Round, LineJoin.Bevel, LineJoin.Miter(new Ratio(800_000)), LineJoin.Miter(new Ratio(100_000)) }.Select(static join => new LineProperties(Length.FromPoints(6), fill: Fill.Solid(s_black), join: join))]),
                Fixture("gradient", [new LineProperties(Length.FromPoints(10), fill: gradient)]),
                Fixture("pattern", [new LineProperties(Length.FromPoints(10), fill: pattern)]),
                Fixture("hairline", [new LineProperties(default(Length), fill: Fill.Solid(s_black))]),
            ]);
    }

    private static SceneFixture Fixture(string name, LineProperties[] lines)
    {
        return new SceneFixture(name, scene =>
        {
            Slide slide = scene.AddSlide();
            for (int row = 0; row < lines.Length; row++)
            {
                for (int column = 0; column < s_shapes.Length; column++)
                {
                    AutoShape shape = slide.Shapes.Shapes.AddAutoShape(s_shapes[column], TestSceneEnvironment.Box(20 + (140 * column), 20 + (80 * row), 100, column == 0 ? 0 : 50));
                    shape.Format.Fill = Fill.None;
                    shape.Format.Line = lines[row];
                }
            }

            return slide;
        });
    }
}
