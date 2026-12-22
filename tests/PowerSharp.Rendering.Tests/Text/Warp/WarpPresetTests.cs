// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text.Warp;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Shapes.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Text.Warp;

/// <summary>
/// The expected values come from the XML attachment itself, read here and evaluated by <see cref="ReferenceGeometry"/>, not from the
/// compiled tables.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-280")]
public sealed class WarpPresetTests
{
    private const float Width = 216;
    private const float Height = 72;

    private static IReadOnlyList<Path> Evaluate(string token, params (string Name, string Formula)[] adjustments)
    {
        var sink = new CollectingDiagnosticsSink();
        bool known = WarpPresets.TryEvaluate(
            token,
            [.. adjustments.Select(static a => KeyValuePair.Create(a.Name, a.Formula))],
            new SizeF(Width, Height),
            out IReadOnlyList<Path> paths,
            new DiagnosticsReporter(sink));
        Assert.IsTrue(known, token);
        Assert.AreEqual(0, sink.Count, token);
        return paths;
    }

    [TestMethod]
    public void EveryPreset_HasThePathsAndPointsOfTheDefinition()
    {
        XElement root = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/presetTextWarpDefinitions.xml")).Root!;
        string[] tokens = [.. root.Elements().Select(static e => e.Name.LocalName).Distinct()];

        // ST_TextShapeType has 41 values; textNoShape has no definition.
        Assert.HasCount(40, tokens);
        foreach (string token in tokens)
        {
            XElement definition = root.Elements().First(e => e.Name.LocalName == token);
            int pathCount = definition.Elements().Single(static e => e.Name.LocalName == "pathLst").Elements().Count();

            IReadOnlyList<Path> paths = Evaluate(token);

            Assert.HasCount(pathCount, paths, token);
            ReferenceGeometry.Evaluation reference = ReferenceGeometry.Find(ReferenceGeometry.Warps, token)!.Evaluate(Width * 12_700.0, Height * 12_700.0);
            for (int i = 0; i < pathCount; i++)
            {
                CheckPoints(reference.Paths[i], paths[i], token + " path " + i);
            }
        }
    }

    // Every point of the commands before the first arc appears in order; arcs become cubics of which only the reference's count is unknown.
    private static void CheckPoints(ReferenceGeometry.ReferencePath expected, Path actual, string what)
    {
        Vector2[] points = actual.Points.ToArray();
        Assert.IsGreaterThan(1, points.Length, what);
        int at = 0;
        foreach ((string kind, double[] coordinates) in expected.Commands)
        {
            if (kind == "arc")
            {
                break;
            }

            for (int i = 0; i + 1 < coordinates.Length; i += 2)
            {
                Assert.AreEqual(coordinates[i] / 12_700, points[at].X, 0.001, what + " x of point " + at);
                Assert.AreEqual(coordinates[i + 1] / 12_700, points[at].Y, 0.001, what + " y of point " + at);
                at++;
            }
        }

        Assert.IsGreaterThan(0, at, what + ": every path starts with a point");
    }

    [TestMethod]
    public void Plain_FollowsTheAdjustment()
    {
        // adj 70000 of w = 216: the upper edge ends at 2 * (0.5 - 0.2) * w = 129.6, the lower edge starts at w - 129.6.
        IReadOnlyList<Path> paths = Evaluate("textPlain", ("adj", "val 70000"));

        Assert.AreEqual(129.6, paths[0].Points[1].X, 0.001);
        Assert.AreEqual(86.4, paths[1].Points[0].X, 0.001);
        Assert.AreEqual(Height, paths[1].Points[0].Y, 0.001);
    }

    [TestMethod]
    public void ArchUp_IsAHalfEllipseOverTheRectangle()
    {
        // The default adj is 180 degrees: from the left middle over the top to the right middle.
        Path path = Assert.ContainsSingle(Evaluate("textArchUp"));

        Assert.AreEqual(0, path.Points[0].X, 0.001);
        Assert.AreEqual(36, path.Points[0].Y, 0.001);
        Assert.AreEqual(216, path.Points[^1].X, 0.001);
        Assert.AreEqual(36, path.Points[^1].Y, 0.001);
        Assert.AreEqual(0, path.Bounds.Y, 0.01);
    }

    [TestMethod]
    public void NoShapeIsEmpty_AndUnknownTokensAreRefused()
    {
        Assert.IsEmpty(Evaluate("textNoShape"));
        Assert.IsFalse(WarpPresets.TryEvaluate("textBogus", [], new SizeF(10, 10), out IReadOnlyList<Path> paths));
        Assert.IsEmpty(paths);
        Assert.AreEqual(41, PresetTextWarpTokens.Count);
    }

    [TestMethod]
    public void Evaluate_IsDeterministic_AndRejectsABadRectangle()
    {
        CollectionAssert.AreEqual(Evaluate("textWave4").ToArray(), Evaluate("textWave4").ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WarpPresets.TryEvaluate("textPlain", [], new SizeF(float.NaN, 1), out _));
    }
}
