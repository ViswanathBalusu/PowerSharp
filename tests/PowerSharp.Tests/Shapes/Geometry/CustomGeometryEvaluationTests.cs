// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Evaluation of custom geometry (T09.04.06, FR-SHP-161, FR-SHP-120, FR-SHP-303): twenty freeforms read from <c>a:custGeom</c>
/// against snapshots and against the reference evaluation of their XML (<see cref="ReferenceGeometry"/>), every preset definition
/// read as custom geometry against the preset itself, and the geometry that is invalid or over a limit.
/// </summary>
/// <remarks>
/// The corpus holds no presentation with freeforms, so the twenty are written by the team
/// (<c>Freeforms/freeforms.xml</c>). Their snapshots were first computed with a separate implementation of spec 09 sections 6.4 to
/// 6.7, arcs and bounds included, and the evaluator was then compared with them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-161")]
[Requirement("FR-SHP-120")]
[Requirement("FR-SHP-303")]
public sealed class CustomGeometryEvaluationTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string InvalidGeometry = "PS0907";

    private static readonly Length s_size = new(1000);

    private static readonly Lazy<XElement[]> s_freeforms = new(static () =>
        [.. XDocument.Load(RepositoryFiles.Path("tests/PowerSharp.Tests/Shapes/Geometry/Freeforms/freeforms.xml")).Root!.Elements("freeform")]);

    public static IEnumerable<object[]> Freeforms => s_freeforms.Value.Select(static f => new object[] { (string)f.Attribute("name")! });

    private static CustomGeometryRead Read(string custGeom, CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        string xml = $"<p:spPr xmlns:p=\"{P}\" xmlns:a=\"{A}\">{custGeom}</p:spPr>";
        var context = new PptxReadContext(new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink())));
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/slides/slide1.xml", ownsStream: true);
        while (!CustomGeometryReader.IsCustomGeometry(reader))
        {
            Assert.IsTrue(reader.Read(), "The XML has no a:custGeom.");
        }

        return CustomGeometryReader.Read(context, reader);
    }

    private static CustomGeometry ReadClean(string custGeom)
    {
        var sink = new CollectingDiagnosticsSink();
        CustomGeometryRead read = Read(custGeom, sink);
        Assert.AreEqual(string.Empty, Describe(sink));
        Assert.IsFalse(read.LimitExceeded);
        return read.Geometry;
    }

    private static (EvaluatedGeometry Geometry, string Diagnostics) Evaluate(ShapeGeometry geometry, ResourceLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        EvaluatedGeometry evaluated = GeometryEvaluator.EvaluateGeometry(geometry, s_size, s_size, new GeometryEvaluationContext(new DiagnosticsReporter(sink), limits: limits));
        return (evaluated, Describe(sink));
    }

    // One line per diagnostic: code, subject and reference.
    private static string Describe(CollectingDiagnosticsSink sink)
    {
        return string.Join('\n', sink.Diagnostics.Select(static d => d.Code.Value + " " + Argument(d, "guide") + " -> " + Argument(d, "reference")));
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Where(a => a.Key == name).Select(static a => a.Value).SingleOrDefault() ?? string.Empty;
    }

    private static (XElement Definition, (long Width, long Height)[] Sizes) Freeform(string name)
    {
        XElement freeform = s_freeforms.Value.Single(f => (string)f.Attribute("name")! == name);
        (long, long)[] sizes =
        [
            .. ((string)freeform.Attribute("sizes")!).Split(' ').Select(static size =>
            {
                string[] sides = size.Split('x');
                return (long.Parse(sides[0], CultureInfo.InvariantCulture), long.Parse(sides[1], CultureInfo.InvariantCulture));
            }),
        ];
        return (freeform.Element(XName.Get("custGeom", A))!, sizes);
    }

    private static string Number(double value, string format = "F3")
    {
        string text = value.ToString(format, CultureInfo.InvariantCulture);
        return text.Trim('-', '0', '.').Length == 0 ? text.TrimStart('-') : text;
    }

    private static string Numbers(params double[] values)
    {
        return string.Join(' ', values.Select(static v => Number(v)));
    }

    private static string Text(EvaluatedRect rect)
    {
        return Numbers(rect.Left, rect.Top, rect.Right, rect.Bottom);
    }

    private static string Text(EvaluatedHandleBinding binding)
    {
        static string Limit(double? value)
        {
            return value is double v ? Number(v) : "-";
        }

        return $"{binding.Guide ?? "-"} {Limit(binding.Minimum)}..{Limit(binding.Maximum)}";
    }

    private static string Text(EvaluatedSegment s)
    {
        return s.Kind switch
        {
            SegmentKind.MoveTo => "M " + Numbers(s.X1, s.Y1),
            SegmentKind.LineTo => "L " + Numbers(s.X1, s.Y1),
            SegmentKind.QuadTo => "Q " + Numbers(s.X1, s.Y1, s.X2, s.Y2),
            SegmentKind.CubicTo => "C " + Numbers(s.X1, s.Y1, s.X2, s.Y2, s.X3, s.Y3),
            _ => "Z",
        };
    }

    // The whole evaluated geometry, rounded to a thousandth of an EMU (directions to a millionth of a radian).
    private static string Dump(CustomGeometry geometry, EvaluatedGeometry g, long width, long height)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"size {width} x {height}\n");
        foreach (string name in geometry.AdjustValues.Concat(geometry.Guides).Select(static gd => gd.Name).Distinct(StringComparer.Ordinal))
        {
            text.Append(CultureInfo.InvariantCulture, $"guide {name} {Number(g.GetGuide(name))}\n");
        }

        for (int i = 0; i < g.Paths.Count; i++)
        {
            EvaluatedPath path = g.Paths[i];
            text.Append(CultureInfo.InvariantCulture, $"path {i} fill {path.Fill}, stroke {(path.Stroke ? "yes" : "no")}, extrusion {(path.ExtrusionOk ? "yes" : "no")}\n");
            foreach (EvaluatedSegment segment in path.Segments)
            {
                text.Append("  ").Append(Text(segment)).Append('\n');
            }
        }

        text.Append("bounds ").Append(Text(g.PathBounds)).Append('\n');
        for (int i = 0; i < g.ConnectionSites.Count; i++)
        {
            EvaluatedConnectionSite site = g.ConnectionSites[i];
            text.Append(CultureInfo.InvariantCulture, $"site {i} {Numbers(site.X, site.Y)} direction {Number(site.Direction, "F6")}\n");
        }

        for (int i = 0; i < g.Handles.Count; i++)
        {
            EvaluatedHandle handle = g.Handles[i];
            text.Append(CultureInfo.InvariantCulture, $"handle {i} {handle.Kind} {Numbers(handle.X, handle.Y)}, {Text(handle.First)}, {Text(handle.Second)}\n");
        }

        return text.Append("text ").Append(Text(g.TextRect)).Append('\n').ToString();
    }

    private static void AreClose(double expected, double actual, string what)
    {
        Assert.AreEqual(expected, actual, 1e-6 + (1e-12 * Math.Abs(expected)), what);
    }

    private static void AreClose(ReferenceGeometry.ReferenceBinding expected, EvaluatedHandleBinding actual)
    {
        Assert.AreEqual(expected.Guide, actual.Guide);
        Assert.AreEqual(expected.Minimum.HasValue, actual.Minimum.HasValue);
        Assert.AreEqual(expected.Maximum.HasValue, actual.Maximum.HasValue);
        AreClose(expected.Minimum.GetValueOrDefault(), actual.Minimum.GetValueOrDefault(), "minimum");
        AreClose(expected.Maximum.GetValueOrDefault(), actual.Maximum.GetValueOrDefault(), "maximum");
    }

    private static GeometryGuide Gd(string name, string formula)
    {
        return new GeometryGuide(name, GuideFormula.Parse(formula, name));
    }

    private static GeometryPoint Pt(GeometryValue x, GeometryValue y)
    {
        return new GeometryPoint(x, y);
    }

    private static GeometryValue V(long literal)
    {
        return GeometryValue.Of(literal);
    }

    private static GeometryValue G(string name)
    {
        return GeometryValue.Guide(name);
    }

    private static GeometryPath Line(GeometryValue x, GeometryValue y)
    {
        return new GeometryPath(0, 0, PathFillMode.None, true, true, [new MoveToCommand(Pt(V(1), V(2))), new LineToCommand(Pt(x, y))]);
    }

    private static CustomGeometry Geometry(GeometryGuide[] adjustValues, GeometryGuide[] guides, params GeometryPath[] paths)
    {
        return new CustomGeometry(adjustValues, guides, [], [], null, paths);
    }

    private static void IsLine(EvaluatedPath path, double x, double y)
    {
        EvaluatedSegment[] expected = [new(SegmentKind.MoveTo, 1, 2, 0, 0, 0, 0), new(SegmentKind.LineTo, x, y, 0, 0, 0, 0)];
        CollectionAssert.AreEqual(expected, path.Segments.ToArray());
    }

    private static void IsEmpty(EvaluatedGeometry g)
    {
        Assert.IsEmpty(g.Paths);
        Assert.IsEmpty(g.ConnectionSites);
        Assert.IsEmpty(g.Handles);
        Assert.AreEqual(EvaluatedRect.Empty, g.PathBounds);
        Assert.AreEqual(new EvaluatedRect(0, 0, 1000, 1000), g.TextRect);
        Assert.AreEqual(500.0, g.GetGuide("hc"), "the built-in guides have their values");
    }

    // ------------------------------------------------------------------ the twenty freeforms

    [TestMethod]
    [DynamicData(nameof(Freeforms))]
    public void Freeform_EvaluatesToTheReviewedSnapshot(string name)
    {
        (XElement definition, (long Width, long Height)[] sizes) = Freeform(name);
        CustomGeometry geometry = ReadClean(definition.ToString());
        var dumps = new List<string>();
        foreach ((long width, long height) in sizes)
        {
            var sink = new CollectingDiagnosticsSink();
            EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, new Length(width), new Length(height), new DiagnosticsReporter(sink));
            Assert.AreEqual(string.Empty, Describe(sink));
            dumps.Add(Dump(geometry, g, width, height));
        }

        Snapshot.Match(string.Join('\n', dumps), name);
    }

    [TestMethod]
    [DynamicData(nameof(Freeforms))]
    public void Freeform_MatchesTheReferenceEvaluationOfItsXml(string name)
    {
        (XElement definition, (long Width, long Height)[] sizes) = Freeform(name);
        CustomGeometry geometry = ReadClean(definition.ToString());
        foreach ((long width, long height) in sizes)
        {
            EvaluatedGeometry g = GeometryEvaluator.Evaluate(geometry, new Length(width), new Length(height));
            ReferenceGeometry.Evaluation expected = ReferenceGeometry.Of(definition).Evaluate(width, height);

            foreach (string guide in expected.Defined)
            {
                AreClose(expected.Values[guide], g.GetGuide(guide), guide);
            }

            Assert.HasCount(expected.Sites.Count, g.ConnectionSites);
            for (int i = 0; i < expected.Sites.Count; i++)
            {
                AreClose(expected.Sites[i].X, g.ConnectionSites[i].X, "site x");
                AreClose(expected.Sites[i].Y, g.ConnectionSites[i].Y, "site y");
                AreClose(expected.Sites[i].Direction, g.ConnectionSites[i].Direction, "site direction");
            }

            Assert.HasCount(expected.Handles.Count, g.Handles);
            for (int i = 0; i < expected.Handles.Count; i++)
            {
                ReferenceGeometry.ReferenceHandle handle = expected.Handles[i];
                Assert.AreEqual(handle.Polar ? HandleKind.Polar : HandleKind.XY, g.Handles[i].Kind);
                AreClose(handle.X, g.Handles[i].X, "handle x");
                AreClose(handle.Y, g.Handles[i].Y, "handle y");
                AreClose(handle.First, g.Handles[i].First);
                AreClose(handle.Second, g.Handles[i].Second);
            }

            AreClose(expected.TextRect.Left, g.TextRect.Left, "text left");
            AreClose(expected.TextRect.Top, g.TextRect.Top, "text top");
            AreClose(expected.TextRect.Right, g.TextRect.Right, "text right");
            AreClose(expected.TextRect.Bottom, g.TextRect.Bottom, "text bottom");

            // The lines and curves of every path without arcs, which the reference does not evaluate.
            Assert.HasCount(expected.Paths.Count, g.Paths);
            for (int p = 0; p < expected.Paths.Count; p++)
            {
                if (expected.Paths[p].HasArc)
                {
                    continue;
                }

                EvaluatedSegment[] drawn = [.. g.Paths[p].Segments.Where(static s => s.Kind is not (SegmentKind.MoveTo or SegmentKind.Close))];
                double[][] points = [.. expected.Paths[p].Commands.Where(static c => c.Kind is not ("moveTo" or "close")).Select(static c => c.Points)];
                Assert.HasCount(points.Length, drawn);
                for (int i = 0; i < points.Length; i++)
                {
                    double[] actual = [drawn[i].X1, drawn[i].Y1, drawn[i].X2, drawn[i].Y2, drawn[i].X3, drawn[i].Y3];
                    for (int k = 0; k < actual.Length; k++)
                    {
                        AreClose(k < points[i].Length ? points[i][k] : 0.0, actual[k], "coordinate");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void TheFreeforms_AreTwentyAndCoverEveryCommandFillModeHandleKindAndOperator()
    {
        CustomGeometry[] all = [.. Freeforms.Select(static f => ReadClean(Freeform((string)f[0]).Definition.ToString()))];
        GeometryPath[] paths = [.. all.SelectMany(static g => g.Paths)];

        Assert.HasCount(20, all);
        Assert.AreEqual(6, paths.SelectMany(static p => p.Commands).Select(static c => c.GetType()).Distinct().Count());
        Assert.AreEqual(2, all.SelectMany(static g => g.Handles).Select(static h => h.GetType()).Distinct().Count());
        Assert.AreEqual(6, paths.Select(static p => p.Fill).Distinct().Count());
        Assert.AreEqual(17, all.SelectMany(static g => g.Guides).Select(static g => g.Formula.Operator).Distinct().Count());
    }

    // ------------------------------------------------------------------ the same engine as presets (FR-SHP-161)

    [TestMethod]
    public void EveryPresetDefinition_ReadAsCustomGeometry_EvaluatesExactlyAsThePreset()
    {
        XElement root = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/presetShapeDefinitions.xml")).Root!;
        int compared = 0;
        for (int i = 0; i < PresetShapeTokens.Count; i++)
        {
            string token = PresetShapeTokens.ToToken((PresetShape)i);
            if (root.Elements(token).FirstOrDefault() is not { } definition)
            {
                // The attachment has no upArrow; the generator supplies it.
                Assert.AreEqual("upArrow", token);
                continue;
            }

            // Two errata of the attachment, which the generator reads the same way: the third site of curvedLeftArrow has the angle
            // cd3 (cd2), and eight formulas of the circular arrows are "+- x 0 y 0", with a surplus operand.
            string xml = string.Concat(definition.Elements()).Replace("\"cd3\"", "\"cd2\"", StringComparison.Ordinal);
            xml = Regex.Replace(xml, "(\"\\+- [^ \"]+ 0 [^ \"]+) 0\"", "$1\"", RegexOptions.CultureInvariant);
            CustomGeometry custom = ReadClean("<a:custGeom>" + xml + "</a:custGeom>");
            foreach ((long width, long height) in new[] { (914_400L, 914_400L), (2_743_200L, 914_400L), (0L, 914_400L) })
            {
                var sink = new CollectingDiagnosticsSink();
                EvaluatedGeometry actual = GeometryEvaluator.Evaluate(custom, new Length(width), new Length(height), new DiagnosticsReporter(sink));
                EvaluatedGeometry expected = GeometryEvaluator.Evaluate(PresetGeometry.Create((PresetShape)i), new Length(width), new Length(height));

                Assert.AreEqual(string.Empty, Describe(sink), token);
                Assert.HasCount(expected.Paths.Count, actual.Paths, token);
                for (int p = 0; p < expected.Paths.Count; p++)
                {
                    EvaluatedPath e = expected.Paths[p];
                    EvaluatedPath a = actual.Paths[p];
                    Assert.AreEqual((e.Fill, e.Stroke, e.ExtrusionOk), (a.Fill, a.Stroke, a.ExtrusionOk), token);
                    CollectionAssert.AreEqual(e.Segments.ToArray(), a.Segments.ToArray(), token);
                }

                CollectionAssert.AreEqual(expected.ConnectionSites.ToArray(), actual.ConnectionSites.ToArray(), token);
                CollectionAssert.AreEqual(expected.Handles.ToArray(), actual.Handles.ToArray(), token);
                Assert.AreEqual(expected.TextRect, actual.TextRect, token);
                Assert.AreEqual(expected.PathBounds, actual.PathBounds, token);
            }

            compared++;
        }

        Assert.AreEqual(186, compared);
    }

    [TestMethod]
    public void APathThatIsNotFinite_IsDroppedWithPS0910_AndTheOthersAreKept()
    {
        // 2^40 squared five times is 2^1280, beyond the range of a double.
        GeometryGuide[] guides = [Gd("a", "val 1099511627776"), .. Enumerable.Repeat(Gd("a", "*/ a a 1"), 5)];
        var sink = new CollectingDiagnosticsSink();

        EvaluatedGeometry g = GeometryEvaluator.Evaluate(Geometry([], guides, Line(G("a"), V(0)), Line(V(3), V(4))), s_size, s_size, new DiagnosticsReporter(sink));

        IsLine(g.Paths.Single(), 3, 4);
        Assert.AreEqual("PS0910", sink.Diagnostics.Single().Code.Value);
    }

    // ------------------------------------------------------------------ invalid references (FR-SHP-120)

    [TestMethod]
    public void ForwardReferencesAndCycles_EvaluateToZeroWithPS0907_AndTheRestOfTheGeometryIsUsable()
    {
        const string Xml =
            "<a:custGeom><a:gdLst>"
            + "<a:gd name=\"ok\" fmla=\"*/ w 1 4\"/>"
            + "<a:gd name=\"self\" fmla=\"+- self 1 0\"/>"
            + "<a:gd name=\"early\" fmla=\"+- late 5 0\"/>"
            + "<a:gd name=\"late\" fmla=\"+- ok 1 0\"/>"
            + "<a:gd name=\"ping\" fmla=\"+- pong 1 0\"/>"
            + "<a:gd name=\"pong\" fmla=\"+- ping 7 0\"/>"
            + "</a:gdLst><a:pathLst>"
            + "<a:path><a:moveTo><a:pt x=\"1\" y=\"2\"/></a:moveTo><a:lnTo><a:pt x=\"early\" y=\"self\"/></a:lnTo></a:path>"
            + "<a:path><a:moveTo><a:pt x=\"1\" y=\"2\"/></a:moveTo><a:lnTo><a:pt x=\"late\" y=\"pong\"/></a:lnTo></a:path>"
            + "</a:pathLst></a:custGeom>";
        var readSink = new CollectingDiagnosticsSink();
        CustomGeometry geometry = Read(Xml, readSink).Geometry;

        (EvaluatedGeometry g, string diagnostics) = Evaluate(geometry);

        const string Expected = "PS0907 self -> self\nPS0907 early -> late\nPS0907 ping -> pong";
        Assert.AreEqual(Expected, diagnostics);
        Assert.AreEqual(Expected, Describe(readSink), "the read reports the same references");
        Assert.AreEqual(0.0, g.GetGuide("self"));
        Assert.AreEqual(0.0, g.GetGuide("early"));
        Assert.AreEqual(0.0, g.GetGuide("ping"));
        Assert.AreEqual(251.0, g.GetGuide("late"));
        Assert.AreEqual(7.0, g.GetGuide("pong"), "only the first guide of a cycle has a forward reference");
        Assert.HasCount(2, g.Paths);
        IsLine(g.Paths[0], 0, 0);
        IsLine(g.Paths[1], 251, 7);
    }

    [TestMethod]
    public void UnknownGuidesInFormulas_AndAdjustValuesThatReferToGuides_EvaluateToZero()
    {
        CustomGeometry geometry = Geometry(
            [Gd("adj1", "val 5"), Gd("adj2", "val adj1"), Gd("adj3", "val w")],
            [Gd("x", "+- nowhere 9 0"), Gd("y", "+- adj1 adj3 0")],
            Line(G("x"), G("y")));

        (EvaluatedGeometry g, string diagnostics) = Evaluate(geometry);

        Assert.AreEqual("PS0907 adj2 -> adj1\nPS0907 x -> nowhere", diagnostics);
        Assert.AreEqual(0.0, g.GetGuide("adj2"));
        IsLine(g.Paths.Single(), 0, 1005);
    }

    [TestMethod]
    public void UnknownNamesOutsideFormulas_AreZeroAndReportedOnceEachWithTheirPlace()
    {
        var geometry = new CustomGeometry(
            [Gd("adj", "val 5")],
            [],
            [new XYHandle(Pt(G("h1"), V(3)), "adj", null, G("h2"), null, null, null)],
            [new ConnectionSite(G("s1"), Pt(V(7), G("s2")))],
            new GeometryTextRect(G("t1"), V(10), V(20), V(30)),
            [
                Line(V(3), V(4)),
                new GeometryPath(0, 0, PathFillMode.Normal, true, true, [new MoveToCommand(Pt(V(1), V(2))), new LineToCommand(Pt(G("p1"), G("p1"))), new LineToCommand(Pt(G("h1"), G("adj")))]),
            ]);

        (EvaluatedGeometry g, string diagnostics) = Evaluate(geometry);

        Assert.AreEqual(
            "PS0907 handle 0 -> h2\nPS0907 handle 0 -> h1\nPS0907 connection site 0 -> s1\nPS0907 connection site 0 -> s2\nPS0907 text rectangle -> t1\nPS0907 path 1, command 1 -> p1",
            diagnostics);
        Assert.AreEqual(new EvaluatedHandle(HandleKind.XY, 0, 3, new EvaluatedHandleBinding("adj", null, 0), new EvaluatedHandleBinding(null, null, null)), g.Handles.Single());
        Assert.AreEqual(new EvaluatedConnectionSite(7, 0, 0), g.ConnectionSites.Single());
        Assert.AreEqual(new EvaluatedRect(0, 10, 20, 30), g.TextRect);
        IsLine(g.Paths[0], 3, 4);
        Assert.AreEqual("M 1.000 2.000|L 0.000 0.000|L 0.000 5.000", string.Join('|', g.Paths[1].Segments.Select(Text)));
        Assert.AreEqual(diagnostics, Evaluate(geometry).Diagnostics, "every evaluation reports them, also when the geometry is already compiled");
    }

    [TestMethod]
    public void AHandleBoundToANameThatIsNotAnAdjustValue_IsNotBound()
    {
        CustomGeometry geometry = Geometry([Gd("adj", "val 1"), Gd("adj", "val 2")], [Gd("x", "val 3")]) with
        {
            Handles = [new PolarHandle(Pt(V(1), V(2)), "adj", V(0), V(9), "x", V(4), V(5))],
        };

        (EvaluatedGeometry g, string diagnostics) = Evaluate(geometry);

        Assert.AreEqual("PS0907 handle 0 -> x", diagnostics);
        Assert.AreEqual(new EvaluatedHandle(HandleKind.Polar, 1, 2, new EvaluatedHandleBinding("adj", 0, 9), new EvaluatedHandleBinding(null, 4, 5)), g.Handles.Single());
    }

    [TestMethod]
    public void MissingPathsCommandsAndHandles_AreReportedAndTheRestIsDrawn()
    {
        var geometry = new CustomGeometry(
            [],
            [],
            [null!],
            [],
            null,
            [null!, new GeometryPath(0, 0, PathFillMode.None, true, true, [new MoveToCommand(Pt(V(1), V(2))), null!, new LineToCommand(Pt(V(3), V(4)))])]);

        (EvaluatedGeometry g, string diagnostics) = Evaluate(geometry);

        Assert.AreEqual("PS0907 handle 0 -> handle\nPS0907 path 0 -> path\nPS0907 path 1, command 1 -> command", diagnostics);
        Assert.HasCount(2, g.Paths);
        Assert.IsEmpty(g.Paths[0].Segments);
        IsLine(g.Paths[1], 3, 4);
        Assert.IsNull(g.Handles.Single().First.Guide);
    }

    // ------------------------------------------------------------------ limits (FR-SHP-303)

    [TestMethod]
    public void MoreGuidesThanTheLimit_EvaluateToEmptyGeometryWithPS0907()
    {
        CustomGeometry geometry = Geometry([Gd("adj", "val 5")], [Gd("a", "val 6"), Gd("b", "val 7")], Line(V(3), V(4)));

        (EvaluatedGeometry over, string diagnostics) = Evaluate(geometry, new ResourceLimits { MaxGeometryGuides = 2 });
        (EvaluatedGeometry at, string none) = Evaluate(geometry, new ResourceLimits { MaxGeometryGuides = 3 });

        Assert.AreEqual("PS0907 (whole geometry) -> MaxGeometryGuides", diagnostics);
        IsEmpty(over);
        Assert.AreEqual(0.0, over.GetGuide("a"));
        Assert.AreEqual(string.Empty, none);
        IsLine(at.Paths.Single(), 3, 4);
    }

    [TestMethod]
    public void MoreGuidesThanTheDefaultLimit_EvaluateToEmptyGeometryThroughThePublicMethod()
    {
        long limit = new ResourceLimits().MaxGeometryGuides;
        GeometryGuide[] guides = [.. Enumerable.Repeat(Gd("g", "val 1"), (int)limit + 1)];
        var sink = new CollectingDiagnosticsSink();

        EvaluatedGeometry over = GeometryEvaluator.Evaluate(Geometry([], guides, Line(V(3), V(4))), s_size, s_size, new DiagnosticsReporter(sink));
        EvaluatedGeometry at = GeometryEvaluator.Evaluate(Geometry([], guides[1..], Line(V(3), V(4))), s_size, s_size);

        IsEmpty(over);
        Assert.AreEqual(InvalidGeometry, sink.Diagnostics.Single().Code.Value);
        IsLine(at.Paths.Single(), 3, 4);
    }

    [TestMethod]
    public void MorePathCommandsThanTheLimit_InAllPathsTogether_EvaluateToEmptyGeometryWithPS0907()
    {
        CustomGeometry geometry = Geometry([], [], Line(V(3), V(4)), Line(V(5), V(6)));

        (EvaluatedGeometry over, string diagnostics) = Evaluate(geometry, new ResourceLimits { MaxGeometryPathCommands = 3 });
        (EvaluatedGeometry at, string none) = Evaluate(geometry, new ResourceLimits { MaxGeometryPathCommands = 4 });

        Assert.AreEqual("PS0907 (whole geometry) -> MaxGeometryPathCommands", diagnostics);
        IsEmpty(over);
        Assert.AreEqual(string.Empty, none);
        Assert.HasCount(2, at.Paths);
    }

    [TestMethod]
    public void GeometryThatTheReaderCutAtALimit_EvaluatesToEmptyGeometry()
    {
        const string Xml =
            "<a:custGeom><a:gdLst><a:gd name=\"a\" fmla=\"val 1\"/><a:gd name=\"b\" fmla=\"val 2\"/></a:gdLst>"
            + "<a:pathLst><a:path><a:moveTo><a:pt x=\"1\" y=\"2\"/></a:moveTo><a:lnTo><a:pt x=\"3\" y=\"4\"/></a:lnTo></a:path></a:pathLst></a:custGeom>";
        CustomGeometryRead read = Read(Xml, limits: ResourceLimits.Server with { MaxGeometryGuides = 1 });
        Assert.IsTrue(read.LimitExceeded);

        // What the model holds is within the limit, so only the flag tells that it is a part.
        CustomGeometry geometry = read.Geometry;
        (EvaluatedGeometry g, string diagnostics) = Evaluate(geometry);

        Assert.HasCount(1, geometry.Guides);
        Assert.AreEqual("PS0907 (whole geometry) -> MaxGeometryGuides, MaxGeometryPathCommands, MaxGeometryPaths, MaxGeometryConnectionSites, MaxGeometryHandles", diagnostics);
        IsEmpty(g);
    }

    [TestMethod]
    public void TheLimitFlag_TakesPartInEquality_AndStaysThroughEdits()
    {
        CustomGeometry complete = Geometry([], [], Line(V(3), V(4)));
        CustomGeometry cut = complete with { ExceedsLimit = true };

        Assert.AreNotEqual(complete, cut);
        Assert.AreEqual(cut, complete with { ExceedsLimit = true });
        Assert.AreEqual(cut.GetHashCode(), (complete with { ExceedsLimit = true }).GetHashCode());
        IsEmpty(Evaluate(cut.WithoutPath(0)).Geometry);
        IsEmpty(Evaluate(cut.WithGuide("x", GuideFormula.Parse("val 1"))).Geometry);
    }

    // ------------------------------------------------------------------ purity

    [TestMethod]
    public void Evaluate_CustomGeometry_GivesTheSameResultFromManyThreads()
    {
        string xml = Freeform("12-block-arc-with-polar-handle").Definition.ToString();
        static EvaluatedSegment[] Run(CustomGeometry geometry, long width)
        {
            return [.. GeometryEvaluator.Evaluate(geometry, new Length(width), new Length(900_000)).Paths.SelectMany(static p => p.Segments)];
        }

        CustomGeometry first = ReadClean(xml);
        EvaluatedSegment[][] expected = [.. Enumerable.Range(1, 8).Select(i => Run(first, i * 100_000))];

        // A geometry that is not compiled yet, so the threads race to compile it.
        CustomGeometry fresh = ReadClean(xml);
        Parallel.For(0, 64, i => CollectionAssert.AreEqual(expected[i % 8], Run(fresh, ((i % 8) + 1) * 100_000)));
    }
}
