// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.DocumentModel.PowerPointReference;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>
/// Pen and highlighter ink against the picture that PowerPoint exported of the same deck (T15.22.02, TR-MED-007). The picture is a corpus file;
/// without it the test is inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class InkVisualTests
{
    private const double MinimumSsim = 0.95;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-MED-007")]
    public void PenAndHighlighter_LookAsInPowerPoint()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        _ = slide.Shapes.Shapes.AddInk([Wave("C00000", 3, 1, false), Wave("0070C0", 6, 2, false), Wave("FFFF00", 16, 3, true), Wave("000000", 1, 4, false)]);

        RasterImage[] actual = Render(deck, "media-ink");
        RasterImage[] expected = Load("media-ink", actual.Length, "fixture-media-objects");

        double ssim = Ssim(expected[^1], actual[^1]);
        TestContext.WriteLine(FormattableString.Invariant($"media-ink: SSIM {ssim:0.0000}"));
        Assert.IsGreaterThanOrEqualTo(MinimumSsim, ssim);
    }

    private static InkTrace Wave(string color, double width, int row, bool highlighter)
    {
        var pen = new InkBrush(
            null, ColorSpec.FromHex(color), Length.FromPoints(width), Length.FromPoints(width), highlighter ? InkTip.Rectangle : InkTip.Ellipse,
            Ratio.FromFraction(highlighter ? 0.5 : 0), highlighter, true, false, true, InkEffect.None, null);
        InkPoint[] points = [.. Enumerable.Range(0, 120).Select(i => new InkPoint(Length.FromPoints(80 + (i * 6.0)), Length.FromPoints((row * 100.0) + (30 * Math.Sin(i / 9.0))), null, null))];
        return new InkTrace(null, pen, points, null, null);
    }
}
