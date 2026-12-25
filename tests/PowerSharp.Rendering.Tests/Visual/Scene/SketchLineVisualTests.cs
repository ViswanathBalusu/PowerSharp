// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Scene;

/// <summary>
/// The three styles of sketched lines on a rectangle, an ellipse and an open line in three widths (T24.23.03). The noise is not that of PowerPoint, so a comparison with it blurs both
/// pictures and looks at the amount of ink.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-SCN-107")]
public sealed class SketchLineVisualTests
{
    /// <summary>The similarity after a blur of 4 pixels (T24.23.03).</summary>
    private const double MinimumBlurredSsim = 0.85;

    /// <summary>How much more or less ink a line may have than in PowerPoint (T24.23.03).</summary>
    private const double MostInkDifference = 0.15;

    internal static readonly VisualFixture Fixture = new("sketch-lines", "Scene", CreateDeck, MinimumBlurredSsim) { Scope = ScoreScope.Shape, Margin = 14, Blur = 4, InkTolerance = MostInkDifference };

    private static readonly LineSketchType[] s_styles = [LineSketchType.Curved, LineSketchType.Freehand, LineSketchType.Scribble];
    private static readonly double[] s_widths = [1, 3, 6];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Page_LooksAsExpected()
    {
        Fixture.AssertExpected(1);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Lines_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    /// <summary>
    /// The amount of ink is the same with other noise and not with another width. The similarity after the blur forgives other noise only where the waves are small: a freehand or scribbled line of 3 or 6 pt
    /// moves by more than the blur, and is as different from itself with another seed as 0.51.
    /// </summary>
    [TestMethod]
    public void TheComparison_ForgivesOtherNoise_AndNotAnotherWidth()
    {
        using Presentation deck = Fixture.Load();
        RgbaImage expected = Fixture.Render(deck, 1);
        Change(static line => line with { Sketch = new LineSketch(line.Sketch!.Type, line.Sketch.Seed + 1000) });
        RgbaImage noise = Fixture.Render(deck, 1);
        Change(static line => line with { Width = line.Width * 1.5 });
        RgbaImage width = Fixture.Render(deck, 1);

        Assert.IsNotEmpty(ExpectedPictures.Compare(expected, noise));
        IReadOnlyList<VisualFixture.Score> scores = Fixture.Compare(deck, 1, expected, noise);
        Assert.HasCount(27, scores);
        foreach (VisualFixture.Score score in scores)
        {
            Assert.IsLessThanOrEqualTo(MostInkDifference, Math.Abs(score.Ink - 1), score.ToString());
            if (score.Name.Contains("Curved", StringComparison.Ordinal) || score.Name.Contains(" 1 pt", StringComparison.Ordinal))
            {
                Assert.IsGreaterThanOrEqualTo(MinimumBlurredSsim, score.Ssim, score.ToString());
            }
        }

        Assert.HasCount(27, Fixture.Faults(deck, 1, noise, width, out _));

        void Change(Func<LineProperties, LineProperties> change)
        {
            foreach (AutoShape shape in VisualFixture.Shapes(deck, 1).Cast<AutoShape>())
            {
                shape.Format.Line = change(shape.Format.Line!);
            }
        }
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        Slide slide = AddSlide(deck);
        for (int style = 0; style < s_styles.Length; style++)
        {
            AddLabel(slide, 24, 10 + (style * 176), 200, s_styles[style].ToString());
            for (int width = 0; width < s_widths.Length; width++)
            {
                for (int outline = 0; outline < 3; outline++)
                {
                    double x = 30 + (width * 310) + (outline * 102);
                    double y = 36 + (style * 176);
                    string name = $"{s_styles[style]} {s_widths[width]} pt {outline switch { 0 => "rectangle", 1 => "ellipse", _ => "open line" }}";
                    AutoShape shape = AddShape(slide, name, outline == 1 ? PresetShape.Ellipse : PresetShape.Rectangle, x, y, 78, 118);
                    if (outline == 2)
                    {
                        shape.Geometry = CustomGeometry.FromSvgPathData("M0,118 C10,20 30,0 39,59 L58,100 L78,0");
                    }

                    shape.Format.Line = Line(s_widths[width]) with { Sketch = new LineSketch(s_styles[style], (uint)(1 + (style * 9) + (width * 3) + outline)) };
                }
            }
        }

        return deck;
    }
}
