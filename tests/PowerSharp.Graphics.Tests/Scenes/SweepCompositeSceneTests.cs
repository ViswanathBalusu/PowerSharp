// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Layers.Reference;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Scenes;

// The sweep-gradient and composite-operator conformance scenes (T03.14.06, TR-DLS-008, RR-DLS-003). Every scene is loaded and its own
// paints and layers are checked against values that this file computes on its own from the OpenType and W3C definitions (it does not call
// the formulas of the code under test), so a scene that does not cover what the manifest claims, or a reference evaluator that disagrees with
// the definitions on the colors the scenes use, fails here.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-008")]
[Requirement("RR-DLS-003")]
public sealed class SweepCompositeSceneTests
{
    private const double TwoPi = 2.0 * Math.PI;

    // The text form rounds every number to a multiple of 1/4096, so an angle of a scene is within that of the angle the file names.
    private const double AngleStep = 1.0 / 4096.0;

    private const string CatalogPath = "docs/testing/conformance-scenes.md";

    private static readonly string[] s_sweepScenes =
    [
        "paint-sweep-extend-modes", "paint-sweep-full-range", "paint-sweep-partial-range", "paint-sweep-equal-angles", "paint-sweep-transform",
        "paint-sweep-center-position",
    ];

    // The commands of one panel of an operator scene: an isolated group with the backdrop, and inside it the layer with the operator.
    private static readonly Opcode[] s_panelOpcodes = [Opcode.PushLayer, Opcode.FillPath, Opcode.PushLayer, Opcode.FillPath, Opcode.PopLayer, Opcode.PopLayer];

    // ------------------------------------------------------------------ the library lists the scenes
    [TestMethod]
    public void Manifest_ListsTheSweepScenesAndOneSceneForEveryCompositeOperator()
    {
        var names = new HashSet<string>(ConformanceScenes.All.Select(info => info.Name), StringComparer.Ordinal);

        foreach (string name in s_sweepScenes)
        {
            Assert.Contains(name, names, $"The sweep scene \"{name}\" is not in the manifest.");
            Assert.AreEqual("paint", ConformanceScenes.Find(name).Category);
        }

        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            string name = OperatorSceneName(op);
            Assert.Contains(name, names, $"The scene \"{name}\" of the operator {op} is not in the manifest.");
            Assert.AreEqual("composite", ConformanceScenes.Find(name).Category);
        }
    }

    [TestMethod]
    public void Catalog_MentionsEveryNewScene()
    {
        string catalog = File.ReadAllText(System.IO.Path.Combine(ConformanceScenes.SceneDirectory, "..", "..", CatalogPath));

        foreach (string name in s_sweepScenes.Concat(Enum.GetValues<CompositeOperator>().Select(OperatorSceneName)))
        {
            StringAssert.Contains(catalog, "`" + name + "`", $"{CatalogPath} does not list \"{name}\".");
        }
    }

    // ------------------------------------------------------------------ sweep gradients: what the scenes cover
    [TestMethod]
    public void ExtendModes_UsesPadRepeatAndReflectOnTheSameRange()
    {
        List<SweepGradientPaint> paints = SweepPaints("paint-sweep-extend-modes");

        CollectionAssert.AreEqual(new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect }, paints.Select(p => p.Extend).ToArray());
        Assert.AreEqual(1, paints.Select(p => (p.StartAngle, p.EndAngle)).Distinct().Count(), "The three squares differ only in the extend mode.");
        Assert.IsTrue(paints[0].EndAngle - paints[0].StartAngle < TwoPi, "A range of less than a turn leaves wedges for the extend mode.");
    }

    [TestMethod]
    public void FullRange_RunsAFullTurnWithAContinuousSeamADiscontinuousSeamAndHardQuadrants()
    {
        List<SweepGradientPaint> paints = SweepPaints("paint-sweep-full-range");

        Assert.HasCount(3, paints);
        foreach (SweepGradientPaint paint in paints)
        {
            Assert.AreEqual(0f, paint.StartAngle);
            Assert.AreEqual(TwoPi, paint.EndAngle, AngleStep);
        }

        Assert.AreEqual(paints[0].Stops[0].Color, paints[0].Stops[paints[0].Stops.Count - 1].Color, "The first ramp is continuous at the seam.");
        Assert.AreNotEqual(paints[1].Stops[0].Color, paints[1].Stops[paints[1].Stops.Count - 1].Color, "The second ramp has a sharp seam.");
        Assert.AreEqual(8, paints[2].Stops.Count, "Four hard-edged quadrants have two stops each.");
    }

    [TestMethod]
    public void PartialRange_CoversAForwardRangeAReversedRangeANegativeStartNarrowRangesAndAWideRange()
    {
        List<SweepGradientPaint> paints = SweepPaints("paint-sweep-partial-range");

        Assert.HasCount(6, paints);
        Assert.AreEqual(Math.PI / 4, paints[0].StartAngle, AngleStep);
        Assert.AreEqual(3 * Math.PI / 4, paints[0].EndAngle, AngleStep);
        Assert.IsTrue(paints[1].StartAngle > paints[1].EndAngle, "The second range is reversed.");
        Assert.IsTrue(paints[2].StartAngle < 0f && paints[2].EndAngle > 0f, "The third range begins below the positive x axis.");
        Assert.AreEqual(ExtendMode.Repeat, paints[3].Extend);
        Assert.AreEqual(ExtendMode.Reflect, paints[4].Extend);
        Assert.AreEqual(Math.PI / 6, paints[3].EndAngle - paints[3].StartAngle, AngleStep);
        Assert.IsTrue(paints[5].EndAngle - paints[5].StartAngle > TwoPi, "The last range is wider than a turn.");
    }

    [TestMethod]
    public void EqualAngles_UsesEveryExtendModeWithAZeroRange()
    {
        List<SweepGradientPaint> paints = SweepPaints("paint-sweep-equal-angles");

        CollectionAssert.AreEqual(new[] { ExtendMode.Pad, ExtendMode.Repeat, ExtendMode.Reflect }, paints.Select(p => p.Extend).ToArray());
        foreach (SweepGradientPaint paint in paints)
        {
            Assert.AreEqual(paint.StartAngle, paint.EndAngle);
        }
    }

    [TestMethod]
    public void Transform_AppliesARotationANonUniformScaleAndASkewNextToTheIdentity()
    {
        List<SweepGradientPaint> paints = SweepPaints("paint-sweep-transform");

        Assert.HasCount(4, paints);
        Assert.IsTrue(paints[0].Transform.M11 == 1f && paints[0].Transform.M12 == 0f && paints[0].Transform.M21 == 0f && paints[0].Transform.M22 == 1f, "The first square is the untransformed baseline.");
        Assert.IsTrue(paints[1].Transform.M12 != 0f && paints[1].Transform.M21 != 0f, "The second transform rotates.");
        Assert.AreNotEqual(Math.Abs(paints[2].Transform.M11), Math.Abs(paints[2].Transform.M22), "The third transform scales unequally.");
        Assert.AreNotEqual(0f, paints[3].Transform.M21, "The fourth transform skews.");
        Assert.AreEqual(1, paints.Select(p => (p.StartAngle, p.EndAngle, p.Extend)).Distinct().Count(), "Only the transform differs between the squares.");
    }

    [TestMethod]
    public void CenterPosition_PutsTheCenterOnACornerOutsideTheShapeAndInAHole()
    {
        ConformanceScene scene = ConformanceScenes.Load("paint-sweep-center-position");
        var fills = new List<(SweepGradientPaint Paint, RectangleF Bounds, FillRule Rule)>();
        foreach (Command command in scene.List.Commands)
        {
            if (command.Opcode == Opcode.FillPath)
            {
                FillPathView fill = command.AsFillPath();
                fills.Add(((SweepGradientPaint)scene.List.Resources[fill.Paint], scene.List.Resources[fill.Path].Bounds, fill.FillRule));
            }
        }

        Assert.HasCount(3, fills);
        var corner = new PointF(fills[0].Bounds.Left, fills[0].Bounds.Top);
        Assert.AreEqual(corner, fills[0].Paint.Center, "The first center is the corner of its square.");
        Assert.IsFalse(fills[1].Bounds.Contains(fills[1].Paint.Center), "The second center is outside its shape.");
        Assert.IsTrue(fills[2].Bounds.Contains(fills[2].Paint.Center), "The third center is inside the bounds of its ring.");
        Assert.AreEqual(FillRule.EvenOdd, fills[2].Rule, "The hole of the ring is what leaves the center unpainted.");
    }

    // ------------------------------------------------------------------ sweep gradients: colors against the OpenType definition
    [TestMethod]
    [DataRow("paint-sweep-extend-modes")]
    [DataRow("paint-sweep-full-range")]
    [DataRow("paint-sweep-partial-range")]
    [DataRow("paint-sweep-equal-angles")]
    [DataRow("paint-sweep-transform")]
    [DataRow("paint-sweep-center-position")]
    public void SweepScene_EveryPaint_MatchesTheOpenTypeDefinitionAwayFromItsDiscontinuities(string sceneName)
    {
        ConformanceScene scene = ConformanceScenes.Load(sceneName);
        int paintsChecked = 0;
        foreach (Command command in scene.List.Commands)
        {
            if (command.Opcode != Opcode.FillPath)
            {
                continue;
            }

            FillPathView fill = command.AsFillPath();
            if (scene.List.Resources[fill.Paint] is not SweepGradientPaint paint)
            {
                continue;
            }

            RectangleF bounds = scene.List.Resources[fill.Path].Bounds;
            int compared = 0;
            for (int row = 0; row <= 16; row++)
            {
                for (int column = 0; column <= 16; column++)
                {
                    // The offset of 0.37 of a sample step keeps most samples off the axes and diagonals that the seams and hard stops of the scenes sit on.
                    var point = new PointF(
                        bounds.X + (bounds.Width * ((column + 0.37f) / 17f)),
                        bounds.Y + (bounds.Height * ((row + 0.37f) / 17f)));
                    if (!TryExpectedSweepColor(paint, point.X, point.Y, out double[]? expected))
                    {
                        continue;
                    }

                    ColorF actual = PaintEvaluator.Evaluate(paint, point);
                    string where = $"{sceneName} paint {paintsChecked} at ({point.X}, {point.Y})";
                    Assert.AreEqual(expected[0], actual.R, 2e-4, where + " red");
                    Assert.AreEqual(expected[1], actual.G, 2e-4, where + " green");
                    Assert.AreEqual(expected[2], actual.B, 2e-4, where + " blue");
                    Assert.AreEqual(expected[3], actual.A, 2e-4, where + " alpha");
                    compared++;
                }
            }

            Assert.IsGreaterThan(100, compared, $"Too few samples of {sceneName} paint {paintsChecked} are away from a discontinuity.");
            paintsChecked++;
        }

        Assert.IsGreaterThan(0, paintsChecked, $"{sceneName} has no sweep gradient.");
    }

    // ------------------------------------------------------------------ composite operators: what the scenes cover
    [TestMethod]
    public void OperatorScenes_HoldTwoIsolatedPanelsOverAGradientBackdropWithTheirOperator()
    {
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            ConformanceScene scene = ConformanceScenes.Load(OperatorSceneName(op));
            DisplayList list = scene.List;
            Assert.AreEqual(2 * s_panelOpcodes.Length, list.CommandCount, scene.Info.Name);
            float[] opacities = [1f, 0.625f];
            for (int panel = 0; panel < 2; panel++)
            {
                int first = panel * s_panelOpcodes.Length;
                for (int i = 0; i < s_panelOpcodes.Length; i++)
                {
                    Assert.AreEqual(s_panelOpcodes[i], list.Commands[first + i].Opcode, $"{scene.Info.Name} command {first + i}");
                }

                LayerParams group = list.Commands[first].AsPushLayer(list.Payloads).Parameters;
                Assert.IsTrue(group.Isolated, scene.Info.Name + " group");
                Assert.AreEqual(CompositeOperator.SourceOver, group.Composite, scene.Info.Name + " group");
                Assert.AreEqual(1f, group.Opacity, scene.Info.Name + " group");

                LayerParams layer = list.Commands[first + 2].AsPushLayer(list.Payloads).Parameters;
                Assert.AreEqual(op, layer.Composite, scene.Info.Name + " layer");
                Assert.AreEqual(opacities[panel], layer.Opacity, scene.Info.Name + " layer");
                Assert.AreEqual(BlendMode.Normal, layer.Blend, scene.Info.Name + " layer");

                Assert.IsInstanceOfType<LinearGradientPaint>(list.Resources[list.Commands[first + 1].AsFillPath().Paint], scene.Info.Name + " backdrop");
                Assert.IsInstanceOfType<LinearGradientPaint>(list.Resources[list.Commands[first + 3].AsFillPath().Paint], scene.Info.Name + " source");
            }
        }
    }

    // ------------------------------------------------------------------ composite operators: results against the W3C definitions
    [TestMethod]
    public void OperatorScene_EverySampleOfTheScene_CompositesAsThePorterDuffDefinitionSays()
    {
        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            ConformanceScene scene = ConformanceScenes.Load(OperatorSceneName(op));
            DisplayList list = scene.List;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int panel = 0; panel < 2; panel++)
            {
                int first = panel * s_panelOpcodes.Length;
                FillPathView backdropFill = list.Commands[first + 1].AsFillPath();
                FillPathView sourceFill = list.Commands[first + 3].AsFillPath();
                var backdropPaint = (LinearGradientPaint)list.Resources[backdropFill.Paint];
                var sourcePaint = (LinearGradientPaint)list.Resources[sourceFill.Paint];
                RectangleF backdropRect = list.Resources[backdropFill.Path].Bounds;
                RectangleF sourceRect = list.Resources[sourceFill.Path].Bounds;
                double opacity = list.Commands[first + 2].AsPushLayer(list.Payloads).Parameters.Opacity;

                for (float y = sourceRect.Top + 1.5f; y < sourceRect.Bottom; y += 3f)
                {
                    for (float x = sourceRect.Left + 1.5f; x < sourceRect.Right; x += 3f)
                    {
                        var point = new PointF(x, y);
                        PremultipliedColorD backdrop = backdropRect.Contains(point)
                            ? Premultiply(PaintEvaluator.Evaluate(backdropPaint, point), 1.0)
                            : default;
                        PremultipliedColorD source = Premultiply(PaintEvaluator.Evaluate(sourcePaint, point), opacity);

                        PremultipliedColorD actual = Compositor.Composite(source, backdrop, BlendMode.Normal, op);
                        PremultipliedColorD actualWithOpacity = Compositor.Composite(Premultiply(PaintEvaluator.Evaluate(sourcePaint, point), 1.0), backdrop, opacity, BlendMode.Normal, op);
                        double[] expected = PorterDuff(op, source, backdrop);

                        string where = $"{scene.Info.Name} panel {panel} at ({x}, {y})";
                        Assert.AreEqual(expected[0], actual.R, 1e-9, where + " red");
                        Assert.AreEqual(expected[1], actual.G, 1e-9, where + " green");
                        Assert.AreEqual(expected[2], actual.B, 1e-9, where + " blue");
                        Assert.AreEqual(expected[3], actual.A, 1e-9, where + " alpha");
                        Assert.AreEqual(actual.A, actualWithOpacity.A, 1e-9, where + " alpha with the opacity applied by the compositor");

                        _ = seen.Add((source.A > 0.0 ? "source" : "no source") + "/" + (backdrop.A > 0.0 ? "backdrop" : "no backdrop"));
                    }
                }
            }

            Assert.HasCount(4, seen, $"{scene.Info.Name} must have samples where only the source, only the backdrop, both and neither are present: {string.Join(", ", seen)}.");
        }
    }

    // ------------------------------------------------------------------ helpers
    private static string OperatorSceneName(CompositeOperator op)
    {
        // SourceOver -> composite-operator-source-over
        string name = op.ToString();
        System.Text.StringBuilder kebab = new("composite-operator-");
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
            {
                _ = kebab.Append('-');
            }

            _ = kebab.Append(char.ToLowerInvariant(name[i]));
        }

        return kebab.ToString();
    }

    private static List<SweepGradientPaint> SweepPaints(string sceneName)
    {
        DisplayList list = ConformanceScenes.Load(sceneName).List;
        var paints = new List<SweepGradientPaint>();
        foreach (Command command in list.Commands)
        {
            if (command.Opcode == Opcode.FillPath && list.Resources[command.AsFillPath().Paint] is SweepGradientPaint paint)
            {
                paints.Add(paint);
            }
        }

        return paints;
    }

    private static PremultipliedColorD Premultiply(ColorF straight, double opacity)
    {
        double alpha = straight.A * opacity;
        return new PremultipliedColorD(straight.R * alpha, straight.G * alpha, straight.B * alpha, alpha);
    }

    // The Porter-Duff operators of W3C Compositing and Blending Level 1 section 9, each written out as its own formula on the premultiplied
    // components cs, cb with alphas as and ab (the alpha is the fourth component and follows the same formula).
    private static double[] PorterDuff(CompositeOperator op, PremultipliedColorD s, PremultipliedColorD b)
    {
        double[] cs = [s.R, s.G, s.B, s.A];
        double[] cb = [b.R, b.G, b.B, b.A];
        double alphaS = s.A;
        double alphaB = b.A;
        double[] result = new double[4];
        for (int i = 0; i < 4; i++)
        {
            result[i] = op switch
            {
                CompositeOperator.Clear => 0.0,
                CompositeOperator.Copy => cs[i],
                CompositeOperator.Destination => cb[i],
                CompositeOperator.SourceOver => cs[i] + (cb[i] * (1.0 - alphaS)),
                CompositeOperator.DestinationOver => cb[i] + (cs[i] * (1.0 - alphaB)),
                CompositeOperator.SourceIn => cs[i] * alphaB,
                CompositeOperator.DestinationIn => cb[i] * alphaS,
                CompositeOperator.SourceOut => cs[i] * (1.0 - alphaB),
                CompositeOperator.DestinationOut => cb[i] * (1.0 - alphaS),
                CompositeOperator.SourceAtop => (cs[i] * alphaB) + (cb[i] * (1.0 - alphaS)),
                CompositeOperator.DestinationAtop => (cb[i] * alphaS) + (cs[i] * (1.0 - alphaB)),
                CompositeOperator.Xor => (cs[i] * (1.0 - alphaB)) + (cb[i] * (1.0 - alphaS)),
                CompositeOperator.PlusLighter => Math.Min(1.0, cs[i] + cb[i]),
                _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
            };
        }

        return result;
    }

    // The color that PaintSweepGradient of OpenType 1.9.1 gives at a point, written from the definition: the angle of the point about the
    // center in [0, 2 pi), t = (angle - start) / (end - start), the extend mode on t, and the color line between the stops. A sample that is
    // too close to a discontinuity (the seam on the positive x axis, a stop offset, a whole t, the angle of an equal-angle gradient, the center)
    // is skipped, because a float of a different rounding may fall on either side of it.
    private static bool TryExpectedSweepColor(SweepGradientPaint paint, float x, float y, out double[] color)
    {
        color = [];

        // The point in paint space: the inverse of the 2 x 3 transform (row vectors).
        double m11 = paint.Transform.M11;
        double m12 = paint.Transform.M12;
        double m21 = paint.Transform.M21;
        double m22 = paint.Transform.M22;
        double determinant = (m11 * m22) - (m12 * m21);
        double tx = x - paint.Transform.M31;
        double ty = y - paint.Transform.M32;
        double px = ((tx * m22) - (ty * m21)) / determinant;
        double py = ((ty * m11) - (tx * m12)) / determinant;

        double dx = px - paint.Center.X;
        double dy = py - paint.Center.Y;
        if (Math.Sqrt((dx * dx) + (dy * dy)) < 0.5)
        {
            return false;
        }

        double theta = Math.Atan2(dy, dx);
        if (theta < 0.0)
        {
            theta += TwoPi;
        }

        if (theta < 0.02 || theta > TwoPi - 0.02)
        {
            return false;
        }

        double start = paint.StartAngle;
        double end = paint.EndAngle;
        if (start == end)
        {
            if (Math.Abs(theta - start) < 0.02)
            {
                return false;
            }

            if (paint.Extend != ExtendMode.Pad)
            {
                color = [0.0, 0.0, 0.0, 0.0];
                return true;
            }

            GradientStop edge = theta < start ? paint.Stops[0] : paint.Stops[paint.Stops.Count - 1];
            color = [edge.Color.R, edge.Color.G, edge.Color.B, edge.Color.A];
            return true;
        }

        double t = (theta - start) / (end - start);
        double mapped;
        switch (paint.Extend)
        {
            case ExtendMode.Pad:
                mapped = Math.Clamp(t, 0.0, 1.0);
                break;
            case ExtendMode.Repeat:
                if (Math.Abs(t - Math.Round(t)) < 0.01)
                {
                    return false;
                }

                mapped = t - Math.Floor(t);
                break;
            default:
                double folded = t - (2.0 * Math.Floor(t / 2.0));
                mapped = folded > 1.0 ? 2.0 - folded : folded;
                break;
        }

        // Near a stop offset (a hard stop or a color change), or at the very end of the ramp that pad leaves unchanged, a rounding may pick
        // the other side.
        for (int i = 0; i < paint.Stops.Count; i++)
        {
            if (Math.Abs(mapped - paint.Stops[i].Offset) < 0.01 && i != 0 && i != paint.Stops.Count - 1)
            {
                return false;
            }
        }

        // The stops of every sweep scene are opaque, so interpolating straight and premultiplied colors is the same.
        for (int i = 0; i < paint.Stops.Count; i++)
        {
            Assert.AreEqual(1f, paint.Stops[i].Color.A, "The sweep scenes use opaque stops.");
        }

        GradientStop before = paint.Stops[0];
        GradientStop after = paint.Stops[paint.Stops.Count - 1];
        for (int i = 0; i < paint.Stops.Count - 1; i++)
        {
            if (mapped >= paint.Stops[i].Offset && mapped < paint.Stops[i + 1].Offset)
            {
                before = paint.Stops[i];
                after = paint.Stops[i + 1];
                break;
            }
        }

        double span = after.Offset - before.Offset;
        double u = span > 0.0 ? Math.Clamp((mapped - before.Offset) / span, 0.0, 1.0) : 1.0;
        if (mapped >= paint.Stops[paint.Stops.Count - 1].Offset)
        {
            before = after = paint.Stops[paint.Stops.Count - 1];
            u = 0.0;
        }

        color =
        [
            before.Color.R + (u * (after.Color.R - before.Color.R)),
            before.Color.G + (u * (after.Color.G - before.Color.G)),
            before.Color.B + (u * (after.Color.B - before.Color.B)),
            1.0,
        ];
        return true;
    }
}
