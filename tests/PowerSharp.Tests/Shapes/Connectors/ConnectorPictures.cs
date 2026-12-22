// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Connectors;

/// <summary>
/// What a connector shows on its slide, for the tests of S09.11: the vertices of its line, computed here from the preset, the adjust values and the frame rather than with the evaluator and the transforms of the library, and the
/// connectors that PowerPoint made (<c>corpus/shapes/connectors</c>).
/// </summary>
internal static class ConnectorPictures
{
    public const long Point = 12_700;

    /// <summary>The vertices on the slide of a preset connector in a frame that is given by three corners of its own box.</summary>
    public static (double X, double Y)[] Vertices(string preset, IReadOnlyList<long> adjust, (double X, double Y) topLeft, (double X, double Y) topRight, (double X, double Y) bottomLeft)
    {
        double x1 = Adjust(0);
        double y2 = Adjust(1);
        double x3 = Adjust(2);
        (double X, double Y)[] local = preset[^1] switch
        {
            '2' => [(0, 0), (1, 0), (1, 1)],
            '3' => [(0, 0), (x1, 0), (x1, 1), (1, 1)],
            '4' => [(0, 0), (x1, 0), (x1, y2), (1, y2), (1, 1)],
            '5' => [(0, 0), (x1, 0), (x1, y2), (x3, y2), (x3, 1), (1, 1)],
            _ => [(0, 0), (1, 1)],
        };
        return Array.ConvertAll(local, p => (
            topLeft.X + (p.X * (topRight.X - topLeft.X)) + (p.Y * (bottomLeft.X - topLeft.X)),
            topLeft.Y + (p.X * (topRight.Y - topLeft.Y)) + (p.Y * (bottomLeft.Y - topLeft.Y))));

        double Adjust(int index)
        {
            return index < adjust.Count ? adjust[index] / 100_000.0 : 0.5;
        }
    }

    /// <summary>The vertices of a connector that a file declares.</summary>
    public static (double X, double Y)[] Vertices(string preset, IReadOnlyList<long> adjust, double x, double y, double width, double height, int rotation, bool flipH, bool flipV)
    {
        double angle = rotation / 60_000.0 * Math.PI / 180;
        (double cx, double cy) = (x + (width / 2), y + (height / 2));
        return Vertices(preset, adjust, Corner(-1, -1), Corner(1, -1), Corner(-1, 1));

        (double X, double Y) Corner(int right, int down)
        {
            double u = (flipH ? -right : right) * width / 2;
            double v = (flipV ? -down : down) * height / 2;
            return (cx + (u * Math.Cos(angle)) - (v * Math.Sin(angle)), cy + (u * Math.Sin(angle)) + (v * Math.Cos(angle)));
        }
    }

    /// <summary>The vertices of a connector of the model, through its groups.</summary>
    public static (double X, double Y)[] Vertices(Connector connector)
    {
        (double X, double Y)[] corners = ShapeEdits.Corners(connector);
        return Vertices(Token(connector), Adjustments(connector), corners[0], corners[1], corners[3]);
    }

    public static string Token(Connector connector)
    {
        return ((PresetGeometry)connector.Geometry).Token;
    }

    public static long[] Adjustments(Connector connector)
    {
        return [.. ((PresetGeometry)connector.Geometry).Adjustments.Select(static guide => guide.Formula.A.Literal)];
    }

    /// <summary>The largest distance along an axis between the vertices of two lines, or infinity when they have not as many.</summary>
    public static double Difference((double X, double Y)[] a, (double X, double Y)[] b)
    {
        return a.Length != b.Length ? double.PositiveInfinity : a.Zip(b, static (p, q) => Math.Max(Math.Abs(p.X - q.X), Math.Abs(p.Y - q.Y))).Max();
    }

    public static void AssertSame((double X, double Y)[] expected, (double X, double Y)[] actual, double tolerance, string message)
    {
        Assert.IsLessThanOrEqualTo(tolerance, Difference(expected, actual), message + ": expected " + Show(expected) + ", got " + Show(actual));
    }

    public static string Show((double X, double Y)[] points)
    {
        return string.Join(" ", points.Select(static p => FormattableString.Invariant($"({p.X / Point:0.##},{p.Y / Point:0.##})")));
    }

    /// <summary>A rectangle or another shape at a place in points.</summary>
    public static AutoShape AddShape(ShapeCollection shapes, double x, double y, double width, double height, PresetShape preset = PresetShape.Rectangle, double degrees = 0)
    {
        AutoShape shape = shapes.AddAutoShape(preset, Box(Emu(x), Emu(y), Emu(width), Emu(height)));
        shape.Transform = new DeclaredTransform(null, null, new Angle((int)Math.Round(degrees * 60_000)), null, null);
        return shape;
    }

    public static long Emu(double points)
    {
        return (long)Math.Round(points * Point);
    }

    public static ResolvedEnd End(double x, double y, RouteSide side, double left, double top, double right, double bottom)
    {
        return new ResolvedEnd(x, y, (int)side * Math.PI / 2, new RouteBox(left, top, right, bottom), IsAttached: true);
    }

    /// <summary>The cases of <c>corpus/shapes/connectors/measured.json</c>.</summary>
    public static IReadOnlyList<MeasuredConnector> LoadMeasured()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Connectors", "measured.json")));
        return [.. document.RootElement.EnumerateArray().Select(MeasuredConnector.Read)];
    }
}

/// <summary>One connector that PowerPoint made.</summary>
internal sealed record MeasuredConnector(
    string Set,
    string Kind,
    string Operation,
    int StartSite,
    int EndSite,
    double[] StartShape,
    double[]? EndShape,
    double[]? FreePoint,
    double[]? MovedTo,
    string Preset,
    (double X, double Y)[] Vertices,
    int MeasuredStart,
    int MeasuredEnd,
    string Text)
{
    public ConnectorRouting Routing => Enum.Parse<ConnectorRouting>(Kind, ignoreCase: true);

    public static MeasuredConnector Read(JsonElement json)
    {
        JsonElement m = json.GetProperty("m");
        long[] adjust = [.. m[10].EnumerateArray().Select(static value => value.GetInt64())];
        string preset = m[0].GetString()!;
        return new MeasuredConnector(
            json.GetProperty("set").GetString()!,
            json.GetProperty("kind").GetString()!,
            json.GetProperty("op").GetString()!,
            json.GetProperty("i").GetInt32(),
            json.GetProperty("j").GetInt32(),
            Numbers(json, "a")!,
            Numbers(json, "b"),
            Numbers(json, "free"),
            Numbers(json, "to"),
            preset,
            ConnectorPictures.Vertices(preset, adjust, m[1].GetDouble(), m[2].GetDouble(), m[3].GetDouble(), m[4].GetDouble(), m[5].GetInt32(), m[6].GetInt32() == 1, m[7].GetInt32() == 1),
            m[8].GetInt32(),
            m[9].GetInt32(),
            json.GetRawText());
    }

    /// <summary>Adds a shape of a case; the numbers are the msoAutoShapeType and the frame.</summary>
    public static AutoShape Add(ShapeCollection shapes, double[] shape)
    {
        PresetShape preset = (int)shape[0] switch
        {
            1 => PresetShape.Rectangle,
            2 => PresetShape.Parallelogram,
            4 => PresetShape.Diamond,
            5 => PresetShape.RoundRectangle,
            7 => PresetShape.Triangle,
            9 => PresetShape.Ellipse,
            10 => PresetShape.Hexagon,
            12 => PresetShape.Pentagon,
            13 => PresetShape.Can,
            _ => throw new InvalidDataException("Unknown shape type " + shape[0]),
        };
        return ConnectorPictures.AddShape(shapes, shape[1], shape[2], shape[3], shape[4], preset, shape[5]);
    }

    private static double[]? Numbers(JsonElement json, string name)
    {
        return json.TryGetProperty(name, out JsonElement value) ? [.. value.EnumerateArray().Select(static number => number.GetDouble())] : null;
    }
}
