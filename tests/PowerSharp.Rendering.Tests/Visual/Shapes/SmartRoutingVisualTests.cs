// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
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

namespace PowerSharp.Rendering.Tests.Visual.Shapes;

/// <summary>
/// Draws 50 diagrams whose connectors go around the shapes (T09.25.06, FR-SHP-189). A diagram is drawn without and with its connector, so what differs is the connector, and none of that may
/// be inside of a shape. PowerPoint has no such route, so there is no picture of it to compare with.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("FR-SHP-189")]
public sealed class SmartRoutingVisualTests
{
    private const int Diagrams = 50;
    private const int Columns = 6;
    private const int Rows = 5;
    private static readonly RerouteOptions s_smart = new() { Routing = ConnectorRouting.Smart };

    /// <summary>Gets the numbers of the diagrams.</summary>
    public static IEnumerable<object[]> Numbers => Enumerable.Range(0, Diagrams).Select(static number => new object[] { number });

    [TestMethod]
    [DynamicData(nameof(Numbers))]
    public void AConnector_CrossesNoShape(int number)
    {
        using var deck = Presentation.Create();
        List<Rect2D> boxes = Draw(deck, number, out Shape first, out Shape last);
        RgbaImage before = Render(deck);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        Connector connector = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(first, 0), ConnectorEndpoint.To(last, 0));
        connector.Format.Line = new LineProperties { Fill = Fill.Solid(ColorSpec.FromSrgb(0xC0, 0x20, 0x20)) };

        connector.Reroute(s_smart);

        Assert.AreEqual((first.Id, last.Id), (connector.Start!.Value.ShapeId, connector.End!.Value.ShapeId));
        RgbaImage after = Render(deck);
        double scale = after.Width / deck.SlideSize.Width.ToPoints();
        List<(int X, int Y)> line = Changed(before, after);
        Assert.IsGreaterThan(20, line.Count, "The connector is not drawn.");
        (int X, int Y)[] crossing = [.. line.Where(pixel => boxes.Exists(box => IsInside(box, pixel, scale)))];
        Assert.IsEmpty(crossing, string.Create(CultureInfo.InvariantCulture, $"Diagram {number}: {crossing.Length} pixels of the connector are inside of a shape."));
    }

    // The elbow of PowerPoint goes through shapes in many of the diagrams, or they would prove nothing.
    [TestMethod]
    public void TheDiagrams_NeedARouteAroundTheirShapes()
    {
        int crossed = 0;
        for (int number = 0; number < Diagrams; number++)
        {
            using var deck = Presentation.Create();
            List<Rect2D> boxes = Draw(deck, number, out Shape first, out Shape last);
            RgbaImage before = Render(deck);
            Connector connector = deck.Slides[0].Shapes.Shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(first, 0), ConnectorEndpoint.To(last, 0));
            connector.Format.Line = new LineProperties { Fill = Fill.Solid(ColorSpec.FromSrgb(0xC0, 0x20, 0x20)) };
            connector.Reroute();
            RgbaImage after = Render(deck);
            double scale = after.Width / deck.SlideSize.Width.ToPoints();
            crossed += Changed(before, after).Exists(pixel => boxes.Exists(box => IsInside(box, pixel, scale))) ? 1 : 0;
        }

        Assert.IsGreaterThan(Diagrams / 2, crossed);
    }

    // Boxes in the cells of a grid, some missing, each of its own size and place in its cell, and two of them far from each other to join. The gaps are wider than twice the padding of a route.
    private static List<Rect2D> Draw(Presentation deck, int number, out Shape first, out Shape last)
    {
        var random = new Random(number);
        ShapeCollection shapes = deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes;
        shapes.Clear();
        double width = deck.SlideSize.Width.ToPoints() / Columns;
        double height = deck.SlideSize.Height.ToPoints() / Rows;
        int from = random.Next(Rows) * Columns;
        int to = (random.Next(Rows) * Columns) + Columns - 1;
        List<Rect2D> boxes = [];
        (Shape? one, Shape? other) = (null, null);
        for (int cell = 0; cell < Columns * Rows; cell++)
        {
            bool isEnd = cell == from || cell == to;
            if (!isEnd && random.Next(5) == 0)
            {
                continue;
            }

            double boxWidth = width * (0.4 + (0.2 * random.NextDouble()));
            double boxHeight = height * (0.35 + (0.2 * random.NextDouble()));
            double x = (cell % Columns * width) + 14 + ((width - boxWidth - 28) * random.NextDouble());
            double y = (cell / Columns * height) + 14 + ((height - boxHeight - 28) * random.NextDouble());
            var box = new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(boxWidth), Length.FromPoints(boxHeight));
            AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, box);
            shape.Format.Fill = Fill.Solid(isEnd ? ColorSpec.FromSrgb(0x20, 0x60, 0xC0) : ColorSpec.FromSrgb(0xB0, 0xB8, 0xC0));
            boxes.Add(box);
            one = cell == from ? shape : one;
            other = cell == to ? shape : other;
        }

        (first, last) = (one!, other!);
        return boxes;
    }

    // Two pixels of the edge belong to the line that ends there.
    private static bool IsInside(Rect2D box, (int X, int Y) pixel, double scale)
    {
        return pixel.X >= (box.X.ToPoints() * scale) + 2 && pixel.X + 1 <= ((box.X + box.Width).ToPoints() * scale) - 2
            && pixel.Y >= (box.Y.ToPoints() * scale) + 2 && pixel.Y + 1 <= ((box.Y + box.Height).ToPoints() * scale) - 2;
    }

    private static RgbaImage Render(Presentation deck)
    {
        var page = new VisualPage("powersharp-generated/smart-routing", "slide", 1);
        return new ManagedRasterVisualRenderer(_ => deck, new RenderOptions { Fonts = TestFonts.Options }).Render(page, VisualSettings.Default);
    }

    private static List<(int X, int Y)> Changed(RgbaImage before, RgbaImage after)
    {
        List<(int X, int Y)> changed = [];
        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                if (before[x, y] != after[x, y])
                {
                    changed.Add((x, y));
                }
            }
        }

        return changed;
    }
}
