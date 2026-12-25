// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Formatting;

/// <summary>The six types of line ends in nine sizes on lines of three widths, straight and curved (T10.09.05). A page has one width, a row one type.</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-FMT-007")]
[Requirement("RR-FMT-024")]
public sealed class ArrowheadVisualTests
{
    private const double Column = 105;
    private const double Row = 88;

    internal static readonly VisualFixture Fixture = new("arrowheads", "Formatting", CreateDeck, 0.98) { Scope = ScoreScope.Shape };

    private static readonly double[] s_widths = [1, 3, 6];
    private static readonly LineEndType[] s_types = [LineEndType.None, LineEndType.Triangle, LineEndType.Stealth, LineEndType.Diamond, LineEndType.Oval, LineEndType.Arrow];
    private static readonly LineEndSize[] s_sizes = [LineEndSize.Small, LineEndSize.Medium, LineEndSize.Large];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Pages_LookAsExpected(int page)
    {
        Fixture.AssertExpected(page);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Lines_LookAsInPowerPoint()
    {
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    /// <summary>The scores are those of the lines: one head of another size is far below what is asked for, and the other lines are equal.</summary>
    [TestMethod]
    public void OneOtherHead_IsFoundAndNamed()
    {
        using Presentation deck = Fixture.Load();
        RgbaImage expected = Fixture.Render(deck, 2);
        Shape changed = VisualFixture.Shapes(deck, 2).Single(static shape => shape.Name == "straight Triangle Large Large");
        ((AutoShape)changed).Format.Line = ((AutoShape)changed).Format.Line! with { Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Small, LineEndSize.Small) };

        RgbaImage actual = Fixture.Render(deck, 2);

        IReadOnlyList<string> faults = Fixture.Faults(deck, 2, expected, actual, out string report);
        Assert.HasCount(1, faults, report);
        Assert.Contains("straight Triangle Large Large", faults[0]);
        Assert.IsNotEmpty(ExpectedPictures.Compare(expected, actual));
    }

    private static Presentation CreateDeck()
    {
        var deck = Presentation.Create();
        foreach (double width in s_widths)
        {
            Slide slide = AddSlide(deck);
            for (int row = 0; row < s_types.Length; row++)
            {
                for (int column = 0; column < 9; column++)
                {
                    LineEnd end = new(s_types[row], s_sizes[column / 3], s_sizes[column % 3]);
                    LineProperties line = Line(width) with { Head = end, Tail = end };
                    string name = $"{end.Type} {end.Width} {end.Length}";
                    double x = 24 + (column * Column);
                    double y = 24 + (row * Row);
                    AddShape(slide, "straight " + name, PresetShape.Line, x, y, 72, 0).Format.Line = line;

                    // An arch whose tangent turns below the head.
                    AutoShape curve = AddShape(slide, "curved " + name, PresetShape.Rectangle, x, y + 26, 72, 26);
                    curve.Geometry = CustomGeometry.FromSvgPathData("M0,34 C0,0 72,0 72,34");
                    curve.Transform = curve.Transform! with { Offset = new Point2D(Length.FromPoints(x), Length.FromPoints(y + 26)) };
                    curve.Format.Line = line;
                }
            }
        }

        return deck;
    }
}
