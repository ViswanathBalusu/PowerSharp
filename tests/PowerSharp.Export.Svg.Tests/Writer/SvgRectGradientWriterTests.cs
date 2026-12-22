// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the rectangle gradient writer (T29.04.02, FR-SVG-029, FR-SVG-030, RR-SVG-002). The expected colors do not come from the library: a small reader paints the output the way an SVG renderer does
/// (the topmost element that covers a point, a linear gradient by projection on its axis, the transform of a group) and the result is compared with the formula of spec 03 section 6.5, written out here
/// from its text (the distance past the nearer focus edge over the room to the bounds on each axis, the larger of the two, no room meaning 1). The visual scenes in three browsers wait for the browser corpus (TR-SVG-004).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgRectGradientWriterTests
{
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\">";
    private const double Tolerance = 2.0 / 255.0;

    private static readonly SizeF s_page = new(400f, 400f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly string[] s_axisAttributes = ["x1", "y1", "x2", "y2"];

    private static GradientStops RedBlue()
    {
        return GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, s_blue)]);
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static Path Transformed(Path path, Matrix3x2 matrix)
    {
        var builder = new PathBuilder();
        ReadOnlySpan<Vector2> points = path.Points;
        for (int i = 0; i < points.Length; i++)
        {
            var p = Vector2.Transform(points[i], matrix);
            _ = i == 0 ? builder.MoveTo(p) : builder.LineTo(p);
        }

        return builder.Close().ToPath();
    }

    private static DisplayListBuilder Page()
    {
        return new DisplayListBuilder(s_page);
    }

    private static void Fill(DisplayListBuilder builder, Path path, Paint paint, FillRule rule = FillRule.NonZero)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(paint), rule);
    }

    private static RectGradientPaint RectPaint(RectangleF focus, RectangleF bounds, GradientStops? stops = null, GradientSpace space = GradientSpace.Srgb, Matrix3x2? transform = null)
    {
        return new RectGradientPaint(focus, bounds, stops ?? RedBlue(), space, transform: transform);
    }

    // The definitions and the body, between <svg> and </svg>.
    private static string Emit(DisplayListBuilder builder, bool splitRectGradients = true, SvgProfile profile = SvgProfile.Svg11, int decimals = 4)
    {
        var definitions = new SvgDefinitions();
        var body = new SvgPageBuffer(decimals);
        new SvgPageEmitter(body, definitions, accessibility: false, profile: profile, splitRectGradients: splitRectGradients).EmitPage(builder.Build());
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    private static XElement Parse(string markup)
    {
        return XDocument.Parse(Open + markup + "</svg>").Root!;
    }

    // ------------------------------------------------------------------ the reference: spec 03 section 6.5

    // The distance past the nearer focus edge over the room from that edge to the bounds, on one axis; no room means 1.
    private static double Axis(double value, double focusMin, double focusMax, double boundsMin, double boundsMax)
    {
        if (value >= focusMin && value <= focusMax)
        {
            return 0.0;
        }

        double distance = value < focusMin ? focusMin - value : value - focusMax;
        double room = value < focusMin ? focusMin - boundsMin : boundsMax - focusMax;
        return room > 0.0 ? Math.Min(1.0, distance / room) : 1.0;
    }

    private static double ReferenceT(RectangleF focus, RectangleF bounds, double x, double y)
    {
        return Math.Max(
            Axis(x, focus.Left, focus.Right, bounds.Left, bounds.Right),
            Axis(y, focus.Top, focus.Bottom, bounds.Top, bounds.Bottom));
    }

    // Red to blue in sRGB, the stops of RedBlue().
    private static (double R, double G, double B) ReferenceColor(double t)
    {
        return (1.0 - t, 0.0, t);
    }

    // ------------------------------------------------------------------ a reader that paints the output like a renderer

    private sealed class Painter
    {
        private readonly XElement _root;
        private readonly Dictionary<string, XElement> _gradients = [];

        public Painter(string markup)
        {
            _root = Parse(markup);
            foreach (XElement gradient in _root.Descendants().Where(static e => e.Name.LocalName == "linearGradient"))
            {
                _gradients[(string)gradient.Attribute("id")!] = gradient;
            }
        }

        // The color of the topmost element that covers the point, or null when none does. Clip paths hold the shape, which the caller keeps the points inside of.
        public (double R, double G, double B)? Sample(double x, double y)
        {
            (double, double, double)? result = null;
            foreach (XElement child in _root.Elements().Where(static e => e.Name.LocalName != "defs"))
            {
                Walk(child, x, y, ref result);
            }

            return result;
        }

        private void Walk(XElement element, double x, double y, ref (double, double, double)? result)
        {
            switch (element.Name.LocalName)
            {
                case "g":
                    {
                        (double px, double py) = (x, y);
                        if (element.Attribute("transform") is { } transform)
                        {
                            Matrix3x2 matrix = ParseMatrix((string)transform);
                            Assert.IsTrue(Matrix3x2.Invert(matrix, out Matrix3x2 inverse));
                            var mapped = Vector2.Transform(new Vector2((float)x, (float)y), inverse);
                            (px, py) = (mapped.X, mapped.Y);
                        }

                        foreach (XElement child in element.Elements())
                        {
                            Walk(child, px, py, ref result);
                        }

                        break;
                    }

                case "rect":
                    {
                        double left = Number(element, "x");
                        double top = Number(element, "y");
                        if (x >= left && x <= left + Number(element, "width") && y >= top && y <= top + Number(element, "height"))
                        {
                            result = ColorAt(element, x, y);
                        }

                        break;
                    }

                case "path":
                    if (Contains(ParsePolygon((string)element.Attribute("d")!), x, y))
                    {
                        result = ColorAt(element, x, y);
                    }

                    break;
                default:
                    break;
            }
        }

        private (double R, double G, double B) ColorAt(XElement element, double x, double y)
        {
            string fill = (string)element.Attribute("fill")!;
            Assert.IsNull(element.Attribute("fill-opacity"));
            if (!fill.StartsWith("url(#", StringComparison.Ordinal))
            {
                return Hex(fill);
            }

            XElement gradient = _gradients[fill["url(#".Length..^1]];
            Assert.IsNull(gradient.Attribute("gradientTransform"), "A wedge gradient is in paint space, which the group of the paint transform provides.");
            Assert.IsNull(gradient.Attribute("spreadMethod"), "Pad is the default.");
            double x1 = Number(gradient, "x1");
            double y1 = Number(gradient, "y1");
            double dx = Number(gradient, "x2") - x1;
            double dy = Number(gradient, "y2") - y1;
            double t = Math.Clamp((((x - x1) * dx) + ((y - y1) * dy)) / ((dx * dx) + (dy * dy)), 0.0, 1.0);
            var stops = gradient.Elements().Select(static s => (Offset: Number(s, "offset"), Color: Hex((string)s.Attribute("stop-color")!))).ToList();
            if (t <= stops[0].Offset)
            {
                return stops[0].Color;
            }

            for (int i = 1; i < stops.Count; i++)
            {
                if (t <= stops[i].Offset)
                {
                    double f = (t - stops[i - 1].Offset) / (stops[i].Offset - stops[i - 1].Offset);
                    (double r0, double g0, double b0) = stops[i - 1].Color;
                    (double r1, double g1, double b1) = stops[i].Color;
                    return (r0 + ((r1 - r0) * f), g0 + ((g1 - g0) * f), b0 + ((b1 - b0) * f));
                }
            }

            return stops[^1].Color;
        }
    }

    private static double Number(XElement element, string name)
    {
        return double.Parse((string)element.Attribute(name)!, CultureInfo.InvariantCulture);
    }

    private static (double R, double G, double B) Hex(string color)
    {
        Assert.AreEqual(7, color.Length);
        return (Convert.ToInt32(color.Substring(1, 2), 16) / 255.0, Convert.ToInt32(color.Substring(3, 2), 16) / 255.0, Convert.ToInt32(color.Substring(5, 2), 16) / 255.0);
    }

    private static Matrix3x2 ParseMatrix(string value)
    {
        Assert.StartsWith("matrix(", value);
        float[] n = [.. value["matrix(".Length..^1].Split(' ').Select(static s => float.Parse(s, CultureInfo.InvariantCulture))];
        return new Matrix3x2(n[0], n[1], n[2], n[3], n[4], n[5]);
    }

    // M x yL x y…Z of the writer: absolute lines only.
    private static List<(double X, double Y)> ParsePolygon(string d)
    {
        var points = new List<(double, double)>();
        foreach (Match match in Regex.Matches(d, @"[ML]\s*(-?[0-9.]+)\s+(-?[0-9.]+)"))
        {
            points.Add((double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)));
        }

        Assert.IsGreaterThanOrEqualTo(3, points.Count);
        return points;
    }

    private static bool Contains(List<(double X, double Y)> polygon, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            if ((polygon[i].Y > y) != (polygon[j].Y > y)
                && x < ((polygon[j].X - polygon[i].X) * (y - polygon[i].Y) / (polygon[j].Y - polygon[i].Y)) + polygon[i].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    // Paints the page and compares a grid of points of paint space (mapped to the page by `toPage`) with the display-list formula.
    private static void AssertColors(string markup, RectangleF focus, RectangleF bounds, RectangleF area, Matrix3x2 toPage, int steps = 23)
    {
        var painter = new Painter(markup);
        int checkedPoints = 0;
        int skipped = 0;
        for (int i = 0; i <= steps; i++)
        {
            for (int j = 0; j <= steps; j++)
            {
                // A grid over the area, inset by a hair so that no point lies on the edge of the shape.
                double px = area.Left + (0.001 * area.Width) + (((double)i / steps) * 0.998 * area.Width);
                double py = area.Top + (0.001 * area.Height) + (((double)j / steps) * 0.998 * area.Height);
                var page = Vector2.Transform(new Vector2((float)px, (float)py), toPage);
                if (NearACornerLine(focus, bounds, px, py))
                {
                    skipped++;
                    continue;
                }

                (double R, double G, double B)? actual = painter.Sample(page.X, page.Y);
                Assert.IsNotNull(actual, $"Nothing paints ({px}, {py}).");
                (double r, double g, double b) = ReferenceColor(ReferenceT(focus, bounds, px, py));
                Assert.AreEqual(r, actual.Value.R, Tolerance, $"red at ({px}, {py})");
                Assert.AreEqual(g, actual.Value.G, Tolerance, $"green at ({px}, {py})");
                Assert.AreEqual(b, actual.Value.B, Tolerance, $"blue at ({px}, {py})");
                checkedPoints++;
            }
        }

        Assert.AreEqual((steps + 1) * (steps + 1), checkedPoints + skipped);
        Assert.IsLessThan(checkedPoints / 10, skipped);
    }

    // Within a wedge's overlap across a corner line (0.05 points wide) the wedge on top is the neighbour's, whose color differs from the formula by at most 0.05 times the gradient there:
    // not a color error but the price of hiding the seam, and sub-pixel at any zoom that matters. The grid skips those points; the line itself is where both wedges agree.
    private static bool NearACornerLine(RectangleF focus, RectangleF bounds, double x, double y)
    {
        bool left = focus.Left > bounds.Left;
        bool right = focus.Right < bounds.Right;
        bool top = focus.Top > bounds.Top;
        bool bottom = focus.Bottom < bounds.Bottom;

        // A corner line separates two wedges, so it exists, and has an overlap, only where both sides have room.
        var lines = new List<(double Fx, double Fy, double Bx, double By)>();
        if (left && top)
        {
            lines.Add((focus.Left, focus.Top, bounds.Left, bounds.Top));
        }

        if (right && top)
        {
            lines.Add((focus.Right, focus.Top, bounds.Right, bounds.Top));
        }

        if (left && bottom)
        {
            lines.Add((focus.Left, focus.Bottom, bounds.Left, bounds.Bottom));
        }

        if (right && bottom)
        {
            lines.Add((focus.Right, focus.Bottom, bounds.Right, bounds.Bottom));
        }
        foreach ((double fx, double fy, double bx, double by) in lines)
        {
            double dx = bx - fx;
            double dy = by - fy;
            double length = Math.Sqrt((dx * dx) + (dy * dy));
            if (length == 0.0)
            {
                continue;
            }

            double along = (((x - fx) * dx) + ((y - fy) * dy)) / length;
            double across = Math.Abs(((x - fx) * dy) - ((y - fy) * dx)) / length;
            if (along >= -0.1 && across < 0.08)
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ the decomposition as markup (FR-SVG-029)

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void ARectGradient_IsClippedWedgesAndAFocusFill_InPaintSpace()
    {
        DisplayListBuilder builder = Page();
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds));

        XElement root = Parse(Emit(builder));

        // One clip path with the shape; its group holds the focus fill and the four wedges, left, right, top, bottom, in that order.
        XElement clipPath = root.Elements().Single(static e => e.Name.LocalName == "defs").Elements().Single(static e => e.Name.LocalName == "clipPath");
        Assert.AreEqual("cp1", (string?)clipPath.Attribute("id"));
        XElement group = root.Elements().Single(static e => e.Name.LocalName == "g");
        Assert.AreEqual("url(#cp1)", (string?)group.Attribute("clip-path"));
        List<XElement> shapes = [.. group.Elements()];
        Assert.HasCount(5, shapes);

        // The focus rectangle is grown by the overlap on every side that has a wedge, and has the color at t = 0, below the wedges.
        Assert.AreEqual("rect", shapes[0].Name.LocalName);
        Assert.AreEqual(3.95, Number(shapes[0], "x"), 1e-4);
        Assert.AreEqual(3.95, Number(shapes[0], "y"), 1e-4);
        Assert.AreEqual(2.1, Number(shapes[0], "width"), 1e-4);
        Assert.AreEqual(2.1, Number(shapes[0], "height"), 1e-4);
        Assert.AreEqual("#ff0000", (string?)shapes[0].Attribute("fill"));

        // The axes run from the focus to the bounds, perpendicular to the inner edge of each wedge.
        List<XElement> gradients = [.. root.Elements().Single(static e => e.Name.LocalName == "defs").Elements().Where(static e => e.Name.LocalName == "linearGradient")];
        Assert.HasCount(4, gradients);
        string[] expectedAxes = ["4 5 0 5", "6 5 10 5", "5 4 5 0", "5 6 5 10"];
        for (int i = 0; i < 4; i++)
        {
            XElement gradient = gradients[i];
            Assert.AreEqual(expectedAxes[i], string.Join(' ', s_axisAttributes.Select(name => (string)gradient.Attribute(name)!)));
            Assert.AreEqual("userSpaceOnUse", (string?)gradient.Attribute("gradientUnits"));
            Assert.AreEqual($"url(#{(string)gradient.Attribute("id")!})", (string?)shapes[i + 1].Attribute("fill"));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    [Requirement("RR-SVG-002")]
    public void ACenteredFocus_GivesTheColorsOfTheFormula()
    {
        DisplayListBuilder builder = Page();
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds));

        AssertColors(Emit(builder), focus, bounds, new RectangleF(0f, 0f, 10f, 10f), Matrix3x2.Identity);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    [Requirement("RR-SVG-002")]
    public void AnOffCenterFocus_WithUnequalMargins_GivesTheColorsOfTheFormula()
    {
        DisplayListBuilder builder = Page();
        var focus = new RectangleF(1f, 6f, 3f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds));

        AssertColors(Emit(builder), focus, bounds, new RectangleF(0f, 0f, 10f, 10f), Matrix3x2.Identity);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    [Requirement("RR-SVG-002")]
    public void AFocusInACornerOrOnAnEdge_NeedsOnlyTheWedgesThatHaveRoom()
    {
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        RectangleF[] foci = [new(0f, 0f, 0f, 0f), new(10f, 10f, 0f, 0f), new(0f, 3f, 0f, 4f), new(2f, 0f, 5f, 0f)];
        foreach (RectangleF focus in foci)
        {
            DisplayListBuilder builder = Page();
            Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds));

            string markup = Emit(builder);

            AssertColors(markup, focus, bounds, new RectangleF(0f, 0f, 10f, 10f), Matrix3x2.Identity);
            // The shape does not reach past the bounds, so no background rectangle (in the color of the last stop) is written.
            Assert.IsFalse(Parse(markup).Descendants().Any(static e => e.Name.LocalName == "rect" && (string?)e.Attribute("fill") == "#0000ff"));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    [Requirement("SR-SVG-011")]
    [Requirement("RR-SVG-002")]
    public void ThePaintTransform_IsAGroupAroundTheWedges_AndTheColorsAreThoseOfPaintSpace()
    {
        var focus = new RectangleF(3f, 5f, 2f, 1f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        var transform = new Matrix3x2(2f, 0.5f, -0.3f, 1.5f, 7f, 3f);
        DisplayListBuilder builder = Page();
        Fill(builder, Transformed(Rect(0f, 0f, 10f, 10f), transform), RectPaint(focus, bounds, transform: transform));

        string markup = Emit(builder);

        XElement group = Parse(markup).Elements().Single(static e => e.Name.LocalName == "g");
        XElement inner = group.Elements().Single();
        Assert.AreEqual("g", inner.Name.LocalName);
        Assert.AreEqual("matrix(2 0.5 -0.3 1.5 7 3)", (string?)inner.Attribute("transform"));
        AssertColors(markup, focus, bounds, new RectangleF(0f, 0f, 10f, 10f), transform);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    [Requirement("RR-SVG-002")]
    public void AShapeBeyondTheBounds_IsPaintedWherePaintSpaceHasNoRoomToo()
    {
        // The focus rectangle touches the left and top edge of the bounds, so there is no wedge there; the shape reaches past both. The formula gives t = 1 on those sides.
        var focus = new RectangleF(0f, 0f, 4f, 4f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        var area = new RectangleF(-5f, -5f, 25f, 25f);
        DisplayListBuilder builder = Page();
        Fill(builder, Rect(-5f, -5f, 25f, 25f), RectPaint(focus, bounds));

        string markup = Emit(builder);

        // The background is the first shape of the group: the cover rectangle (the shape and one point more) in the color of the last stop.
        XElement first = Parse(markup).Elements().Single(static e => e.Name.LocalName == "g").Elements().First();
        Assert.AreEqual("#0000ff", (string?)first.Attribute("fill"));
        Assert.AreEqual(-6.0, Number(first, "x"), 1e-4);
        Assert.AreEqual(27.0, Number(first, "width"), 1e-4);
        AssertColors(markup, focus, bounds, area, Matrix3x2.Identity, steps: 31);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    [Requirement("RR-SVG-002")]
    public void AShapeBeyondTheBounds_OnSidesWithRoom_IsCoveredByTheExtendedWedges()
    {
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        var area = new RectangleF(-8f, -3f, 30f, 20f);
        DisplayListBuilder builder = Page();
        Fill(builder, Rect(-8f, -3f, 30f, 20f), RectPaint(focus, bounds));

        AssertColors(Emit(builder), focus, bounds, area, Matrix3x2.Identity, steps: 31);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void AStrokeWithARectGradient_IsClippedToItsOutline()
    {
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        DisplayListBuilder builder = Page();
        builder.StrokePath(builder.AddPath(Rect(0f, 0f, 10f, 10f)), builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(RectPaint(focus, bounds)));

        string markup = Emit(builder);

        XElement root = Parse(markup);
        XElement clipPath = root.Descendants().Single(static e => e.Name.LocalName == "clipPath");
        // The outline of a closed square stroke of width 2 is two squares, the outer (-1, -1, 12, 12) and the inner (1, 1, 8, 8): the clip is the outline, not the center line.
        string d = (string)clipPath.Elements().Single().Attribute("d")!;
        Assert.Contains("-1", d);
        Assert.Contains("11", d);
        Assert.DoesNotContain("stroke", markup);
        // A point on the stroke, (0, 5): t = (4 - 0) / 4 = 1 on the x axis.
        (double R, double G, double B)? actual = new Painter(markup).Sample(0.0, 5.0);
        Assert.IsNotNull(actual);
        Assert.AreEqual(0.0, actual.Value.R, Tolerance);
        Assert.AreEqual(1.0, actual.Value.B, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void AHairlineStrokeWithARectGradient_NeedsAnIslandWriter()
    {
        DisplayListBuilder builder = Page();
        builder.StrokePath(builder.AddPath(Rect(0f, 0f, 10f, 10f)), builder.AddStroke(new StrokeStyle(0f)), builder.AddPaint(RectPaint(new RectangleF(4f, 4f, 2f, 2f), new RectangleF(0f, 0f, 10f, 10f))));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder));

        Assert.Contains("a raster island writer", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void FillRule_AndTheCurrentTransform_AreThoseOfTheClipGroup()
    {
        DisplayListBuilder builder = Page();
        builder.PushTransform(Matrix3x2.CreateTranslation(30f, 40f));
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(new RectangleF(4f, 4f, 2f, 2f), new RectangleF(0f, 0f, 10f, 10f)), FillRule.EvenOdd);
        builder.PopTransform();

        string markup = Emit(builder);

        Assert.Contains("<g transform=\"matrix(1 0 0 1 30 40)\"><g clip-path=\"url(#cp1)\"><rect ", markup);
        Assert.Contains("clip-rule=\"evenodd\"", markup);
        Assert.EndsWith("</g></g>", markup);
    }

    // ------------------------------------------------------------------ plans: solid, nothing, islands

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void Plan_DecidesFromTheStopsAndTheOption()
    {
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        var green = new ColorF(0f, 1f, 0f, 1f);
        var clear = new ColorF(0f, 1f, 0f, 0f);

        Assert.AreEqual(SvgRectGradientOutcome.Wedges, SvgRectGradientWriter.Plan(RectPaint(focus, bounds), splitRectGradients: true).Outcome);
        Assert.AreEqual(SvgRectGradientOutcome.Island, SvgRectGradientWriter.Plan(RectPaint(focus, bounds), splitRectGradients: false).Outcome);
        SvgRectGradientPlan solid = SvgRectGradientWriter.Plan(RectPaint(focus, bounds, GradientStops.Create([new GradientStop(0f, green)])), splitRectGradients: false);
        Assert.AreEqual(SvgRectGradientOutcome.Solid, solid.Outcome);
        Assert.AreEqual(green, solid.Color);
        Assert.AreEqual(
            SvgRectGradientOutcome.Nothing,
            SvgRectGradientWriter.Plan(RectPaint(focus, bounds, GradientStops.Create([new GradientStop(0f, clear), new GradientStop(1f, clear)])), splitRectGradients: true).Outcome);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgRectGradientWriter.Plan(null!, true));
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void AOneColorGradient_IsASolidFill_AndATransparentOneWritesNothing()
    {
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        DisplayListBuilder solid = Page();
        Fill(solid, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds, GradientStops.Create([new GradientStop(0f, new ColorF(0f, 1f, 0f, 0.5f))])));
        DisplayListBuilder none = Page();
        Fill(none, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds, GradientStops.Create([new GradientStop(0f, new ColorF(0f, 1f, 0f, 0f)), new GradientStop(1f, new ColorF(1f, 0f, 0f, 0f))])));

        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"#00ff00\" fill-opacity=\"0.5\" />", Emit(solid));
        Assert.AreEqual(string.Empty, Emit(none));
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void WithoutTheDecomposition_TheFillNeedsAnIslandWriter()
    {
        DisplayListBuilder builder = Page();
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(new RectangleF(4f, 4f, 2f, 2f), new RectangleF(0f, 0f, 10f, 10f)));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder, splitRectGradients: false));

        Assert.Contains("a raster island writer", exception.Message);
        Assert.Contains("RectGradient", exception.Message);
        Assert.Contains("RectGradient", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void ATranslucentGradient_ThatNeedsABackground_NeedsAnIslandWriter_AndOtherwiseIsWritten()
    {
        var translucent = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 0.5f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 0.5f))]);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        DisplayListBuilder reaching = Page();
        Fill(reaching, Rect(-5f, -5f, 25f, 25f), RectPaint(new RectangleF(0f, 0f, 4f, 4f), bounds, translucent));
        DisplayListBuilder inside = Page();
        Fill(inside, Rect(0f, 0f, 10f, 10f), RectPaint(new RectangleF(0f, 0f, 4f, 4f), bounds, translucent));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(reaching));
        string written = Emit(inside);

        Assert.Contains("a raster island writer", exception.Message);
        // Without the growth of the focus rectangle, which would double the alpha where it overlaps the wedges.
        Assert.Contains("<rect x=\"0\" y=\"0\" width=\"4\" height=\"4\" fill=\"#ff0000\" fill-opacity=\"0.5\" />", written);
    }

    [TestMethod]
    [Requirement("FR-SVG-030")]
    public void AShapeGradient_IsAnIsland_UnlessItIsOneColorOrNothing()
    {
        var oneColor = GradientStops.Create([new GradientStop(0f, new ColorF(0f, 1f, 0f, 1f))]);
        DisplayListBuilder builder = Page();
        PathId boundary = builder.AddPath(Rect(0f, 0f, 10f, 10f));
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 10f, 10f)), builder.AddPaint(new ShapeGradientPaint(boundary, new RectangleF(4f, 4f, 2f, 2f), RedBlue())));
        DisplayListBuilder solid = Page();
        PathId boundary2 = solid.AddPath(Rect(0f, 0f, 10f, 10f));
        solid.FillPath(solid.AddPath(Rect(0f, 0f, 10f, 10f)), solid.AddPaint(new ShapeGradientPaint(boundary2, new RectangleF(4f, 4f, 2f, 2f), oneColor)));

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder));

        Assert.Contains("a raster island writer", exception.Message);
        Assert.Contains("ShapeGradient", exception.Message);
        Assert.AreEqual("<rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" fill=\"#00ff00\" />", Emit(solid));
    }

    // ------------------------------------------------------------------ reuse, linear light, determinism

    [TestMethod]
    [Requirement("FR-SVG-032")]
    public void EqualPaintsAndShapes_ShareTheirDefinitions()
    {
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        DisplayListBuilder builder = Page();
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds));
        Fill(builder, Rect(0f, 0f, 10f, 10f), RectPaint(focus, bounds));

        XElement defs = Parse(Emit(builder)).Elements().Single(static e => e.Name.LocalName == "defs");

        Assert.AreEqual(4, defs.Elements().Count(static e => e.Name.LocalName == "linearGradient"));
        Assert.AreEqual(1, defs.Elements().Count(static e => e.Name.LocalName == "clipPath"));
    }

    [TestMethod]
    [Requirement("FR-SVG-027")]
    [Requirement("FR-SVG-029")]
    public void LinearLightStops_AreInsertedInTheWedgeGradients()
    {
        DisplayListBuilder srgb = Page();
        Fill(srgb, Rect(0f, 0f, 10f, 10f), RectPaint(new RectangleF(4f, 4f, 2f, 2f), new RectangleF(0f, 0f, 10f, 10f)));
        DisplayListBuilder linear = Page();
        Fill(linear, Rect(0f, 0f, 10f, 10f), RectPaint(new RectangleF(4f, 4f, 2f, 2f), new RectangleF(0f, 0f, 10f, 10f), space: GradientSpace.LinearSrgb));

        int plain = Parse(Emit(srgb)).Descendants().Count(static e => e.Name.LocalName == "stop");
        int expanded = Parse(Emit(linear)).Descendants().Count(static e => e.Name.LocalName == "stop");

        Assert.AreEqual(8, plain);
        Assert.IsGreaterThan(plain, expanded);
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoEmissions_AreByteIdentical()
    {
        static DisplayListBuilder Scene()
        {
            DisplayListBuilder builder = Page();
            Fill(builder, Rect(-5f, -5f, 25f, 25f), RectPaint(new RectangleF(0f, 2f, 4f, 3f), new RectangleF(0f, 0f, 10f, 10f), transform: Matrix3x2.CreateScale(1.3f, 0.7f)));
            return builder;
        }

        Assert.AreEqual(Emit(Scene(), profile: SvgProfile.Svg2), Emit(Scene(), profile: SvgProfile.Svg2));
    }

    [TestMethod]
    [Requirement("FR-SVG-029")]
    public void AnEmptyShape_OrAnArgumentThatIsNull_IsHandled()
    {
        var focus = new RectangleF(4f, 4f, 2f, 2f);
        var bounds = new RectangleF(0f, 0f, 10f, 10f);
        DisplayListBuilder builder = Page();
        Fill(builder, Path.Empty, RectPaint(focus, bounds));
        var body = new SvgPageBuffer();
        var definitions = new SvgDefinitions();
        var groups = new SvgGroupWriter(body, definitions);

        SvgRectGradientWriter.WriteClipped(groups, body, definitions, SvgProfile.Svg11, RectPaint(focus, bounds), Path.Empty, FillRule.NonZero);

        Assert.AreEqual(string.Empty, Emit(builder));
        Assert.AreEqual(0, body.OperationCount);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgRectGradientWriter.WriteClipped(null!, body, definitions, SvgProfile.Svg11, RectPaint(focus, bounds), Path.Empty, FillRule.NonZero));
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => SvgRectGradientWriter.WriteClipped(groups, body, definitions, SvgProfile.Svg11, RectPaint(focus, bounds, GradientStops.Create([new GradientStop(0f, s_red)])), Rect(0f, 0f, 1f, 1f), FillRule.NonZero));
    }
}
