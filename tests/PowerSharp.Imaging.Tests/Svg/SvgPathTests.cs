// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of the geometry of shapes and paths (T14.06.04): the path-data grammar with compact numbers and flags, the error prefix with
/// PS1410, arcs converted to cubics of at most 90°, and <c>rect</c>, <c>circle</c>, <c>ellipse</c>, <c>line</c>, <c>polyline</c> and
/// <c>polygon</c> (FR-IMG-507, FR-IMG-508, spec 14 sections 6.9 and 6.9.5). Expected values are worked out by hand from SVG 1.1
/// section 8.3.9, chapter 9 and appendix F.6; the arc checks use the centre formulas of F.6.5 written out independently here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-507")]
[Requirement("FR-IMG-508")]
public sealed class SvgPathTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private static readonly SvgLengthContext s_context = new(16.0, 200.0, 100.0);

    /// <summary>Writes a path as <c>M x,y L x,y C x,y x,y x,y Q x,y x,y Z</c> with up to three decimals, so that expectations are text.</summary>
    private static string Describe(Path path)
    {
        var text = new StringBuilder();
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            if (text.Length > 0)
            {
                text.Append(' ');
            }

            switch (verb)
            {
                case PathVerb.MoveTo:
                    text.Append('M');
                    break;
                case PathVerb.LineTo:
                    text.Append('L');
                    break;
                case PathVerb.QuadTo:
                    text.Append('Q');
                    break;
                case PathVerb.CubicTo:
                    text.Append('C');
                    break;
                default:
                    text.Append('Z');
                    break;
            }

            int count = verb.PointCount();
            for (int i = 0; i < count; i++)
            {
                Vector2 point = points[next++];
                text.Append(' ').Append(Number(point.X)).Append(',').Append(Number(point.Y));
            }
        }

        return text.ToString();
    }

    private static string Number(float value)
    {
        return (Math.Round(value, 3) + 0.0).ToString("0.###", CultureInfo.InvariantCulture);
    }

    private static string Parse(string data, out bool isValid)
    {
        return Describe(SvgPathData.Parse(data, out isValid));
    }

    private static SvgElement Element(string tag, string attributes)
    {
        string xml = $"<svg xmlns=\"{Ns}\"><{tag} id=\"e\" {attributes}/></svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        return document.GetElementById("e") ?? throw new AssertFailedException("The element is missing.");
    }

    private static Path? Shape(string tag, string attributes, DiagnosticsReporter? reporter = null)
    {
        return SvgShapes.CreatePath(Element(tag, attributes), s_context, reporter);
    }

    private static string DescribeShape(string tag, string attributes)
    {
        Path? path = Shape(tag, attributes);
        return path is null ? "none" : Describe(path);
    }

    // ----- path data: commands -----

    [TestMethod]
    [DataRow("M10 20", "", true)]
    [DataRow("M10 20 L30 40", "M 10,20 L 30,40", true)]
    [DataRow("m10 20 l5 5", "M 10,20 L 15,25", true)]
    [DataRow("M 1,2 3,4 5,6", "M 1,2 L 3,4 L 5,6", true)]
    [DataRow("m 1,2 3,4 5,6", "M 1,2 L 4,6 L 9,12", true)]
    [DataRow("M0 0 H10 V5 h-4 v-2", "M 0,0 L 10,0 L 10,5 L 6,5 L 6,3", true)]
    [DataRow("M0,0 L10,0 10,10 0,10Z", "M 0,0 L 10,0 L 10,10 L 0,10 Z", true)]
    [DataRow("M5 5 L10 5 z m 1 1 l 1 0", "M 5,5 L 10,5 Z M 6,6 L 7,6", true)]
    [DataRow("M5 5 L10 5 z l 1 0", "M 5,5 L 10,5 Z M 5,5 L 6,5", true)]
    [DataRow("M0 0 C1 1 2 1 3 0", "M 0,0 C 1,1 2,1 3,0", true)]
    [DataRow("M0 0 c1 1 2 1 3 0 c1 1 2 1 3 0", "M 0,0 C 1,1 2,1 3,0 C 4,1 5,1 6,0", true)]
    [DataRow("M10 10 L 20 20 , 30 30", "M 10,10 L 20,20 L 30,30", true)]
    [DataRow("M0 0 Q1 2 2 0", "M 0,0 Q 1,2 2,0", true)]
    [DataRow("M0 0 q1 2 2 0 1 -2 2 0", "M 0,0 Q 1,2 2,0 Q 3,-2 4,0", true)]
    public void Parse_Commands_ProduceTheSegments(string data, string expected, bool valid)
    {
        Assert.AreEqual(expected, Parse(data, out bool isValid));
        Assert.AreEqual(valid, isValid);
    }

    [TestMethod]
    [DataRow("M0 0 C1 1 2 1 3 0 S5 -1 6 0", "M 0,0 C 1,1 2,1 3,0 C 4,-1 5,-1 6,0")]
    [DataRow("M0 0 C1 1 2 1 3 0 s2 -1 3 0", "M 0,0 C 1,1 2,1 3,0 C 4,-1 5,-1 6,0")]
    [DataRow("M0 0 S2 1 3 0", "M 0,0 C 0,0 2,1 3,0")]
    [DataRow("M0 0 L1 1 S2 2 3 0", "M 0,0 L 1,1 C 1,1 2,2 3,0")]
    [DataRow("M0 0 Q1 2 2 0 T4 0", "M 0,0 Q 1,2 2,0 Q 3,-2 4,0")]
    [DataRow("M0 0 Q1 2 2 0 t2 0", "M 0,0 Q 1,2 2,0 Q 3,-2 4,0")]
    [DataRow("M0 0 T2 0", "M 0,0 Q 0,0 2,0")]
    [DataRow("M0 0 C1 1 2 1 3 0 T4 0", "M 0,0 C 1,1 2,1 3,0 Q 3,0 4,0")]
    [DataRow("M0 0 Q1 2 2 0 S3 1 4 0", "M 0,0 Q 1,2 2,0 C 2,0 3,1 4,0")]
    public void Parse_SmoothCurves_ReflectOnlyAfterTheirOwnKind(string data, string expected)
    {
        Assert.AreEqual(expected, Parse(data, out bool isValid));
        Assert.IsTrue(isValid);
    }

    [TestMethod]
    public void Parse_EmptyAndWhitespaceData_IsValidAndEmpty()
    {
        Assert.IsTrue(SvgPathData.Parse("", out bool emptyValid).IsEmpty);
        Assert.IsTrue(emptyValid);
        Assert.IsTrue(SvgPathData.Parse(" \t\r\n ", out bool blankValid).IsEmpty);
        Assert.IsTrue(blankValid);
    }

    // ----- path data: compact forms -----

    [TestMethod]
    [DataRow("M0,0L.5.5", "M 0,0 L 0.5,0.5")]
    [DataRow("M0,0L1-1", "M 0,0 L 1,-1")]
    [DataRow("M0,0L1.5.5", "M 0,0 L 1.5,0.5")]
    [DataRow("M0,0L1e1-1e0", "M 0,0 L 10,-1")]
    [DataRow("M0,0L1E+1,2e-1", "M 0,0 L 10,0.2")]
    [DataRow("M-1-2L+3+4", "M -1,-2 L 3,4")]
    [DataRow("M 1 2,3 4", "M 1,2 L 3,4")]
    [DataRow("M\t1\n2\r\n3  ,  4", "M 1,2 L 3,4")]
    [DataRow("M1,2l3,4,5,6", "M 1,2 L 4,6 L 9,12")]
    [DataRow("M1 2L3 4Z", "M 1,2 L 3,4 Z")]
    [DataRow("  M1 2  L  3 4  ", "M 1,2 L 3,4")]
    public void Parse_CompactNumbers_AreSplitLikeTheGrammar(string data, string expected)
    {
        Assert.AreEqual(expected, Parse(data, out bool isValid));
        Assert.IsTrue(isValid, data);
    }

    [TestMethod]
    [DataRow("M0 0a1 1 0 00 1 1")]
    [DataRow("M0 0a1 1 0 0 0 1 1")]
    [DataRow("M0 0a1,1,0,0,0,1,1")]
    [DataRow("M0 0a1 1 0 0,0,1,1")]
    [DataRow("M0 0a1 1 0 0 0,1 1")]
    [DataRow("M0 0A1 1 0 00 1 1")]
    [DataRow("M0 0a1 1 0 001 1")]
    [DataRow("M0 0a1 1 0 00 1,1")]
    public void Parse_ArcFlags_NeedNoSeparators(string data)
    {
        string expected = Parse("M0 0 a1 1 0 0 0 1 1", out bool referenceValid);
        Assert.IsTrue(referenceValid);
        Assert.AreEqual(expected, Parse(data, out bool isValid), data);
        Assert.IsTrue(isValid, data);
    }

    [TestMethod]
    public void Parse_ArcWithLargeAndSweepFlagsGlued_ReadsBothFlags()
    {
        // 'a1 1 0 11 2 0' is a large-arc, sweep half circle of radius 1 from (0,0) to (2,0) (a flag pair, then x and y).
        string glued = Parse("M0 0a1 1 0 112 0", out bool gluedValid);
        string spaced = Parse("M0 0a1 1 0 1 1 2 0", out bool spacedValid);
        Assert.IsTrue(gluedValid && spacedValid);
        Assert.AreEqual(spaced, glued);
    }

    [TestMethod]
    public void Parse_ArcRepeatedSets_AreTwoArcs()
    {
        string repeated = Parse("M0 0a1 1 0 0 1 1 1 1 1 0 0 1 1 1", out bool valid);
        string separate = Parse("M0 0a1 1 0 0 1 1 1a1 1 0 0 1 1 1", out bool separateValid);
        Assert.IsTrue(valid && separateValid);
        Assert.AreEqual(separate, repeated);
    }

    // ----- path data: errors -----

    [TestMethod]
    [DataRow("L10 10", "")]
    [DataRow("10 10 L 20 20", "")]
    [DataRow("Z", "")]
    [DataRow("M", "")]
    [DataRow("M 10", "")]
    [DataRow("M 10 10 L 20", "")]
    [DataRow("M 10 10 L 20 20 30", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 30 40 50", "M 10,10 L 20,20 L 30,40")]
    [DataRow("M 10 10 L 20 20 X 30 30", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 L", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 C 1 2 3 4 5", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20,", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20,,20", "")]
    [DataRow("M 10 10 L, 20 20", "")]
    [DataRow("M 10 10 L 20 20, L 30 30", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 Z 30 30", "M 10,10 L 20,20 Z")]
    [DataRow("M 10 10 L 20 20 Z, L 30 30", "M 10,10 L 20,20 Z")]
    [DataRow("M 10 10 L 20 20 H 5 V", "M 10,10 L 20,20 L 5,20")]
    [DataRow("M 10 10 L 20 20 # 5", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 L 1e 5", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 L 1e999 5", "M 10,10 L 20,20")]
    [DataRow("M 10 10 L 20 20 L 1e30 5", "M 10,10 L 20,20")]
    [DataRow("M0 0 a1 1 0 2 0 1 1", "")]
    [DataRow("M0 0 L 1 1 a1 1 0 2 0 1 1", "M 0,0 L 1,1")]
    [DataRow("M0 0 L 1 1 a1 1 0 0 1 1", "M 0,0 L 1,1")]
    public void Parse_Errors_RenderTheValidPrefix(string data, string expected)
    {
        string actual = Parse(data, out bool isValid);
        Assert.IsFalse(isValid, data);
        Assert.AreEqual(expected, actual, data);
    }

    [TestMethod]
    public void Parse_ErrorAfterACompleteArcSet_KeepsTheArc()
    {
        string complete = Parse("M0 0 L 1 1 a1 1 0 0 1 1 1", out bool completeValid);
        string withError = Parse("M0 0 L 1 1 a1 1 0 0 1 1 1 1", out bool errorValid);
        Assert.IsTrue(completeValid);
        Assert.IsFalse(errorValid);
        Assert.AreEqual(complete, withError);
        Assert.IsTrue(complete.StartsWith("M 0,0 L 1,1 C ", StringComparison.Ordinal), complete);
    }

    // ----- arcs -----

    [TestMethod]
    public void Arc_QuarterCircle_IsOneCubicWithTheCircleKappa()
    {
        // F.6.5: from (10,0) to (0,10) with r = 10, sweep 1: centre (0,0), 90 degrees, control distance 4/3 tan(90/4) = 0.5523.
        Path path = SvgPathData.Parse("M10 0 A10 10 0 0 1 0 10", out bool isValid);
        Assert.IsTrue(isValid);
        Assert.AreEqual("M 10,0 C 10,5.523 5.523,10 0,10", Describe(path));
    }

    [TestMethod]
    public void Arc_HalfAndThreeQuarterCircles_UseTwoAndThreeSegments()
    {
        Assert.AreEqual(1 + 2, SvgPathData.Parse("M10 0 A10 10 0 0 1 -10 0", out _).VerbCount);
        Assert.AreEqual(1 + 3, SvgPathData.Parse("M10 0 A10 10 0 1 1 0 -10", out _).VerbCount);
        Assert.AreEqual(1 + 1, SvgPathData.Parse("M10 0 A10 10 0 0 1 0 10", out _).VerbCount);
    }

    [TestMethod]
    public void Arc_RadiiTooSmall_AreScaledUpToHalfTheDistance()
    {
        // F.6.6: r = 1 cannot span 10, so the radii become 5 and the arc is the half circle through (5,-5) (sweep 1 is clockwise on screen).
        Path path = SvgPathData.Parse("M0 0 A1 1 0 0 1 10 0", out bool isValid);
        Assert.IsTrue(isValid);
        Assert.AreEqual("M 0,0 C 0,-2.761 2.239,-5 5,-5 C 7.761,-5 10,-2.761 10,0", Describe(path));
    }

    [TestMethod]
    public void Arc_NegativeRadii_UseTheirAbsoluteValue()
    {
        Assert.AreEqual(Parse("M10 0 A10 10 0 0 1 0 10", out _), Parse("M10 0 A-10 -10 0 0 1 0 10", out _));
    }

    [TestMethod]
    public void Arc_ZeroRadiusOrSamePoint_IsALineOrOmitted()
    {
        Assert.AreEqual("M 0,0 L 5,5", Parse("M0 0 A0 10 0 0 1 5 5", out _));
        Assert.AreEqual("M 0,0 L 5,5", Parse("M0 0 A10 0 30 1 0 5 5", out _));
        Assert.AreEqual(string.Empty, Parse("M0 0 A10 10 0 0 1 0 0", out _));
        Assert.AreEqual("M 0,0 L 5,5 L 6,6", Parse("M0 0 L5 5 A10 10 0 0 1 5 5 L6 6", out _));
    }

    [TestMethod]
    public void Arc_FlagsSelectTheFourSolutions()
    {
        // From (0,0) to (10,0) with r = 7.5 the centre is (5, +-5.5902). Large arcs bulge past the chord, small ones stay on one side.
        // sweep = 1 runs clockwise on screen (increasing angle in y-down space): left to right over the top means y < 0 on the way.
        float smallSweep = MidY("M0 0 A7.5 7.5 0 0 1 10 0");
        float smallBack = MidY("M0 0 A7.5 7.5 0 0 0 10 0");
        float largeSweep = MidY("M0 0 A7.5 7.5 0 1 1 10 0");
        float largeBack = MidY("M0 0 A7.5 7.5 0 1 0 10 0");
        Assert.IsTrue(smallSweep < 0 && largeSweep < 0 && smallBack > 0 && largeBack > 0);

        // Distance of the extreme point from the chord: the sagitta 7.5 - 5.5902 = 1.9098 (small), 7.5 + 5.5902 = 13.0902 (large).
        Assert.AreEqual(-1.9098f, smallSweep, 0.01f);
        Assert.AreEqual(1.9098f, smallBack, 0.01f);
        Assert.AreEqual(-13.0902f, largeSweep, 0.01f);
        Assert.AreEqual(13.0902f, largeBack, 0.01f);
    }

    // The y coordinate of the point of the arc that is half way along the path of cubics, found by sampling.
    private static float MidY(string data)
    {
        Path path = SvgPathData.Parse(data, out bool isValid);
        Assert.IsTrue(isValid);
        float best = 0f;
        foreach (Vector2 point in SampleCubics(path))
        {
            if (Math.Abs(point.Y) > Math.Abs(best))
            {
                best = point.Y;
            }
        }

        return best;
    }

    private static IEnumerable<Vector2> SampleCubics(Path path)
    {
        Vector2[] points = path.Points.ToArray();
        PathVerb[] verbs = path.Verbs.ToArray();
        int next = 0;
        Vector2 current = default;
        foreach (PathVerb verb in verbs)
        {
            Vector2[] p = points[next..(next + verb.PointCount())];
            next += p.Length;
            if (verb == PathVerb.MoveTo || verb == PathVerb.LineTo)
            {
                current = p[0];
                yield return current;
            }
            else if (verb == PathVerb.CubicTo)
            {
                for (int i = 1; i <= 64; i++)
                {
                    float t = i / 64f;
                    float u = 1f - t;
                    yield return (u * u * u * current) + (3f * u * u * t * p[0]) + (3f * u * t * t * p[1]) + (t * t * t * p[2]);
                }

                current = p[2];
            }
        }
    }

    /// <summary>The centre parameterization of F.6.5 and F.6.6, written out from the formulas of the specification.</summary>
    private static (double Cx, double Cy, double Rx, double Ry) ArcCentre(double x1, double y1, double rx, double ry, double phiDegrees, bool large, bool sweep, double x2, double y2)
    {
        double phi = phiDegrees * Math.PI / 180.0;
        double cos = Math.Cos(phi);
        double sin = Math.Sin(phi);
        double dx = (x1 - x2) / 2.0;
        double dy = (y1 - y2) / 2.0;
        double x1p = (cos * dx) + (sin * dy);
        double y1p = (-sin * dx) + (cos * dy);
        rx = Math.Abs(rx);
        ry = Math.Abs(ry);
        double lambda = (x1p * x1p / (rx * rx)) + (y1p * y1p / (ry * ry));
        if (lambda > 1)
        {
            rx *= Math.Sqrt(lambda);
            ry *= Math.Sqrt(lambda);
        }

        double numerator = (rx * rx * ry * ry) - (rx * rx * y1p * y1p) - (ry * ry * x1p * x1p);
        double denominator = (rx * rx * y1p * y1p) + (ry * ry * x1p * x1p);
        double factor = Math.Sqrt(Math.Max(0, numerator / denominator)) * (large == sweep ? -1 : 1);
        double cxp = factor * rx * y1p / ry;
        double cyp = -factor * ry * x1p / rx;
        double cx = (cos * cxp) - (sin * cyp) + ((x1 + x2) / 2.0);
        double cy = (sin * cxp) + (cos * cyp) + ((y1 + y2) / 2.0);
        return (cx, cy, rx, ry);
    }

    [TestMethod]
    [DataRow(0.0, 0.0, 10.0, 10.0, 0.0, false, true, 10.0, 10.0)]
    [DataRow(0.0, 0.0, 10.0, 10.0, 0.0, true, true, 10.0, 10.0)]
    [DataRow(0.0, 0.0, 10.0, 10.0, 0.0, false, false, 10.0, 10.0)]
    [DataRow(0.0, 0.0, 10.0, 10.0, 0.0, true, false, 10.0, 10.0)]
    [DataRow(5.0, 5.0, 30.0, 12.0, 0.0, true, true, 45.0, 20.0)]
    [DataRow(5.0, 5.0, 30.0, 12.0, 30.0, true, false, 45.0, 20.0)]
    [DataRow(5.0, 5.0, 30.0, 12.0, -75.0, false, true, 45.0, 20.0)]
    [DataRow(100.0, 100.0, 50.0, 80.0, 90.0, true, true, 100.0, 220.0)]
    [DataRow(-20.0, 10.0, 3.0, 2.0, 45.0, false, false, 14.0, -3.0)]
    [DataRow(0.0, 0.0, 1000.0, 1.0, 12.0, true, true, 40.0, 3.0)]
    public void Arc_Conversion_StaysWithinThreeHundredthsOfAPercentOfTheRadius(
        double x1,
        double y1,
        double rx,
        double ry,
        double rotation,
        bool large,
        bool sweep,
        double x2,
        double y2)
    {
        string data = string.Create(
            CultureInfo.InvariantCulture,
            $"M{x1} {y1}A{rx} {ry} {rotation} {(large ? 1 : 0)} {(sweep ? 1 : 0)} {x2} {y2}");
        Path path = SvgPathData.Parse(data, out bool isValid);
        Assert.IsTrue(isValid, data);

        (double cx, double cy, double radiusX, double radiusY) = ArcCentre(x1, y1, rx, ry, rotation, large, sweep, x2, y2);
        double phi = rotation * Math.PI / 180.0;
        double cos = Math.Cos(phi);
        double sin = Math.Sin(phi);

        // Every cubic spans at most 90 degrees of the ellipse (at most four for a full turn)...
        Assert.IsTrue(path.VerbCount is >= 2 and <= 5, data);

        // ... and every sampled point lies on the ellipse: the normalized radius is 1 within 0.03% of the radius.
        double worst = 0;
        foreach (Vector2 point in SampleCubics(path))
        {
            double ux = point.X - cx;
            double uy = point.Y - cy;
            double localX = ((cos * ux) + (sin * uy)) / radiusX;
            double localY = ((-sin * ux) + (cos * uy)) / radiusY;
            worst = Math.Max(worst, Math.Abs(Math.Sqrt((localX * localX) + (localY * localY)) - 1.0));
        }

        Assert.IsTrue(worst < 0.0003, $"{data}: the normalized radius is off by {worst}.");

        // The arc ends exactly at its end point.
        Assert.AreEqual((float)x2, path.Points[^1].X);
        Assert.AreEqual((float)y2, path.Points[^1].Y);
    }

    // ----- shapes -----

    [TestMethod]
    public void Rect_WithoutRadii_IsAClockwiseClosedRectangle()
    {
        Assert.AreEqual("M 10,20 L 40,20 L 40,60 L 10,60 Z", DescribeShape("rect", "x=\"10\" y=\"20\" width=\"30\" height=\"40\""));
        Assert.AreEqual("M 0,0 L 5,0 L 5,6 L 0,6 Z", DescribeShape("rect", "width=\"5\" height=\"6\""));
    }

    [TestMethod]
    public void Rect_Lengths_ResolveUnitsAndPercentages()
    {
        // The viewport is 200 x 100 and the font size 16: 1in = 96, 10% of the width = 20, 50% of the height = 50, 2em = 32.
        Assert.AreEqual("M 20,50 L 116,50 L 116,82 L 20,82 Z", DescribeShape("rect", "x=\"10%\" y=\"50%\" width=\"1in\" height=\"2em\""));
    }

    [TestMethod]
    [DataRow("width=\"0\" height=\"10\"")]
    [DataRow("width=\"10\" height=\"0\"")]
    [DataRow("width=\"-5\" height=\"10\"")]
    [DataRow("width=\"10\" height=\"-5\"")]
    [DataRow("width=\"10\"")]
    [DataRow("height=\"10\"")]
    [DataRow("")]
    [DataRow("width=\"abc\" height=\"10\"")]
    [DataRow("width=\"1e999\" height=\"10\"")]
    [DataRow("width=\"1e30\" height=\"10\"")]
    public void Rect_ZeroNegativeOrMissingSize_IsNotRendered(string attributes)
    {
        Assert.AreEqual("none", DescribeShape("rect", attributes));
    }

    [TestMethod]
    public void Rect_OneRadius_GivesTheOtherTheSameValue()
    {
        string both = DescribeShape("rect", "width=\"40\" height=\"30\" rx=\"5\" ry=\"5\"");
        Assert.AreEqual(both, DescribeShape("rect", "width=\"40\" height=\"30\" rx=\"5\""));
        Assert.AreEqual(both, DescribeShape("rect", "width=\"40\" height=\"30\" ry=\"5\""));
        Assert.AreEqual(both, DescribeShape("rect", "width=\"40\" height=\"30\" rx=\"5\" ry=\"auto\""));
        Assert.AreEqual(both, DescribeShape("rect", "width=\"40\" height=\"30\" rx=\"5\" ry=\"-3\""));
    }

    [TestMethod]
    public void Rect_RoundedCorners_StartAfterTheTopLeftArcAndRunClockwise()
    {
        // rx = 4, ry = 2 on 20 x 10: M 4,0 H 16 arc to 20,2 V 8 arc to 16,10 H 4 arc to 0,8 V 2 arc to 4,0 Z, every arc one cubic with kappa.
        // Control offsets: 4 x 0.5523 = 2.209 and 2 x 0.5523 = 1.105.
        string expected = "M 4,0 L 16,0 C 18.209,0 20,0.895 20,2 L 20,8 C 20,9.105 18.209,10 16,10 L 4,10 C 1.791,10 0,9.105 0,8 L 0,2 C 0,0.895 1.791,0 4,0 Z";
        Assert.AreEqual(expected, DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"4\" ry=\"2\""));
    }

    [TestMethod]
    public void Rect_RadiiLargerThanHalfTheSide_AreLimitedToIt()
    {
        // rx > w/2 becomes 10 and ry > h/2 becomes 5: an ellipse made of four arcs without straight sides.
        string clamped = DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"50\" ry=\"50\"");
        string exact = DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"10\" ry=\"5\"");
        Assert.AreEqual(exact, clamped);
        Assert.AreEqual(4, clamped.Split('C').Length - 1);
        Assert.IsFalse(clamped.Contains('L', StringComparison.Ordinal), clamped);

        // With one radius clamped by its side, the other keeps its value: rx = 3 stays, ry = 50 becomes 5.
        string mixed = DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"3\" ry=\"50\"");
        Assert.IsTrue(mixed.StartsWith("M 3,0 L 17,0 C", StringComparison.Ordinal), mixed);
    }

    [TestMethod]
    public void Rect_ZeroRadius_GivesSquareCorners()
    {
        string square = DescribeShape("rect", "width=\"20\" height=\"10\"");
        Assert.AreEqual(square, DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"0\""));
        Assert.AreEqual(square, DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"0\" ry=\"4\""));
        Assert.AreEqual(square, DescribeShape("rect", "width=\"20\" height=\"10\" rx=\"4\" ry=\"0\""));
    }

    [TestMethod]
    public void Circle_IsFourCubicsFromTheRightClockwise()
    {
        Assert.AreEqual(
            "M 15,20 C 15,22.761 12.761,25 10,25 C 7.239,25 5,22.761 5,20 C 5,17.239 7.239,15 10,15 C 12.761,15 15,17.239 15,20 Z",
            DescribeShape("circle", "cx=\"10\" cy=\"20\" r=\"5\""));
    }

    [TestMethod]
    public void Circle_UsesTheNormalizedDiagonalForPercentages()
    {
        // r = 10% of sqrt((200^2 + 100^2) / 2) = 0.1 x 158.1139 = 15.81139.
        Path? path = Shape("circle", "r=\"10%\"");
        Assert.IsNotNull(path);
        Assert.AreEqual(15.81139f, path.Bounds.Width / 2f, 0.001f);
    }

    [TestMethod]
    [DataRow("r=\"0\"")]
    [DataRow("r=\"-1\"")]
    [DataRow("")]
    [DataRow("r=\"x\"")]
    [DataRow("cx=\"5\"")]
    public void Circle_ZeroNegativeOrMissingRadius_IsNotRendered(string attributes)
    {
        Assert.AreEqual("none", DescribeShape("circle", attributes));
    }

    [TestMethod]
    public void Ellipse_IsFourCubicsWithTheTwoRadii()
    {
        // Control offsets: 10 x 0.5523 = 5.523 on x and 5 x 0.5523 = 2.761 on y.
        Assert.AreEqual(
            "M 20,0 C 20,2.761 15.523,5 10,5 C 4.477,5 0,2.761 0,0 C 0,-2.761 4.477,-5 10,-5 C 15.523,-5 20,-2.761 20,0 Z",
            DescribeShape("ellipse", "cx=\"10\" rx=\"10\" ry=\"5\""));
    }

    [TestMethod]
    public void Ellipse_AbsentRadius_TakesTheOther()
    {
        string circle = DescribeShape("ellipse", "rx=\"6\" ry=\"6\"");
        Assert.AreEqual(circle, DescribeShape("ellipse", "rx=\"6\""));
        Assert.AreEqual(circle, DescribeShape("ellipse", "ry=\"6\""));
        Assert.AreEqual(circle, DescribeShape("ellipse", "rx=\"6\" ry=\"auto\""));
        Assert.AreEqual(circle, DescribeShape("circle", "r=\"6\""));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("rx=\"0\" ry=\"5\"")]
    [DataRow("rx=\"5\" ry=\"0\"")]
    [DataRow("rx=\"0\"")]
    [DataRow("rx=\"auto\" ry=\"auto\"")]
    [DataRow("rx=\"-5\"")]
    public void Ellipse_ZeroOrBothAbsentRadii_IsNotRendered(string attributes)
    {
        Assert.AreEqual("none", DescribeShape("ellipse", attributes));
    }

    [TestMethod]
    public void Line_IsAnOpenSegmentAndKeepsZeroLength()
    {
        Assert.AreEqual("M 1,2 L 30,40", DescribeShape("line", "x1=\"1\" y1=\"2\" x2=\"30\" y2=\"40\""));
        Assert.AreEqual("M 0,0 L 5,0", DescribeShape("line", "x2=\"5\""));
        Assert.AreEqual("M 3,3 L 3,3", DescribeShape("line", "x1=\"3\" y1=\"3\" x2=\"3\" y2=\"3\""));
        Assert.AreEqual("M 0,0 L 0,0", DescribeShape("line", string.Empty));
    }

    [TestMethod]
    public void Polyline_AndPolygon_ReadPointLists()
    {
        Assert.AreEqual("M 1,2 L 3,4 L 5,6", DescribeShape("polyline", "points=\"1,2 3,4 5,6\""));
        Assert.AreEqual("M 1,2 L 3,4 L 5,6 Z", DescribeShape("polygon", "points=\"1,2 3,4 5,6\""));
        Assert.AreEqual("M 1,2 L 3,4 L 5,6", DescribeShape("polyline", "points=\" 1 2,3 4 , 5 6 \""));
        Assert.AreEqual("M 0.5,-1 L 0.5,0.5", DescribeShape("polyline", "points=\".5-1,.5.5\""));
        Assert.AreEqual("M 10,20 L 30,40", DescribeShape("polyline", "points=\"1e1,2e1 3e1,4e1\""));
    }

    [TestMethod]
    [DataRow("points=\"\"")]
    [DataRow("points=\"1,2\"")]
    [DataRow("points=\"1\"")]
    [DataRow("")]
    public void Polyline_FewerThanTwoPoints_IsNotRendered(string attributes)
    {
        Assert.AreEqual("none", DescribeShape("polyline", attributes));
        Assert.AreEqual("none", DescribeShape("polygon", attributes));
    }

    [TestMethod]
    public void Polyline_OddCoordinatesOrGarbage_RenderTheCompletePairs()
    {
        Assert.AreEqual("M 1,2 L 3,4", DescribeShape("polyline", "points=\"1,2 3,4 5\""));
        Assert.AreEqual("M 1,2 L 3,4", DescribeShape("polyline", "points=\"1,2 3,4 x 5,6\""));
        Assert.AreEqual("M 1,2 L 3,4", DescribeShape("polyline", "points=\"1,2 3,4,\""));
        Assert.AreEqual("M 1,2 L 3,4 Z", DescribeShape("polygon", "points=\"1,2 3,4 5\""));
        Assert.AreEqual("M 1,2 L 3,4", DescribeShape("polyline", "points=\"1,2 3,4,,5,6\""));
    }

    [TestMethod]
    public void CreatePath_NotAShapeOrEmptyData_HasNoGeometry()
    {
        Assert.IsNull(Shape("g", string.Empty));
        Assert.IsNull(Shape("path", string.Empty));
        Assert.IsNull(Shape("path", "d=\"\""));
        Assert.IsNull(Shape("path", "d=\"M 5 5\""));
        Assert.IsTrue(SvgShapes.IsShape("path") && SvgShapes.IsShape("polygon") && !SvgShapes.IsShape("text") && !SvgShapes.IsShape("g"));
        Assert.AreEqual("M 1,2 L 3,4", DescribeShape("path", "d=\"M1 2L3 4\""));
    }

    [TestMethod]
    public void HugeCoordinates_AreAnErrorAndNeverThrow()
    {
        Assert.AreEqual(string.Empty, Parse("M1e19 0 L 1 1", out bool startValid));
        Assert.IsFalse(startValid);
        Assert.AreEqual("M 0,0 L 1,1", Parse("M0 0 L1 1 l1e19 0", out bool relativeValid));
        Assert.IsFalse(relativeValid);

        // Two steps of 9e17 are fine each; their sum of 1.8e18 is beyond the bound of 1e18.
        Path sum = SvgPathData.Parse("M0 0 L9e17 0 l9e17 0", out bool sumValid);
        Assert.IsFalse(sumValid);
        Assert.AreEqual(2, sum.VerbCount);

        // Arcs of the largest sizes convert or end the path, and never throw or produce a point that is not finite.
        Path arc = SvgPathData.Parse("M0 0 A1e18 1e18 0 1 1 1e18 -1e18 a1e18 1e18 45 1 0 -1e18 1e18", out _);
        foreach (Vector2 point in arc.Points)
        {
            Assert.IsTrue(float.IsFinite(point.X) && float.IsFinite(point.Y));
        }

        Assert.IsNull(Shape("rect", "width=\"1e19\" height=\"1\""));
        Assert.IsNull(Shape("circle", "r=\"1e19\""));
    }

    // ----- diagnostics -----

    [TestMethod]
    public void PathAndPointErrors_ReportPS1410OncePerKind()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        Assert.IsNotNull(Shape("path", "d=\"M0 0 L1 1 L\"", reporter));
        Assert.IsNotNull(Shape("path", "d=\"M0 0 L1 1 L2\"", reporter));
        Assert.IsNotNull(Shape("polyline", "points=\"1,2 3,4 5\"", reporter));
        Assert.IsNull(Shape("path", "d=\"X\"", reporter));
        reporter.Complete();
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
        Assert.AreEqual(2, codes.Count(static code => code == "PS1410"), string.Join(",", codes));
    }

    [TestMethod]
    public void ValidShapes_ReportNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        Assert.IsNotNull(Shape("path", "d=\"M0 0 L1 1 Z\"", reporter));
        Assert.IsNotNull(Shape("polygon", "points=\"1,2 3,4 5,6\"", reporter));
        Assert.IsNotNull(Shape("rect", "width=\"1\" height=\"1\"", reporter));
        Assert.IsNull(Shape("rect", "width=\"0\" height=\"1\"", reporter));
        reporter.Complete();
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }
}
