// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>What the visible AI disclosure looks like on a slide (T40.24.04, RR-ENH-003). The slide without it is the reference, so the test needs no picture of PowerPoint.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-ENH-163")]
[Requirement("RR-ENH-003")]
public sealed class DisclosureVisualTests
{
    private static readonly VisualPage s_generated = new("powersharp-generated/disclosure", "slide", 1);
    private static readonly VisualPage s_byPerson = s_generated with { PageIndex = 2 };

    [TestMethod]
    [DataRow(RectAlignment.BottomRight, DisplayName = "default place")]
    [DataRow(RectAlignment.TopLeft)]
    [DataRow(RectAlignment.Bottom)]
    public void Stamp_DrawsTheTextAtItsPlaceAndNothingElse(RectAlignment position)
    {
        using Presentation deck = Deck();
        (RgbaImage before, RgbaImage other) = (Render(deck, s_generated), Render(deck, s_byPerson));

        AutoShape stamp = DisclosureStamper.Stamp(deck, new DisclosureOptions { Position = position }).Single();
        RgbaImage after = Render(deck, s_generated);

        Assert.AreEqual(0, ImageComparer.Compare(other, Render(deck, s_byPerson)).Pixels.MaxChannelDifference, "The slide of a person changed.");
        (int left, int top, int right, int bottom) = Changed(before, after);
        ShapeFrame frame = stamp.GetEffectiveFrame().Value;
        double scale = after.Width / deck.SlideSize.Width.ToPoints();

        // The edges of the text box are inside of pixels, which belong to it.
        Assert.IsTrue(
            left >= Math.Floor(frame.X.ToPoints() * scale) && top >= Math.Floor(frame.Y.ToPoints() * scale)
                && right <= Math.Ceiling((frame.X + frame.Width).ToPoints() * scale) && bottom <= Math.Ceiling((frame.Y + frame.Height).ToPoints() * scale),
            $"The pixels {left}, {top} to {right}, {bottom} are not inside of the text box {frame}.");

        // One line of 8 point text, which is 16 pixels here, of a legible length.
        Assert.IsInRange(8, 18, bottom - top);
        Assert.IsInRange(150, 260, right - left);

        // The text is at its side of the slide.
        Assert.AreEqual(position == RectAlignment.TopLeft, top < after.Height / 2);
        Assert.IsTrue(position switch
        {
            RectAlignment.TopLeft => left < after.Width / 10,
            RectAlignment.Bottom => Math.Abs(left + right - after.Width) <= 4,
            _ => right > after.Width * 9 / 10,
        });
    }

    // The text color of the theme, 1C2230, at 70% opacity over white is (96, 100, 110). A pixel that the text covers in part lies between that and white.
    [TestMethod]
    public void Text_HasTheColorAndOpacityOfTheOptions()
    {
        using Presentation deck = Deck();
        Assert.AreEqual(ColorSpec.FromSrgb(0x1C, 0x22, 0x30), deck.Masters[0].Theme.Colors.Dark1);
        RgbaImage before = Render(deck, s_generated);
        _ = DisclosureStamper.Stamp(deck);
        RgbaImage after = Render(deck, s_generated);

        (int left, int top, int right, int bottom) = Changed(before, after);
        int darkest = 255;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                (byte red, byte green, byte blue, byte alpha) = after[x, y];
                double coverage = (255 - red) / 158.9;
                Assert.AreEqual(255 - (coverage * 154.7), green, 1.5, $"Green of the pixel {x}, {y}");
                Assert.AreEqual(255 - (coverage * 144.9), blue, 1.5, $"Blue of the pixel {x}, {y}");
                Assert.AreEqual(255, alpha);
                darkest = Math.Min(darkest, red);
            }
        }

        Assert.IsInRange(95, 105, darkest);
    }

    [TestMethod]
    public void Remove_GivesTheSlideBack()
    {
        using Presentation deck = Deck();
        RgbaImage before = Render(deck, s_generated);
        _ = DisclosureStamper.Stamp(deck);

        Assert.AreEqual(1, DisclosureStamper.Remove(deck));

        Assert.AreEqual(0, ImageComparer.Compare(before, Render(deck, s_generated)).Pixels.MaxChannelDifference);
    }

    // Two slides with a box, of which a model made the first.
    private static Presentation Deck()
    {
        var deck = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[^1]);
            slide.Shapes.Shapes.Clear();
            AutoShape box = slide.Shapes.Shapes.AddAutoShape(
                PresetShape.Rectangle, new Rect2D(Length.FromPoints(200), Length.FromPoints(150), Length.FromPoints(400), Length.FromPoints(200)));
            box.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x20, 0x60, 0xC0));
        }

        var change = new AiChange(ElementRef.Of(deck.Slides[0].Shapes.Shapes[0]), AiChangeKind.Generated);
        _ = AiContentMarking.Mark(deck, new AiChangeSet("generateDeck", "model-1", new TestClock().GetUtcNow(), [change]));
        return deck;
    }

    private static RgbaImage Render(Presentation deck, VisualPage page)
    {
        return new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options }).Render(page, VisualSettings.Default);
    }

    private static (int Left, int Top, int Right, int Bottom) Changed(RgbaImage before, RgbaImage after)
    {
        (int left, int top, int right, int bottom) = (after.Width, after.Height, 0, 0);
        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                if (before[x, y] != after[x, y])
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
            }
        }

        Assert.IsGreaterThan(left, right, "Nothing changed.");
        return (left, top, right, bottom);
    }
}
