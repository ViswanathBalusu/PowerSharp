// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Imaging;

/// <summary>
/// A picture with every image effect at several parameters (T14.26.05). The first page has the effects on colors, the second one those on the alpha channel. The picture has a ramp of
/// colors, a ramp of grays, a ramp of alpha and flat fields.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-IMG-019")]
public sealed class ImageEffectVisualTests
{
    // The score is that of each picture.
    internal static readonly VisualFixture Fixture = new("image-effects", "Imaging", CreateDeck, 0.97) { Scope = ScoreScope.Shape, Margin = 0 };

    private const int Columns = 8;

    private static readonly (string Name, ImageEffect[] Effects)[] s_colors =
    [
        ("none", []),
        ("grayscale", [new GrayscaleEffect()]),
        ("two levels 25", [new BiLevelEffect(Percent(25))]),
        ("two levels 50", [new BiLevelEffect(Percent(50))]),
        ("two levels 75", [new BiLevelEffect(Percent(75))]),
        ("brighter 40", [new LuminanceEffect(Percent(40))]),
        ("darker 40", [new LuminanceEffect(Percent(-40))]),
        ("contrast 40", [new LuminanceEffect(default, Percent(40))]),
        ("contrast -40", [new LuminanceEffect(default, Percent(-40))]),
        ("washout", [new LuminanceEffect(Percent(70), Percent(-70))]),
        ("hue 90", [new HslEffect(Angle.FromDegrees(90), Percent(100), Percent(100))]),
        ("hsl 0 60 100", [new HslEffect(default, Percent(60), Percent(100))]),
        ("hsl 0 100 60", [new HslEffect(default, Percent(100), Percent(60))]),
        ("tint 50", [new TintEffect(Angle.FromDegrees(210), Percent(50))]),
        ("tint 100", [new TintEffect(Angle.FromDegrees(30), Percent(100))]),
        ("duotone", [new DuotoneEffect(Rgb(0x10, 0x20, 0x50), Rgb(0xFF, 0xF0, 0xC0))]),
        ("duotone reversed", [new DuotoneEffect(Rgb(0xFF, 0xFF, 0xFF), Rgb(0xA0, 0x20, 0x20))]),
        ("change red", [new ColorChangeEffect(Rgb(0xE0, 0x20, 0x20), Rgb(0x20, 0x60, 0xE0))]),
        ("change to clear", [new ColorChangeEffect(Rgb(0xE0, 0x20, 0x20), Rgb(0xE0, 0x20, 0x20).WithAlpha(Ratio.Zero))]),
        ("replace", [new ColorReplaceEffect(Rgb(0x20, 0x90, 0x60))]),
        ("overlay multiply", [new FillOverlayImageEffect(Fill.Solid(Rgb(0x60, 0xA0, 0xF0)), BlendMode.Multiply)]),
        ("overlay screen", [new FillOverlayImageEffect(Fill.Solid(Rgb(0x60, 0x30, 0x10)), BlendMode.Screen)]),
        ("overlay over", [new FillOverlayImageEffect(Fill.Solid(Rgb(0x60, 0xA0, 0xF0).WithAlpha(Percent(50))), BlendMode.Over)]),
        ("gray, brighter", [new GrayscaleEffect(), new LuminanceEffect(Percent(20), Percent(20))]),
    ];

    private static readonly (string Name, ImageEffect[] Effects)[] s_alpha =
    [
        ("none", []),
        ("alpha 25", [new AlphaModulateFixedEffect(Percent(25))]),
        ("alpha 60", [new AlphaModulateFixedEffect(Percent(60))]),
        ("alpha levels 30", [new AlphaBiLevelEffect(Percent(30))]),
        ("alpha levels 70", [new AlphaBiLevelEffect(Percent(70))]),
        ("alpha ceiling", [new AlphaCeilingEffect()]),
        ("alpha floor", [new AlphaFloorEffect()]),
        ("alpha inverse", [new AlphaInverseEffect()]),
        ("alpha replace 40", [new AlphaReplaceEffect(Percent(40))]),
        ("blur 2", [new BlurImageEffect(Length.FromPoints(2), false)]),
        ("blur 6", [new BlurImageEffect(Length.FromPoints(6), false)]),
        ("blur 4 grows", [new BlurImageEffect(Length.FromPoints(4))]),
        ("gray at 50", [new GrayscaleEffect(), new AlphaModulateFixedEffect(Percent(50))]),
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Pictures_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    /// <summary>An effect that is not drawn looks like the picture without one.</summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void EveryEffect_ChangesThePicture(int page)
    {
        using Presentation deck = Fixture.Load();
        RgbaImage image = Fixture.Render(deck, page);
        RgbaImage none = Picture("none");
        foreach ((string name, _) in (page == 1 ? s_colors : s_alpha)[1..])
        {
            Assert.IsGreaterThan(16, ImageComparer.Compare(none, Picture(name)).Pixels.MaxChannelDifference, name);
        }

        RgbaImage Picture(string name)
        {
            // Every column starts at a whole pixel.
            (int x, int y, int width, int height) = Fixture.Area(deck, VisualFixture.Shapes(deck, page).Single(shape => shape.Name == name), image);
            return image.Crop(x, y, width, height);
        }
    }

    private static Ratio Percent(double value)
    {
        return Ratio.FromPercent(value);
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        ImageReference image = deck.Images.Add(CreatePicture()).Reference;
        foreach ((string Name, ImageEffect[] Effects)[] effects in new[] { s_colors, s_alpha })
        {
            Slide slide = AddSlide(deck);
            for (int i = 0; i < effects.Length; i++)
            {
                double x = 32 + (i % Columns * 114);
                double y = 48 + (i / Columns * 160);
                AddLabel(slide, x, y - 18, 108, effects[i].Name);
                PictureFrame frame = slide.Shapes.Shapes.AddPicture(image, Bounds(x, y, 96, 96), PictureFit.Stretch);
                frame.Name = effects[i].Name;
                frame.Fill = frame.Fill with { Blip = frame.Fill.Blip.WithEffects(effects[i].Effects) };
            }
        }

        return deck;
    }

    // 96 x 96: hues, a gray ramp, an alpha ramp and four fields.
    private static byte[] CreatePicture()
    {
        using var image = RasterImage.Create(96, 96, PixelFormat.Rgba32);
        for (int y = 0; y < 96; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 96; x++)
            {
                byte ramp = (byte)(x * 255 / 95);
                (byte Red, byte Green, byte Blue, byte Alpha) color = y switch
                {
                    < 40 => (Hue(x), Hue(x + 64), Hue(x + 32), 255),
                    < 56 => (ramp, ramp, ramp, 255),
                    < 72 => (0x30, 0x60, 0xC0, ramp),
                    _ => (x / 24) switch
                    {
                        0 => (0xE0, 0x20, 0x20, 255),
                        1 => (0x20, 0xC0, 0x40, 128),
                        2 => (0xFF, 0xD0, 0x20, 255),
                        _ => (0, 0, 0, 0),
                    },
                };
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = color;
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgba));
        return stream.ToArray();

        static byte Hue(int x)
        {
            return (byte)Math.Clamp((Math.Abs((x % 96) - 48) - 16) * 255 / 16, 0, 255);
        }
    }
}
