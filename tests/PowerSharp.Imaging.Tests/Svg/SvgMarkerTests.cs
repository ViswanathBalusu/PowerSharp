// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of markers on paths, lines, polylines and polygons (T14.19.02, FR-IMG-515; SVG 1.1 section 11.6, SVG 2 section 11.6): start,
/// mid and end markers, the <c>marker</c> shorthand, <c>markerUnits</c>, size, reference point, <c>viewBox</c>, <c>orient</c> and the
/// clip of <c>overflow</c>. The expected display lists are written by hand in the canonical text of docs/formats/psdl-text.md: every
/// matrix is worked out from the numbers of the SVG (the placement is T(-ref) * S(stroke width) * R(angle) * T(vertex), with the
/// directions of the segments taken from the control points), not read back from the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-515")]
public sealed class SvgMarkerTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    // A 4 by 4 arrow whose reference point is its centre; its viewBox is its size, so the viewport transform is the identity, and a
    // marker draws as a clip of 0 0 4 4 around the arrow, translated so that the centre (2, 2) lands on the vertex.
    private const string ArrowAttributes = "markerWidth=\"4\" markerHeight=\"4\" refX=\"2\" refY=\"2\" viewBox=\"0 0 4 4\"";

    private static readonly string[] s_rightAngles = ["90", "90deg", "0.25turn", "100grad"];

    private const string ArrowShape = "<path d=\"M0 0 L4 2 L0 4 Z\"/>";

    // The marker content as it appears in the list the first time: the clip rectangle, the clip and the fill of the arrow.
    private const string FirstMarkerBody = "  path1 = M 0 0 L 4 0 L 4 4 L 0 4 Z\n  PushClip path1 NonZero antialias\n    path2 = M 0 0 L 4 2 L 0 4 Z\n    paint1 = Solid rgba(0 0 0 1)\n    FillPath path2 paint1 NonZero\n  PopClip\n";

    // The same later: the paths and the paint are known.
    private const string NextMarkerBody = "  PushClip path1 NonZero antialias\n    FillPath path2 paint1 NonZero\n  PopClip\n";

    private static string Arrow(string id, string extra = "orient=\"auto\" markerUnits=\"userSpaceOnUse\"")
    {
        return $"<marker id=\"{id}\" {ArrowAttributes} {extra}>{ArrowShape}</marker>";
    }

    private static string Render(string body, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null)
    {
        string xml = $"<svg xmlns=\"{Ns}\" width=\"100\" height=\"100\" overflow=\"visible\">{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var options = new SvgRenderOptions { Markers = new SvgMarkers(), Limits = limits ?? ImageLimits.Default };
        new SvgRenderTree(document, options, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink())).Render(builder);
        string[] lines = DisplayListTextWriter.ToText(builder.Build()).Split('\n');
        Assert.StartsWith("psdl-text 1", lines[0]);
        return string.Join('\n', lines[4..]);
    }

    private static string Place(string matrix, string body)
    {
        return $"PushTransform [{matrix}]\n{body}PopTransform\n";
    }

    private static int Count(string text, string part)
    {
        return text.Split(part).Length - 1;
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    // ---- start, mid and end on a polyline with orient=auto ----

    [TestMethod]
    public void Polyline_WithThreeMarkers_PlacesStartMidAndEndAlongTheDirections()
    {
        // Vertices (10,10), (30,10), (30,30). Start points along +x (0 deg), the mid vertex bisects +x and +y (45 deg), the end points along +y (90 deg).
        // The reference point (2,2) goes to the origin first: at 45 deg it moves to (0, -2.8284), plus the vertex (30, 10) is (30, 7.1716);
        // at 90 deg it moves to (2, -2), so (32, 28).
        string actual = Render(
            Arrow("m")
            + "<polyline points=\"10,10 30,10 30,30\" fill=\"none\" marker-start=\"url(#m)\" marker-mid=\"url(#m)\" marker-end=\"url(#m)\"/>");
        string expected = Place("1 0 0 1 8 8", FirstMarkerBody)
            + Place("0.707 0.707 -0.707 0.707 30 7.1716", NextMarkerBody)
            + Place("0 1 -1 0 32 28", NextMarkerBody);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Path_WithTheMarkerShorthand_DrawsAllThreeKinds()
    {
        string actual = Render(
            Arrow("m")
            + "<path d=\"M 10 10 L 30 10 L 30 30\" fill=\"none\" style=\"marker: url(#m)\"/>");
        string expected = Place("1 0 0 1 8 8", FirstMarkerBody)
            + Place("0.707 0.707 -0.707 0.707 30 7.1716", NextMarkerBody)
            + Place("0 1 -1 0 32 28", NextMarkerBody);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Line_HasAStartAndAnEndAndNoMid()
    {
        string actual = Render(
            Arrow("s") + Arrow("m") + Arrow("e")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-mid=\"url(#m)\"/>");
        Assert.AreEqual(string.Empty, actual);
        string both = Render(
            Arrow("m")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\" marker-end=\"url(#m)\"/>");
        string expected = Place("1 0 0 1 8 8", FirstMarkerBody) + Place("1 0 0 1 28 8", NextMarkerBody);
        Assert.AreEqual(expected, both);
    }

    // ---- a curved path ----

    [TestMethod]
    public void CurvedPath_WithStrokeWidthUnits_ScalesAndTurnsByTheEndTangents()
    {
        // M 10 50 C 10 10 50 10 50 50: the start tangent is to the first control point, (0,-40), -90 deg; the end tangent is from the
        // second control point, (0,40), 90 deg. markerUnits is strokeWidth (the default), stroke-width 2, so the scale is 2.
        // Start: T(-2,-2) S(2) = [2 0 0 2 -4 -4]; times R(-90) = (0,-1,1,0) the linear part is [0 -2 2 0] and the offset (-4,-4)*R = (-4, 4);
        // plus (10,50) is (6, 54). End: R(90) = (0,1,-1,0), linear [0 2 -2 0], offset (4, -4), plus (50,50) is (54, 46).
        string actual = Render(
            Arrow("m", "orient=\"auto\"")
            + "<path d=\"M 10 50 C 10 10 50 10 50 50\" fill=\"none\" stroke-width=\"2\" marker-start=\"url(#m)\" marker-mid=\"url(#m)\" marker-end=\"url(#m)\"/>");
        Assert.AreEqual(2, Count(actual, "PushClip path1"));
        Assert.Contains("PushTransform [0 -2 2 0 6 54]", actual);
        Assert.Contains("PushTransform [0 2 -2 0 54 46]", actual);
    }

    [TestMethod]
    public void CurvedPath_WithControlPointsOnTheEndPoints_UsesTheNextDirection()
    {
        // M 10 10 C 10 10 20 10 30 30: the first control point equals the start, so the start direction is to the second one: (10, 0), 0 deg.
        // The end direction is from the second control point (20,10) to (30,30): (10, 20), angle atan2(20, 10) = 63.4349 deg.
        // cos = 0.44721, sin = 0.89443. End placement: offset (-2,-2)*R = (0.8944, -2.6833), plus (30,30) is (30.8944, 27.3167). The text writes every float on a grid\n        // of 1/4096 (FR-DLS-091), so 0.44721 reads 0.4473 (1832/4096), 0.89443 reads 0.8945 (3664/4096) and 30.8944 reads 30.8945.
        string actual = Render(
            Arrow("m")
            + "<path d=\"M 10 10 C 10 10 20 10 30 30\" fill=\"none\" marker-start=\"url(#m)\" marker-end=\"url(#m)\"/>");
        Assert.StartsWith(Place("1 0 0 1 8 8", FirstMarkerBody), actual);
        Assert.Contains("PushTransform [0.4473 0.8945 -0.8945 0.4473 30.8945 27.3167]", actual);
    }

    // ---- directions at joins ----

    [TestMethod]
    public void Polygon_JoinsTheClosingSegmentAndTheFirstOne()
    {
        // 10,10 30,10 30,30 10,30 and the closing segment back to (10,10): five vertices (the closepath is the fifth). At the first and the last
        // the incoming direction is the closing segment (0,-20) and the outgoing one is (20,0): the bisector is -45 deg.
        // R(-45) = (0.707, -0.707, 0.707, 0.707); the offset (-2,-2)*R = (-2*0.707 - 2*0.707, 2*0.707 - 2*0.707) = (-2.8284, 0); plus (10,10).
        string actual = Render(
            Arrow("m")
            + "<polygon points=\"10,10 30,10 30,30 10,30\" fill=\"none\" marker-start=\"url(#m)\" marker-mid=\"url(#m)\" marker-end=\"url(#m)\"/>");
        Assert.AreEqual(5, Count(actual, "PushTransform ["));
        string first = Place("0.707 -0.707 0.707 0.707 7.1716 10", FirstMarkerBody);
        Assert.StartsWith(first, actual);
        Assert.EndsWith(Place("0.707 -0.707 0.707 0.707 7.1716 10", NextMarkerBody), actual);
    }

    [TestMethod]
    public void ZeroLengthSegment_TakesTheDirectionsOfItsNeighbours()
    {
        // M 10 10 L 30 10 L 30 10 L 30 30: the two vertices at (30,10) both see +x coming in and +y going out, so both are at 45 deg.
        string actual = Render(
            Arrow("m")
            + "<path d=\"M 10 10 L 30 10 L 30 10 L 30 30\" fill=\"none\" marker-mid=\"url(#m)\"/>");
        string expected = Place("0.707 0.707 -0.707 0.707 30 7.1716", FirstMarkerBody)
            + Place("0.707 0.707 -0.707 0.707 30 7.1716", NextMarkerBody);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Subpaths_EachStartAndEndTakeTheMidMarker()
    {
        // M 10 10 L 20 10 M 30 30 L 40 30: four vertices, so the second to the third are mid. (20,10) has only the incoming +x and (30,30)
        // only the outgoing +x: both are at 0 deg and the offsets are (-2,-2).
        string actual = Render(
            Arrow("m")
            + "<path d=\"M 10 10 L 20 10 M 30 30 L 40 30\" fill=\"none\" marker-mid=\"url(#m)\"/>");
        string expected = Place("1 0 0 1 18 8", FirstMarkerBody) + Place("1 0 0 1 28 28", NextMarkerBody);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Arc_IsOneSegment_SoNoMidMarkerLandsInsideIt()
    {
        // An arc is converted into several cubics but has two vertices; marker-mid draws only at the joins of the path.
        string arcOnly = Render(
            Arrow("m")
            + "<path d=\"M 10 10 A 20 20 0 0 1 50 10\" fill=\"none\" marker-mid=\"url(#m)\"/>");
        Assert.AreEqual(string.Empty, arcOnly);
        string joined = Render(
            Arrow("m")
            + "<path d=\"M 10 10 L 20 10 A 5 5 0 0 1 30 10 L 40 10\" fill=\"none\" marker-mid=\"url(#m)\"/>");
        Assert.AreEqual(2, Count(joined, "PushTransform ["));
    }

    // ---- orient ----

    [TestMethod]
    public void Orient_WithAnAngle_TurnsTheMarkerByThatAngle()
    {
        // 90 deg: R = (0,1,-1,0), the offset (-2,-2)*R = (2,-2), plus (10,10) is (12,8). 0.25turn and 100grad are the same angle.
        foreach (string orient in s_rightAngles)
        {
            string actual = Render(
                Arrow("m", $"orient=\"{orient}\" markerUnits=\"userSpaceOnUse\"")
                + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
            Assert.AreEqual(Place("0 1 -1 0 12 8", FirstMarkerBody), actual, orient);
        }
    }

    [TestMethod]
    public void Orient_AutoStartReverse_TurnsOnlyTheStartMarkerByAHalfTurn()
    {
        // The start marker at (10,10) points along +x, reversed to 180 deg: R = (-1,0,0,-1), the offset (2,2), plus the vertex is (12,12).
        // The end marker at (30,10) is the plain direction: 0 deg, offset (-2,-2), so (28,8).
        string actual = Render(
            Arrow("m", "orient=\"auto-start-reverse\" markerUnits=\"userSpaceOnUse\"")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\" marker-end=\"url(#m)\"/>");
        string expected = Place("-1 0 0 -1 12 12", FirstMarkerBody) + Place("1 0 0 1 28 8", NextMarkerBody);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Orient_Missing_IsZeroDegrees()
    {
        string actual = Render(
            Arrow("m", "markerUnits=\"userSpaceOnUse\"")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"30\" fill=\"none\" marker-start=\"url(#m)\"/>");
        Assert.AreEqual(Place("1 0 0 1 8 8", FirstMarkerBody), actual);
    }

    // ---- markerUnits, size, reference point, viewBox ----

    [TestMethod]
    public void MarkerUnits_StrokeWidth_ScalesByTheStrokeWidthOfTheShape()
    {
        // Stroke width 3 and orient 0: [3 0 0 3 ...], and the offset (-2,-2)*3 = (-6,-6), plus (10,10) is (4,4).
        string scaled = Render(
            Arrow("m", "orient=\"0\"")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke-width=\"3\" marker-start=\"url(#m)\"/>");
        Assert.AreEqual(Place("3 0 0 3 4 4", FirstMarkerBody), scaled);
        string unscaled = Render(
            Arrow("m", "orient=\"0\" markerUnits=\"userSpaceOnUse\"")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke-width=\"3\" marker-start=\"url(#m)\"/>");
        Assert.StartsWith(Place("1 0 0 1 8 8", FirstMarkerBody), unscaled);
    }

    [TestMethod]
    public void ViewBox_ScalesTheContentIntoTheMarkerViewport()
    {
        // markerWidth 10 by 10 with a viewBox of 0 0 5 5: scale 2. The reference point (2.5,2.5) is (5,5) in the viewport, so the placement
        // is a translation by (10-5, 10-5) = (5,5). The clip is the viewport, 0 0 10 10, and inside it the viewBox transform scales by 2.
        string actual = Render(
            "<marker id=\"m\" markerWidth=\"10\" markerHeight=\"10\" refX=\"2.5\" refY=\"2.5\" viewBox=\"0 0 5 5\" orient=\"0\" markerUnits=\"userSpaceOnUse\"><rect width=\"5\" height=\"5\"/></marker>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
        string expected = Place(
            "1 0 0 1 5 5",
            "  path1 = M 0 0 L 10 0 L 10 10 L 0 10 Z\n  PushClip path1 NonZero antialias\n    PushTransform [2 0 0 2 0 0]\n      path2 = M 0 0 L 5 0 L 5 5 L 0 5 Z\n      paint1 = Solid rgba(0 0 0 1)\n      FillPath path2 paint1 NonZero\n    PopTransform\n  PopClip\n");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void ViewBox_WithPreserveAspectRatio_CentresTheContent()
    {
        // viewBox 0 0 5 2.5 into 10 by 10 (xMidYMid meet): scale 2, the content is 10 by 5 and is moved down by 2.5. The reference point (0,0)
        // is at (0, 2.5) in the viewport, so the placement moves by (10, 10-2.5).
        string actual = Render(
            "<marker id=\"m\" markerWidth=\"10\" markerHeight=\"10\" viewBox=\"0 0 5 2.5\" orient=\"0\" markerUnits=\"userSpaceOnUse\"><rect width=\"5\" height=\"2.5\"/></marker>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
        Assert.StartsWith("PushTransform [1 0 0 1 10 7.5]\n", actual);
        Assert.Contains("PushTransform [2 0 0 2 0 2.5]", actual);
    }

    [TestMethod]
    public void MarkerSize_DefaultsToThreeAndRefPointToTheOrigin()
    {
        // No markerWidth, markerHeight or refX, refY: a 3 by 3 clip at the vertex.
        string actual = Render(
            "<marker id=\"m\" orient=\"0\" markerUnits=\"userSpaceOnUse\"><rect width=\"1\" height=\"1\"/></marker>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
        Assert.StartsWith("PushTransform [1 0 0 1 10 10]\n  path1 = M 0 0 L 3 0 L 3 3 L 0 3 Z\n  PushClip path1", actual);
    }

    // ---- overflow ----

    [TestMethod]
    public void Overflow_Visible_DoesNotClip()
    {
        string actual = Render(
            "<marker id=\"m\" " + ArrowAttributes + " orient=\"0\" markerUnits=\"userSpaceOnUse\" overflow=\"visible\">" + ArrowShape + "</marker>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
        string expected = Place("1 0 0 1 8 8", "  path1 = M 0 0 L 4 2 L 0 4 Z\n  paint1 = Solid rgba(0 0 0 1)\n  FillPath path1 paint1 NonZero\n");
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Overflow_Default_ClipsToTheViewport()
    {
        string actual = Render(
            Arrow("m")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
        Assert.Contains("PushClip path1 NonZero antialias", actual);
    }

    // ---- nothing is drawn ----

    [TestMethod]
    public void Markers_OnOtherElements_AreNotDrawn()
    {
        string actual = Render(
            Arrow("m")
            + "<rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" fill=\"none\" marker-start=\"url(#m)\" marker-mid=\"url(#m)\" marker-end=\"url(#m)\"/>");
        Assert.IsFalse(actual.Contains("PushClip", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Marker_WithZeroSizeOrMissingOrOfAnotherKind_DrawsNothing()
    {
        string zero = Render(
            "<marker id=\"m\" markerWidth=\"0\" markerHeight=\"4\"><rect width=\"1\" height=\"1\"/></marker>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>");
        Assert.AreEqual(string.Empty, zero);
        string missing = Render("<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#nothing)\"/>");
        Assert.AreEqual(string.Empty, missing);
        string other = Render(
            "<g id=\"g\"><rect width=\"1\" height=\"1\"/></g>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#g)\"/>");
        Assert.IsFalse(other.Contains("PushTransform [1 0 0 1 10 10]", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Marker_WithZeroStrokeWidth_AndStrokeWidthUnits_DrawsNothing()
    {
        string actual = Render(
            Arrow("m", "orient=\"0\"")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" stroke-width=\"0\" marker-start=\"url(#m)\"/>");
        Assert.AreEqual(string.Empty, actual);
    }

    // ---- marker content ----

    [TestMethod]
    public void MarkerContent_DoesNotInheritFromTheShape()
    {
        // The arrow is black although the path has a red fill: a marker inherits from its own ancestors, not from the referencing shape.
        string actual = Render(
            Arrow("m")
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"red\" stroke=\"none\" marker-start=\"url(#m)\"/>");
        Assert.Contains("= Solid rgba(0 0 0 1)", actual);
    }

    // ---- limits and cycles ----

    [TestMethod]
    public void Marker_ThatReferencesItself_IsDrawnOnceAndReportsACycle()
    {
        var sink = new CollectingDiagnosticsSink();
        string actual = Render(
            "<marker id=\"m\" markerWidth=\"4\" markerHeight=\"4\" orient=\"0\" markerUnits=\"userSpaceOnUse\"><path d=\"M 0 0 L 2 2\" marker-start=\"url(#m)\"/></marker>"
            + "<line x1=\"10\" y1=\"10\" x2=\"30\" y2=\"10\" fill=\"none\" marker-start=\"url(#m)\"/>",
            sink);
        Assert.AreEqual(1, Count(actual, "PushClip"));
        Assert.AreEqual("PS1411", string.Join(",", Codes(sink)));
    }

    [TestMethod]
    public void ManyVertices_AreBoundedByTheElementLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        string points = string.Join(' ', Enumerable.Range(0, 40).Select(static i => $"{i},{i % 2}"));
        string actual = Render(
            Arrow("m")
            + $"<polyline points=\"{points}\" fill=\"none\" marker-mid=\"url(#m)\"/>",
            sink,
            new ImageLimits { MaxSvgElements = 20 });
        int drawn = Count(actual, "PushClip path1");
        Assert.IsTrue(drawn > 0 && drawn < 38, "drawn " + drawn);
        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    // ---- the vertices of path data, without the display list ----

    [TestMethod]
    public void Vertices_OfPathData_RecordTheDirectionsOfEachSegment()
    {
        var segments = new List<SvgPathSegment>();
        _ = SvgPathData.Parse("M 0 0 L 10 0 Q 20 0 20 10 Z", out bool valid, segments);
        Assert.IsTrue(valid);
        SvgMarkerVertex[] vertices = SvgMarkerVertices.Build(segments);
        Assert.AreEqual(4, vertices.Length);
        // The quadratic leaves along +x ((20,0) - (10,0)) and arrives along +y ((20,10) - (20,0)); the closepath goes from (20,10) to (0,0).
        Assert.AreEqual(new Vector2(20f, 10f), vertices[2].Position);
        Assert.AreEqual(new Vector2(0f, 10f), vertices[2].Incoming);
        Assert.AreEqual(new Vector2(-20f, -10f), vertices[2].Outgoing);
        Assert.AreEqual(new Vector2(0f, 0f), vertices[3].Position);
        Assert.AreEqual(new Vector2(-20f, -10f), vertices[3].Incoming);
        Assert.AreEqual(new Vector2(10f, 0f), vertices[3].Outgoing);
    }

    [TestMethod]
    public void AutoDirection_OfOppositeDirections_IsAQuarterTurnFromTheIncoming()
    {
        var vertex = new SvgMarkerVertex(Vector2.Zero, true, new Vector2(1f, 0f), true, new Vector2(-1f, 0f));
        (double x, double y) = vertex.GetAutoDirection();
        Assert.AreEqual(0.0, x, 1e-12);
        Assert.AreEqual(1.0, y, 1e-12);
    }
}
