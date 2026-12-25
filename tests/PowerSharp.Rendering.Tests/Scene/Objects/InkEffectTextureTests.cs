// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Objects;

/// <summary>The procedural textures of the ink effects (T15.15.06, RR-MED-012). How alike they are to those of Microsoft 365 is not measured: there is no reference picture.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-MED-012")]
public sealed class InkEffectTextureTests
{
    private const int Cells = 32;

    public static IEnumerable<object[]> Effects => Enum.GetValues<InkEffect>().Where(static effect => effect is not (InkEffect.None or InkEffect.Unknown)).Select(static effect => new object[] { effect });

    [TestMethod]
    public void EveryEffect_HasAPatternOfItsOwn_TheSameInEveryBuild()
    {
        var seen = new List<string>();
        foreach (InkEffect effect in Effects.Select(static row => (InkEffect)row[0]))
        {
            string first = Draw(effect);

            Assert.AreEqual(first, Draw(effect), effect.ToString());
            CollectionAssert.DoesNotContain(seen, first, effect.ToString());
            seen.Add(first);
        }

        Assert.HasCount(8, seen);
    }

    /// <summary>The choice of colors is fixed, so that a deck looks the same with every version and on every platform.</summary>
    [TestMethod]
    [DataRow(InkEffect.Bronze, 2301077400u)]
    [DataRow(InkEffect.Galaxy, 531668072u)]
    [DataRow(InkEffect.Gold, 3815920340u)]
    [DataRow(InkEffect.Lava, 2556663475u)]
    [DataRow(InkEffect.Ocean, 239988949u)]
    [DataRow(InkEffect.RainbowGlitter, 397829853u)]
    [DataRow(InkEffect.RoseGold, 2610574368u)]
    [DataRow(InkEffect.Silver, 3949017396u)]
    public void ATile_HasTheSameCellsEverywhere(InkEffect effect, uint expected)
    {
        // FNV-1a.
        uint hash = 2166136261;
        foreach (int color in Tile(effect))
        {
            hash = (hash ^ (uint)color) * 16777619;
        }

        Assert.AreEqual(expected, hash);
    }

    [TestMethod]
    [DynamicData(nameof(Effects))]
    public void ATile_UsesAllItsColors_AndNoneAlone(InkEffect effect)
    {
        int[] tile = Tile(effect);
        int colors = InkEffectBaseColors.Of(effect).Length;

        Assert.IsTrue(tile.All(color => color >= 0 && color < colors));
        for (int color = 0; color < colors; color++)
        {
            Assert.IsGreaterThan(8, tile.Count(cell => cell == color), $"color {color}");
        }

        Assert.IsLessThan(tile.Length * 0.7, tile.GroupBy(static cell => cell).Max(static group => group.Count()));
    }

    /// <summary>The cells beyond the right and lower edge are those of the other side, so a tile meets the next one without a seam.</summary>
    [TestMethod]
    [DynamicData(nameof(Effects))]
    public void ATile_HasNoSeam(InkEffect effect)
    {
        int[] tile = Tile(effect);
        double inside = 0;
        double across = 0;
        for (int row = 0; row < Cells; row++)
        {
            // Every second column: the grains of the glitter are two cells wide, and the edge of the tile is an edge of grains.
            for (int column = 1; column < Cells; column += 2)
            {
                bool isChange = tile[(row * Cells) + column] != tile[(row * Cells) + ((column + 1) % Cells)];
                _ = column < Cells - 1 ? inside += isChange ? 1 : 0 : across += isChange ? 1 : 0;
            }
        }

        // The colors change as often from one tile to the next as inside of a tile, up to chance.
        Assert.IsLessThan((inside / ((Cells / 2) - 1) * 1.6) + 4, across);
    }

    [TestMethod]
    public void TracesWithOneEffect_ShareATile()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        InkBrush gold = ObjectTestScene.Brush(6, effect: InkEffect.Gold);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk(
            [ObjectTestScene.Trace(gold, (10, 10, null), (90, 40, null)), ObjectTestScene.Trace(gold, (10, 60, null), (90, 90, null)), ObjectTestScene.Trace(ObjectTestScene.Brush(6, effect: InkEffect.Lava), (10, 120, null), (90, 150, null))]);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(2, page.Paints<PatternPaint>().Select(static paint => paint.TileSubList).Distinct().Count());
    }

    /// <summary>The tip is drawn in a stretched space; the texture is not stretched.</summary>
    [TestMethod]
    public void AnEllipticalTip_DoesNotStretchTheTexture()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        InkBrush brush = ObjectTestScene.Brush(4, effect: InkEffect.Gold) with { Height = Length.FromPoints(8) };
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(brush, (10, 10, null), (90, 40, null))]);

        PatternPaint paint = Assert.ContainsSingle(scene.BuildSlide(0).Paints<PatternPaint>());

        Assert.AreEqual(Matrix3x2.CreateScale(1, 0.5f), paint.Transform);
    }

    [TestMethod]
    public void ATranslucentBrush_IsOneTranslucentLayer()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        InkBrush brush = ObjectTestScene.Brush(6, effect: InkEffect.Silver) with { Transparency = Ratio.FromFraction(0.5) };
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(brush, (10, 10, null), (90, 40, null))]);

        ScenePage page = scene.BuildSlide(0);

        Assert.AreEqual(1, ObjectTestScene.Count(page, Opcode.PushLayer));
        Assert.IsTrue(page.Paints<SolidPaint>().All(static paint => paint.Color.A == 1));
    }

    [TestMethod]
    public void WithoutColors_ATextureIsGray()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(ObjectTestScene.Brush(6, effect: InkEffect.Lava), (10, 10, null), (90, 40, null))]);

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ColorMode = OutputColorMode.Grayscale });

        Assert.IsNotEmpty(page.Paints<PatternPaint>());
        Assert.IsTrue(page.Paints<SolidPaint>().All(static paint => Math.Abs(paint.Color.R - paint.Color.G) < 1e-4 && Math.Abs(paint.Color.G - paint.Color.B) < 1e-4));
    }

    /// <summary>From afar a stroke has about the mean of the colors of its texture.</summary>
    [TestMethod]
    [DynamicData(nameof(Effects))]
    public void AStroke_ShowsTheColorsOfTheTexture(InkEffect effect)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(ObjectTestScene.Brush(60, effect: effect), (50, 100, null), (450, 100, null))]);
        using RenderedImage image = new ManagedRasterBackend().Render(scene.BuildSlide(0).DisplayList, new RasterOptions { Dpi = 144 }, CancellationToken.None);
        RasterImage pixels = image.Pixels;
        Vector3 expected = Tile(effect).Aggregate(Vector3.Zero, (sum, cell) => sum + Color(InkEffectBaseColors.Of(effect)[cell])) / (Cells * Cells);
        Vector3 sum = default;
        int count = 0;
        int size = pixels.GetRowSpan(0).Length / pixels.Width;
        for (int y = 160; y < 240; y++)
        {
            ReadOnlySpan<byte> row = pixels.GetRowSpan(y);
            for (int x = 200; x < 800; x++, count++)
            {
                sum += new Vector3(row[x * size], row[(x * size) + 1], row[(x * size) + 2]) / 255;
            }
        }

        Assert.IsLessThan(0.06f, Vector3.Distance(expected, sum / count), $"{expected} {sum / count}");

        static Vector3 Color(ColorF color)
        {
            return new Vector3(color.R, color.G, color.B);
        }
    }

    private static int[] Tile(InkEffect effect)
    {
        return [.. from row in Enumerable.Range(0, Cells) from column in Enumerable.Range(0, Cells) select InkEffectTextures.GetColor(effect, column, row)];
    }

    private static string Draw(InkEffect effect)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        _ = scene.Presentation.Slides[0].Shapes.Shapes.AddInk([ObjectTestScene.Trace(ObjectTestScene.Brush(6, effect: effect), (10, 10, null), (90, 40, null))]);
        ScenePage page = scene.BuildSlide(0);
        _ = Assert.ContainsSingle(page.Paints<PatternPaint>());
        return DisplayListTextWriter.ToText(page.DisplayList);
    }
}
