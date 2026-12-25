// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Shapes;

/// <summary>
/// Connectors after Reroute, and shapes after Align, Distribute and the commands of the z-order (T09.23.04). For the comparison somebody gives the same commands in PowerPoint on the deck
/// <c>connectors-before</c>, which <c>POWERSHARP_VISUAL_OUT</c> writes beside the other one.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-SHP-006")]
[Requirement("TR-SHP-010")]
[Requirement("RR-SHP-019")]
public sealed class ConnectorArrangementTests
{
    internal static readonly VisualFixture Fixture = new("connectors", "Shapes", static () => CreateDeck(isArranged: true), 0.98);

    private static readonly ConnectorRouting[] s_routings = [ConnectorRouting.Straight, ConnectorRouting.Elbow, ConnectorRouting.Curved];

    // Where the second shape stands, from the first one at (20, 20): beside, below, diagonal both ways, and overlapping in one direction.
    private static readonly (double X, double Y)[] s_places = [(108, 20), (20, 104), (108, 104), (60, 96)];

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
    public void Results_LookAsInPowerPoint()
    {
        _ = new VisualFixture("connectors-before", "Shapes", static () => CreateDeck(isArranged: false), 0.98).Load();
        Fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    /// <summary>The commands did something: every connector had the wrong sites, and has others that are nearer to each other.</summary>
    [TestMethod]
    public void Reroute_ChangesEveryConnector()
    {
        using Presentation before = CreateDeck(isArranged: false);
        using Presentation after = CreateDeck(isArranged: true);
        Connector[] wrong = [.. before.Slides[0].Shapes.Shapes.OfType<Connector>()];
        Connector[] right = [.. after.Slides[0].Shapes.Shapes.OfType<Connector>()];

        Assert.HasCount(s_routings.Length * s_places.Length, right);
        for (int i = 0; i < right.Length; i++)
        {
            Assert.IsLessThan(Extent(wrong[i]), Extent(right[i]), right[i].Name);
        }

        static double Extent(Connector connector)
        {
            Size2D size = connector.GetEffectiveFrame().Value.Extent;
            return Math.Max(size.Width.ToPoints(), size.Height.ToPoints()) + Math.Min(size.Width.ToPoints(), size.Height.ToPoints());
        }
    }

    private static Presentation CreateDeck(bool isArranged)
    {
        var deck = Presentation.Create();
        Connectors(AddSlide(deck), isArranged);
        Arrangement(AddSlide(deck), isArranged);
        return deck;
    }

    private static void Connectors(Slide slide, bool isRerouted)
    {
        for (int row = 0; row < s_routings.Length; row++)
        {
            for (int column = 0; column < s_places.Length; column++)
            {
                double x = 10 + (column * 235);
                double y = 10 + (row * 175);
                AddLabel(slide, x, y, 200, s_routings[row].ToString());
                AutoShape first = AddShape(slide, "first", PresetShape.Rectangle, x + 20, y + 20, 60, 44, Blue);
                AutoShape second = AddShape(slide, "second", column == 3 ? PresetShape.Ellipse : PresetShape.RoundRectangle, x + s_places[column].X, y + s_places[column].Y, 60, 44, Green);

                // From the far side of one to the far side of the other.
                Connector connector = slide.Shapes.Shapes.AddConnector(s_routings[row], ConnectorEndpoint.To(first, column == 1 ? 0 : 1), ConnectorEndpoint.To(second, column == 1 ? 2 : column == 3 ? 4 : 3));
                connector.Name = $"{s_routings[row]} {column + 1}";
                connector.Format.Line = Line(2) with { Tail = new LineEnd(LineEndType.Triangle) };
                if (isRerouted)
                {
                    connector.Reroute();
                }
            }
        }
    }

    private static void Arrangement(Slide slide, bool isArranged)
    {
        ShapeAlignment[] alignments = [ShapeAlignment.Left, ShapeAlignment.Center, ShapeAlignment.Right, ShapeAlignment.Top, ShapeAlignment.Middle, ShapeAlignment.Bottom];
        for (int i = 0; i < alignments.Length; i++)
        {
            Shape[] shapes = Three(slide, "Align " + alignments[i], 10 + (i % 4 * 235), 10 + (i / 4 * 175));
            if (isArranged)
            {
                slide.Shapes.Align(shapes, alignments[i]);
            }
        }

        foreach (DistributeDirection direction in new[] { DistributeDirection.Horizontal, DistributeDirection.Vertical })
        {
            Shape[] shapes = Three(slide, "Distribute " + direction, 10 + ((2 + (int)direction) * 235), 185);
            if (isArranged)
            {
                slide.Shapes.Distribute(shapes, direction);
            }
        }

        string[] orders = ["Bring to front", "Bring forward", "Send backward", "Send to back"];
        for (int i = 0; i < orders.Length; i++)
        {
            double x = 10 + (i * 235);
            AddLabel(slide, x, 360, 200, orders[i] + ": the orange one");
            var pile = new Shape[4];
            for (int j = 0; j < pile.Length; j++)
            {
                bool isMoved = j == (i < 2 ? 1 : 2);
                pile[j] = AddShape(slide, "pile", j % 2 == 0 ? PresetShape.Rectangle : PresetShape.Ellipse, x + 10 + (j * 24), 384 + (j * 18), 84, 60, isMoved ? Orange : j == 0 ? Blue : j == 3 ? Green : Pale);
                ((AutoShape)pile[j]).Format.Line = Line(1);
            }

            if (isArranged)
            {
                Shape moved = pile[i < 2 ? 1 : 2];
                Action<Shape> command = i switch
                {
                    0 => slide.Shapes.Shapes.BringToFront,
                    1 => slide.Shapes.Shapes.BringForward,
                    2 => slide.Shapes.Shapes.SendBackward,
                    _ => slide.Shapes.Shapes.SendToBack,
                };
                command(moved);
            }
        }
    }

    // Three shapes of different sizes, one of them turned, with other gaps between them.
    private static Shape[] Three(Slide slide, string name, double x, double y)
    {
        AddLabel(slide, x, y, 200, name);
        AutoShape turned = AddShape(slide, name, PresetShape.Rectangle, x + 62, y + 74, 56, 26, Orange);
        turned.Transform = turned.Transform! with { Rotation = Angle.FromDegrees(30) };
        return [AddShape(slide, name, PresetShape.Rectangle, x + 10, y + 24, 48, 32, Blue), turned, AddShape(slide, name, PresetShape.Ellipse, x + 150, y + 112, 60, 44, Green)];
    }
}
