// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// A small reader of content streams made of straight paths, clips, solid fills and axial shadings, written for the tests from ISO 32000-2
/// sections 8.4 to 8.5 and 8.7.4.5 (not from the writer's code): it replays <c>q Q cm m l h re W W* n f f* rg sh</c> and tells, for a point of
/// the space at the start of the stream, what the last painting operation that covers it paints there, as the gradient parameter t of a
/// two-stop red-to-blue gradient (the blue component of a solid fill, the axial parameter of a shading). Text operators and <c>gs</c> are
/// skipped.
/// </summary>
internal sealed partial class PaintedContent
{
    private readonly List<Painted> _painted = [];

    private PaintedContent()
    {
    }

    /// <summary>Gets the number of painting operations.</summary>
    public int Count => _painted.Count;

    /// <summary>Reads a content stream whose operators are each on a line of their own.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="objects">The objects written next to it, which hold the shadings.</param>
    /// <param name="resources">The resources that name the shadings.</param>
    /// <returns>The painting operations.</returns>
    public static PaintedContent Read(string content, WrittenObjects objects, PdfResourceScope resources)
    {
        Dictionary<string, (Vector2 P0, Vector2 P1)> axes = [];
        foreach (int number in objects.Order)
        {
            if (resources.TryGetName(PdfResourceKind.Shading, number, out string? name))
            {
                Match coords = CoordsPattern().Match(objects[number]);
                Assert.IsTrue(coords.Success, "Shading " + name + " is not axial: " + objects[number]);
                axes.Add(name!, (new Vector2(Number(coords.Groups[1].Value), Number(coords.Groups[2].Value)), new Vector2(Number(coords.Groups[3].Value), Number(coords.Groups[4].Value))));
            }
        }

        PaintedContent result = new();
        Stack<(Matrix3x2 Ctm, List<Region> Clips)> saved = [];
        Matrix3x2 ctm = Matrix3x2.Identity;
        List<Region> clips = [];
        List<List<Vector2>> path = [];
        bool? pendingEvenOdd = null;
        float blue = 0f;
        foreach (string line in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] tokens = line.Split(' ');
            string op = tokens[^1];
            switch (op)
            {
                case "q":
                    saved.Push((ctm, [.. clips]));
                    break;
                case "Q":
                    (ctm, clips) = saved.Pop();
                    break;
                case "cm":
                    ctm = new Matrix3x2(Number(tokens[0]), Number(tokens[1]), Number(tokens[2]), Number(tokens[3]), Number(tokens[4]), Number(tokens[5])) * ctm;
                    break;
                case "m":
                    path.Add([Vector2.Transform(new Vector2(Number(tokens[0]), Number(tokens[1])), ctm)]);
                    break;
                case "l":
                    path[^1].Add(Vector2.Transform(new Vector2(Number(tokens[0]), Number(tokens[1])), ctm));
                    break;
                case "h":
                    break;
                case "re":
                    {
                        float x = Number(tokens[0]);
                        float y = Number(tokens[1]);
                        float w = Number(tokens[2]);
                        float h = Number(tokens[3]);
                        path.Add([.. new[] { new Vector2(x, y), new Vector2(x + w, y), new Vector2(x + w, y + h), new Vector2(x, y + h) }.Select(p => Vector2.Transform(p, ctm))]);
                        break;
                    }

                case "W":
                    pendingEvenOdd = false;
                    break;
                case "W*":
                    pendingEvenOdd = true;
                    break;
                case "n":
                    if (pendingEvenOdd is { } evenOdd)
                    {
                        clips.Add(new Region(path, evenOdd));
                    }

                    pendingEvenOdd = null;
                    path = [];
                    break;
                case "rg":
                    Assert.AreEqual(Number(tokens[0]), 1f - Number(tokens[2]), 1e-4f, "The test reader expects the colors of a red-to-blue gradient.");
                    blue = Number(tokens[2]);
                    break;
                case "f":
                case "f*":
                    result._painted.Add(new Painted([.. clips], new Region(path, op == "f*"), blue, default, default, default));
                    path = [];
                    break;
                case "sh":
                    {
                        (Vector2 p0, Vector2 p1) = axes[tokens[0].TrimStart('/')];
                        Assert.IsTrue(Matrix3x2.Invert(ctm, out Matrix3x2 toShading));
                        result._painted.Add(new Painted([.. clips], null, 0f, toShading, p0, p1));
                        break;
                    }

                default:
                    // Text, ExtGStates and the stroke state do not paint in the scenes of the tests.
                    break;
            }
        }

        Assert.IsEmpty(saved, "The q and Q operators are not balanced.");
        return result;
    }

    /// <summary>Gets the gradient parameter that is painted last at a point, or <see langword="null"/> when nothing paints it.</summary>
    /// <param name="point">The point in the space at the start of the stream.</param>
    /// <returns>t in [0, 1], or <see langword="null"/>.</returns>
    public float? T(Vector2 point)
    {
        for (int i = _painted.Count - 1; i >= 0; i--)
        {
            Painted painted = _painted[i];
            if (!painted.Clips.All(c => c.Contains(point)) || (painted.Fill is { } fill && !fill.Contains(point)))
            {
                continue;
            }

            if (painted.Fill is not null)
            {
                return painted.Blue;
            }

            // ISO 32000-2 section 8.7.4.5.3: t is the projection on the axis, extended at both ends.
            var p = Vector2.Transform(point, painted.ToShading);
            Vector2 axis = painted.P1 - painted.P0;
            float s = Vector2.Dot(p - painted.P0, axis) / Vector2.Dot(axis, axis);
            return Math.Clamp(s, 0f, 1f);
        }

        return null;
    }

    private static float Number(string text)
    {
        return float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("/Coords\\[(\\S+) (\\S+) (\\S+) (\\S+)\\]", RegexOptions.CultureInvariant)]
    private static partial Regex CoordsPattern();

    private sealed record Painted(List<Region> Clips, Region? Fill, float Blue, Matrix3x2 ToShading, Vector2 P0, Vector2 P1);

    // Polygons in the space at the start of the stream, with the rule that decides their inside.
    private sealed record Region(List<List<Vector2>> Polygons, bool EvenOdd)
    {
        public bool Contains(Vector2 point)
        {
            int winding = 0;
            foreach (List<Vector2> polygon in Polygons)
            {
                for (int i = 0; i < polygon.Count; i++)
                {
                    Vector2 a = polygon[i];
                    Vector2 b = polygon[(i + 1) % polygon.Count];
                    if (a.Y <= point.Y)
                    {
                        if (b.Y > point.Y && Cross(a, b, point) > 0)
                        {
                            winding++;
                        }
                    }
                    else if (b.Y <= point.Y && Cross(a, b, point) < 0)
                    {
                        winding--;
                    }
                }
            }

            return EvenOdd ? (winding & 1) != 0 : winding != 0;
        }

        private static float Cross(Vector2 a, Vector2 b, Vector2 p)
        {
            return ((b.X - a.X) * (p.Y - a.Y)) - ((p.X - a.X) * (b.Y - a.Y));
        }
    }
}
