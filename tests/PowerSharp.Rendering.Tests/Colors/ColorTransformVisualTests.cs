// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Colors;

/// <summary>
/// The color transforms against PowerPoint (spec 04 sections 6.8 and 6.10, TR-CORE-005): a deck of swatches with one transform each, and with lists of two to five, which show in which
/// space each transform works and what is clamped between the steps.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("TR-CORE-005")]
[Requirement("FR-CORE-163")]
[Requirement("FR-CORE-176")]
public sealed class ColorTransformVisualTests
{
    private const string Feature = "color-transforms";

    // The rounding of exact halves (FR-CORE-198) is a difference of one.
    private const int Limit = 1;

    // Swatches of slide 2 whose second step ends within a rounding error of white, from which the next step takes a hue or none: FFFFFF greenOff 30% gray redOff 35% lum 53%, and
    // ECAA13 lumOff 50% lumOff -35%. The last bit of the arithmetic decides. Of 60 other colors whose luminance becomes exactly 1 in this way, PowerPoint 16.0 kept the hue of 23; it
    // kept all 60 one step of 255 below and none one step above.
    private static readonly string[] s_undecided = ["Swatch 505", "Swatch 2875"];

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(1, 2196, DisplayName = "one transform")]
    [DataRow(2, 3600, DisplayName = "lists of transforms")]
    public void EverySwatch_HasTheColorOfPowerPoint(int number, int count)
    {
        using Presentation deck = PowerPointRenders.Deck(Feature);
        Slide slide = deck.Slides[number - 1];
        RgbaImage expected = PowerPointRenders.Reference(Feature, number);
        RgbaImage actual = PowerPointRenders.Render(slide);
        double scale = PowerPointRenders.Width / deck.SlideSize.Width.ToPoints();
        AutoShape[] swatches = [.. slide.Shapes.Shapes.OfType<AutoShape>()];
        List<string> faults = [];
        foreach (AutoShape swatch in swatches)
        {
            if (number == 2 && s_undecided.Contains(swatch.Name))
            {
                continue;
            }

            Rect2D bounds = swatch.GetSlideBounds();
            int x = (int)((bounds.X.ToPoints() + (bounds.Width.ToPoints() / 2)) * scale);
            int y = (int)((bounds.Y.ToPoints() + (bounds.Height.ToPoints() / 2)) * scale);
            (byte r, byte g, byte b, _) = expected[x, y];
            (byte red, byte green, byte blue, _) = actual[x, y];
            if (Math.Max(Math.Abs(r - red), Math.Max(Math.Abs(g - green), Math.Abs(b - blue))) > Limit)
            {
                faults.Add($"{swatch.Name} {(swatch.Format.Fill as SolidFill)?.Color}: {red},{green},{blue} instead of {r},{g},{b}");
            }
        }

        Assert.HasCount(count, swatches);
        Assert.IsEmpty(faults, $"{faults.Count} of {count} swatches differ:\n{string.Join('\n', faults.Take(20))}");
    }
}
