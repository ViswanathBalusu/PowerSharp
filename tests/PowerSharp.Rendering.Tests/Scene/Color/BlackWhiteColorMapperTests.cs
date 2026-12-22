// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Tables;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using GradientStop = PowerSharp.Formatting.GradientStop;

namespace PowerSharp.Rendering.Tests.Scene.ColorModes;

/// <summary>The colors of grayscale and black-and-white pages (T24.13.03). The expected values are those that PowerPoint 16.0 printed.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-340")]
[Requirement("FR-SCN-343")]
public sealed class BlackWhiteColorMapperTests
{
    /// <summary>The bytes for (0x33, 0x66, 0xCC), which has the gray 99.</summary>
    [TestMethod]
    [DataRow(BlackWhiteMode.Automatic, OutputColorMode.Grayscale, 99, 0, 0)]
    [DataRow(BlackWhiteMode.Unknown, OutputColorMode.Grayscale, 99, 0, 0)]
    [DataRow(BlackWhiteMode.Gray, OutputColorMode.Grayscale, 99, 99, 99)]
    [DataRow(BlackWhiteMode.LightGray, OutputColorMode.Grayscale, 177, 177, 177)]
    [DataRow(BlackWhiteMode.InverseGray, OutputColorMode.Grayscale, 156, 156, 156)]
    [DataRow(BlackWhiteMode.GrayWhite, OutputColorMode.Grayscale, 255, 160, 160)]
    [DataRow(BlackWhiteMode.BlackGray, OutputColorMode.Grayscale, 99, 0, 0)]
    [DataRow(BlackWhiteMode.BlackWhite, OutputColorMode.Grayscale, 255, 0, 0)]
    [DataRow(BlackWhiteMode.Black, OutputColorMode.Grayscale, 0, 0, 0)]
    [DataRow(BlackWhiteMode.White, OutputColorMode.Grayscale, 255, 255, 255)]
    [DataRow(BlackWhiteMode.Automatic, OutputColorMode.BlackAndWhite, 255, 0, 0)]
    [DataRow(BlackWhiteMode.Unknown, OutputColorMode.BlackAndWhite, 255, 0, 0)]
    [DataRow(BlackWhiteMode.Gray, OutputColorMode.BlackAndWhite, 99, 99, 99)]
    [DataRow(BlackWhiteMode.LightGray, OutputColorMode.BlackAndWhite, 177, 177, 177)]
    [DataRow(BlackWhiteMode.InverseGray, OutputColorMode.BlackAndWhite, 156, 156, 156)]
    [DataRow(BlackWhiteMode.GrayWhite, OutputColorMode.BlackAndWhite, 255, 160, 160)]
    [DataRow(BlackWhiteMode.BlackGray, OutputColorMode.BlackAndWhite, 99, 0, 0)]
    [DataRow(BlackWhiteMode.BlackWhite, OutputColorMode.BlackAndWhite, 255, 0, 0)]
    [DataRow(BlackWhiteMode.Black, OutputColorMode.BlackAndWhite, 0, 0, 0)]
    [DataRow(BlackWhiteMode.White, OutputColorMode.BlackAndWhite, 255, 255, 255)]
    public void EveryMode_ChangesFillsLinesAndText(BlackWhiteMode mode, OutputColorMode output, int fill, int line, int text)
    {
        var color = new ColorF(0x33 / 255f, 0x66 / 255f, 0xCC / 255f, 0.25f);
        foreach ((PaintRole role, int expected) in new[] { (PaintRole.Fill, fill), (PaintRole.Line, line), (PaintRole.Text, text) })
        {
            ColorF mapped = BlackWhiteColorMapper.Map(color, BlackWhiteColorMapper.GetTone(mode, output, role));

            // PowerPoint writes whole numbers.
            Assert.AreEqual(expected, mapped.R * 255, 0.75f, role.ToString());
            Assert.AreEqual((mapped.R, mapped.R, 0.25f), (mapped.G, mapped.B, mapped.A));
        }
    }

    [TestMethod]
    [DataRow(OutputColorMode.Grayscale)]
    [DataRow(OutputColorMode.BlackAndWhite)]
    public void ColorMode_KeepsTheColor(OutputColorMode output)
    {
        var color = new ColorF(0.1f, 0.2f, 0.3f, 0.4f);
        Assert.AreEqual(color, BlackWhiteColorMapper.Map(color, BlackWhiteColorMapper.GetTone(BlackWhiteMode.Color, output, PaintRole.Fill)));
    }

    /// <summary>In grayscale text on a fill has its own gray; without a fill it is black. In black and white all text is black.</summary>
    [TestMethod]
    [DataRow(OutputColorMode.Grayscale, true, "Fill 99, Line 0, Text 192")]
    [DataRow(OutputColorMode.Grayscale, false, "Line 0, Text 0")]
    [DataRow(OutputColorMode.BlackAndWhite, true, "Fill 255, Line 0, Text 0")]
    [DataRow(OutputColorMode.BlackAndWhite, false, "Line 0, Text 0")]
    public void AShape_HasGrayTextOnlyOnItsFill(OutputColorMode output, bool isFilled, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        AutoShape box = AddBox(scene, isFilled ? Fill.Solid(ColorSpec.FromSrgb(0x33, 0x66, 0xCC)) : Fill.None);
        box.Format.Line = new LineProperties(Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0xCC, 0x33, 0)));
        box.EnsureTextBody().AddParagraph().AppendRun("Text").Properties.Fill = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0xC0, 0));

        Assert.AreEqual(expected, Describe(scene.BuildSlide(0, new RenderOptions { ColorMode = output })));
    }

    /// <summary>An outline appears where a solid fill becomes white and the shape has no line, but not around gradients.</summary>
    [TestMethod]
    [DataRow(BlackWhiteMode.Automatic, 0x3366CC, "Fill 255, Line 0")]
    [DataRow(BlackWhiteMode.GrayWhite, 0x3366CC, "Fill 255, Line 0")]
    [DataRow(BlackWhiteMode.BlackGray, 0x3366CC, "Fill 99")]
    [DataRow(BlackWhiteMode.BlackGray, 0xFFFFFF, "Fill 255, Line 0")]
    [DataRow(BlackWhiteMode.Gray, 0xFFFFFF, "Fill 255")]
    [DataRow(BlackWhiteMode.White, 0x3366CC, "Fill 255")]
    [DataRow(BlackWhiteMode.Black, 0xFFFFFF, "Fill 0")]
    public void AWhiteShape_IsOutlined(BlackWhiteMode mode, int color, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AddBox(scene, Fill.Solid(ColorSpec.FromSrgb((byte)(color >> 16), (byte)(color >> 8), (byte)color))).BlackWhiteMode = mode;

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.BlackAndWhite });

        Assert.AreEqual(expected, Describe(page));
    }

    [TestMethod]
    [DataRow(OutputColorMode.Grayscale, 54, 18)]
    [DataRow(OutputColorMode.BlackAndWhite, 255, 255)]
    public void EveryGradientStop_IsMapped(OutputColorMode output, int first, int last)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddBox(scene, Fill.LinearGradient(default, new GradientStop(default, ColorSpec.FromSrgb(255, 0, 0)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(0, 0, 255))));

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = output });

        Command fill = page.Commands(Opcode.FillPath).Single();
        GradientStops stops = ((LinearGradientPaint)page.DisplayList.Resources[fill.AsFillPath().Paint]).Stops;
        Assert.AreEqual(first, stops[0].Color.R * 255, 0.75f);
        Assert.AreEqual(last, stops[^1].Color.R * 255, 0.75f);
        Assert.IsEmpty(page.Commands(Opcode.StrokePath));
    }

    [TestMethod]
    public void PatternColors_AreMapped()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = AddBox(scene, Fill.Pattern(PresetPattern.Percent50, ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(255, 255, 0)));

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.Grayscale });

        int[] grays = [.. page.Paints<SolidPaint>().Select(static paint => (int)MathF.Round(paint.Color.R * 255)).Order()];
        Assert.AreEqual("54 237", string.Join(' ', grays));
        Assert.IsTrue(page.Paints<SolidPaint>().All(static paint => paint.Color.R == paint.Color.B));
    }

    /// <summary>Black-and-white pages have no effects around white shapes.</summary>
    [TestMethod]
    public void EffectColors_AreMapped()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape box = AddBox(scene, Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));
        box.Format.Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(255, 0, 0), Length.FromPoints(5)));

        ScenePage gray = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.Grayscale });
        ScenePage white = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.BlackAndWhite });

        EffectStack effects = gray.Commands(Opcode.PushLayer).Single().AsPushLayer(gray.DisplayList.Payloads).Parameters.Effects!;
        Assert.AreEqual(54, effects.OfType<GlowEffect>().Single().Color.R * 255, 0.75f);
        Assert.IsNull(white.Commands(Opcode.PushLayer).Single().AsPushLayer(white.DisplayList.Payloads).Parameters.Effects);
    }

    /// <summary>Tables keep their grays, and are black lines and text on white in black and white.</summary>
    [TestMethod]
    public void ATable_IgnoresTheMode()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [40]);
        table.BlackWhiteMode = BlackWhiteMode.Black;
        TableCell cell = TableTestDeck.Write(table[0, 0], "Head");
        cell.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x33, 0x66, 0xCC));

        ScenePage page = TableDrawing.Build(deck, options: new RenderOptions { ColorMode = OutputColorMode.BlackAndWhite });

        Assert.Contains("Fill 255", Describe(page));
        Assert.Contains("Text 0", Describe(page));
        Assert.DoesNotContain("Fill 0", Describe(page));
    }

    private static AutoShape AddBox(TestSceneEnvironment scene, Fill fill)
    {
        AutoShape box = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        box.Format.Fill = fill;
        box.Format.Line = new LineProperties(fill: Fill.None);
        return box;
    }

    private static string Describe(ScenePage page)
    {
        var parts = new List<string>();
        foreach (Command command in page.DisplayList.Commands)
        {
            (string Name, PaintId Paint)? part = command.Opcode switch
            {
                Opcode.FillPath => ("Fill", command.AsFillPath().Paint),
                Opcode.StrokePath => ("Line", command.AsStrokePath().Paint),
                Opcode.DrawGlyphRun => ("Text", command.AsDrawGlyphRun(page.DisplayList.Payloads).FillPaint!.Value),
                Opcode.DrawList => ("List", default),
                _ => null,
            };
            if (part is { } drawn)
            {
                parts.Add(FormattableString.Invariant($"{drawn.Name} {MathF.Round(((SolidPaint)page.DisplayList.Resources[drawn.Paint]).Color.R * 255)}"));
            }
        }

        return string.Join(", ", parts);
    }
}
