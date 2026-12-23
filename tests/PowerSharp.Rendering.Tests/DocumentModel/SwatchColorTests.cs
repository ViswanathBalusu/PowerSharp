// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.DocumentModel;

/// <summary>The center of every swatch has the color that PowerPoint draws, within a CIEDE2000 difference of 1 (T08.12.01, TR-THM-003).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-THM-003")]
public sealed class SwatchColorTests
{
    private const int Columns = 8;
    private const double Cell = 100;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Swatches_HaveTheColorsOfPowerPoint()
    {
        using Presentation deck = Swatches(out string[][] names);
        const string Name = "docmodel-swatches";
        RasterImage[] actual = PowerPointReference.Render(deck, Name);
        RasterImage[] expected = PowerPointReference.Load(Name, actual.Length);
        double scale = PowerPointReference.Width / deck.SlideSize.Width.ToPoints();
        var wrong = new List<string>();
        double worst = 0;
        for (int slide = 0; slide < names.Length; slide++)
        {
            for (int i = 0; i < names[slide].Length; i++)
            {
                int x = (int)(((i % Columns * Cell) + 10 + 40) * scale);
                int y = (int)((((i / Columns) * Cell) + 10 + 40) * scale);
                (byte r, byte g, byte b) = PowerPointReference.Pixel(expected[slide], x, y);
                (byte r2, byte g2, byte b2) = PowerPointReference.Pixel(actual[slide], x, y);
                double difference = ColorMetrics.DeltaE2000(new Rgb24(r, g, b), new Rgb24(r2, g2, b2));
                worst = Math.Max(worst, difference);
                if (difference > 1.0)
                {
                    wrong.Add(FormattableString.Invariant($"slide {slide + 1} {names[slide][i]}: {r:X2}{g:X2}{b:X2} drawn {r2:X2}{g2:X2}{b2:X2}, {difference:0.00}"));
                }
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"{names.Sum(static row => row.Length)} swatches, largest difference {worst:0.00}"));
        Assert.AreEqual(string.Empty, string.Join("\n", wrong));
    }

    // Slide 1: every slot, the mapped names and transforms. Slide 2: the same names on a layout with an inverted map. Slide 3: an overridden scheme.
    private static Presentation Swatches(out string[][] names)
    {
        var deck = Presentation.Create();
        SlideLayout blank = deck.Masters[0].Layouts.FindByName("Blank")!;
        (string, ColorSpec)[] schemeColors = [.. Enum.GetValues<SchemeColor>().Where(static color => color is not (SchemeColor.PlaceholderColor or SchemeColor.Unknown)).Select(static color => (color.ToString(), ColorSpec.FromScheme(color)))];
        var accent = ColorSpec.FromScheme(SchemeColor.Accent1);
        (string, ColorSpec)[] transformed =
        [
            ("tint 40", accent.WithTransforms([ColorTransform.Tint(new Ratio(40_000))])),
            ("shade 50", accent.WithTransforms([ColorTransform.Shade(new Ratio(50_000))])),
            ("tint shade", accent.WithTransforms([ColorTransform.Tint(new Ratio(60_000)), ColorTransform.Shade(new Ratio(80_000))])),
        ];
        var all = new List<string[]> { Add(deck.Slides.Add(blank), [.. schemeColors, .. transformed]) };

        Slide inverted = deck.Slides.Add(blank);
        inverted.ColorMapOverride = new ColorMap { Background1 = ThemeColorSlot.Dark1, Text1 = ThemeColorSlot.Light1, Background2 = ThemeColorSlot.Dark2, Text2 = ThemeColorSlot.Light2 };
        all.Add(Add(inverted, schemeColors));

        Slide overridden = deck.Slides.Add(blank);
        overridden.ThemeOverride = new ThemeOverride
        {
            Colors = new ColorScheme { Accent1 = ColorSpec.FromSrgb(12, 130, 90), Accent2 = ColorSpec.FromSrgb(200, 80, 10), Dark1 = ColorSpec.FromSrgb(30, 30, 60), Light1 = ColorSpec.FromSrgb(250, 245, 230) },
        };
        all.Add(Add(overridden, [.. schemeColors, .. transformed]));
        names = [.. all];
        return deck;
    }

    private static string[] Add(Slide slide, (string Name, ColorSpec Color)[] swatches)
    {
        for (int i = 0; i < swatches.Length; i++)
        {
            AutoShape box = DocumentModelDecks.Box(slide.Shapes, (i % Columns * Cell) + 10, (i / Columns * Cell) + 10, 80, 80, 0, 0, 0);
            box.Format.Fill = Formatting.Fill.Solid(swatches[i].Color);
            box.Format.Line = null;
        }

        return [.. swatches.Select(static swatch => swatch.Name)];
    }
}
