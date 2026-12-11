// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Golden values of the guides of preset shapes (T09.03.04, FR-SHP-080, FR-SHP-118, FR-SHP-119): the guides of <c>roundRect</c>,
/// <c>rightArrow</c>, <c>triangle</c>, <c>rtTriangle</c>, <c>star5</c> and <c>pie</c> at the sizes of TR-SHP-001 and several adjust
/// values, computed here from the formulas of ECMA-376 <c>presetShapeDefinitions.xml</c> written out by hand; the compiled tables
/// against the same formulas parsed as custom geometry; and every preset shape and text warp evaluated without diagnostics.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-080")]
[Requirement("FR-SHP-118")]
[Requirement("FR-SHP-119")]
public sealed class PresetGuideValueTests
{
    // The sizes of TR-SHP-001.
    private static readonly (double W, double H)[] s_sizes = [(914_400, 914_400), (2_743_200, 914_400), (914_400, 2_743_200), (0, 914_400)];

    private static Dictionary<string, double> Evaluate(PresetShape preset, double width, double height, params (string Name, long Value)[] adjust)
    {
        GeometryGuide[] declared = [.. adjust.Select(static a => new GeometryGuide(a.Name, new GuideFormula(GuideOperator.Value, GeometryValue.Of(a.Value))))];
        return Collect(GuideProgram.ForPreset(preset), width, height, declared);
    }

    private static Dictionary<string, double> Collect(GuideProgram program, double width, double height, IReadOnlyList<GeometryGuide>? declared = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using GuideValues values = GeometryEvaluator.EvaluateGuides(program, width, height, declared, new GeometryEvaluationContext(new DiagnosticsReporter(sink)));
        Assert.IsEmpty(sink.Diagnostics, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        Assert.IsFalse(values.LimitExceeded);
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        for (int i = 0; i < program.FormulaCount; i++)
        {
            result[program.GetName(i)] = values[BuiltInGuides.Count + i];
        }

        return result;
    }

    private static double Pin(double x, double y, double z)
    {
        return y < x ? x : (y > z ? z : y);
    }

    private static double Radians(double units)
    {
        return units * Math.PI / 10_800_000.0;
    }

    private static void AreClose(double expected, double actual, string name)
    {
        double tolerance = Math.Max(Math.Abs(expected) * 1e-12, 1e-6);
        Assert.IsTrue(
            Math.Abs(expected - actual) <= tolerance,
            string.Create(CultureInfo.InvariantCulture, $"{name}: expected {expected:R} but was {actual:R}."));
    }

    // ------------------------------------------------------------------ roundRect

    [TestMethod]
    [DataRow(null)]
    [DataRow(0L)]
    [DataRow(25_000L)]
    [DataRow(50_000L)]
    [DataRow(80_000L)]
    [DataRow(-1_000L)]
    public void RoundRect_GuidesMatchTheDefinition(long? adj)
    {
        foreach ((double w, double h) in s_sizes)
        {
            Dictionary<string, double> g = adj is long value ? Evaluate(PresetShape.RoundRectangle, w, h, ("adj", value)) : Evaluate(PresetShape.RoundRectangle, w, h);

            double ss = Math.Min(w, h);
            double a = Pin(0, adj ?? 16_667, 50_000);
            double x1 = ss * a / 100_000;
            double il = x1 * 29_289 / 100_000;
            Assert.AreEqual(adj ?? 16_667, g["adj"]);
            Assert.AreEqual(a, g["a"]);
            Assert.AreEqual(x1, g["x1"]);
            Assert.AreEqual(w - x1, g["x2"]);
            Assert.AreEqual(h - x1, g["y2"]);
            Assert.AreEqual(il, g["il"]);
            Assert.AreEqual(w - il, g["ir"]);
            Assert.AreEqual(h - il, g["ib"]);
        }
    }

    [TestMethod]
    public void RoundRect_KnownValueAtOneInch()
    {
        Dictionary<string, double> g = Evaluate(PresetShape.RoundRectangle, 914_400, 914_400);

        Assert.AreEqual(152_403.048, g["x1"], 1e-9);
        Assert.AreEqual(914_400 - 152_403.048, g["x2"], 1e-9);
    }

    // ------------------------------------------------------------------ rightArrow

    [TestMethod]
    [DataRow(50_000L, 50_000L)]
    [DataRow(0L, 0L)]
    [DataRow(100_000L, 100_000L)]
    [DataRow(150_000L, 400_000L)]
    [DataRow(-5L, 25_000L)]
    public void RightArrow_GuidesMatchTheDefinition(long adj1, long adj2)
    {
        foreach ((double w, double h) in s_sizes)
        {
            Dictionary<string, double> g = Evaluate(PresetShape.RightArrow, w, h, ("adj1", adj1), ("adj2", adj2));

            double ss = Math.Min(w, h);
            double maxAdj2 = ss == 0 ? 0 : 100_000 * w / ss;
            double a1 = Pin(0, adj1, 100_000);
            double a2 = Pin(0, adj2, maxAdj2);
            double dx1 = ss * a2 / 100_000;
            double x1 = w - dx1;
            double dy1 = h * a1 / 200_000;
            double y1 = (h / 2) - dy1;
            double dx2 = h == 0 ? 0 : y1 * dx1 / (h / 2);
            Assert.AreEqual(maxAdj2, g["maxAdj2"]);
            Assert.AreEqual(a1, g["a1"]);
            Assert.AreEqual(a2, g["a2"]);
            Assert.AreEqual(dx1, g["dx1"]);
            Assert.AreEqual(x1, g["x1"]);
            Assert.AreEqual(dy1, g["dy1"]);
            Assert.AreEqual(y1, g["y1"]);
            Assert.AreEqual((h / 2) + dy1, g["y2"]);
            Assert.AreEqual(dx2, g["dx2"]);
            Assert.AreEqual(x1 + dx2, g["x2"]);
        }
    }

    // ------------------------------------------------------------------ triangle and rtTriangle

    [TestMethod]
    [DataRow(50_000L)]
    [DataRow(0L)]
    [DataRow(100_000L)]
    [DataRow(250_000L)]
    public void Triangle_GuidesMatchTheDefinition(long adj)
    {
        foreach ((double w, double h) in s_sizes)
        {
            Dictionary<string, double> g = Evaluate(PresetShape.Triangle, w, h, ("adj", adj));

            double a = Pin(0, adj, 100_000);
            Assert.AreEqual(a, g["a"]);
            Assert.AreEqual(w * a / 200_000, g["x1"]);
            Assert.AreEqual(w * a / 100_000, g["x2"]);
            Assert.AreEqual((w * a / 200_000) + (w / 2), g["x3"]);
        }
    }

    [TestMethod]
    public void RightTriangle_GuidesMatchTheDefinition()
    {
        foreach ((double w, double h) in s_sizes)
        {
            Dictionary<string, double> g = Evaluate(PresetShape.RightTriangle, w, h);

            Assert.HasCount(3, g);
            Assert.AreEqual(h * 7 / 12, g["it"]);
            Assert.AreEqual(w * 7 / 12, g["ir"]);
            Assert.AreEqual(h * 11 / 12, g["ib"]);
        }
    }

    // ------------------------------------------------------------------ star5 (sin and cos)

    [TestMethod]
    [DataRow(19_098L)]
    [DataRow(0L)]
    [DataRow(50_000L)]
    [DataRow(35_000L)]
    public void Star5_GuidesMatchTheDefinition(long adj)
    {
        foreach ((double w, double h) in s_sizes)
        {
            Dictionary<string, double> g = Evaluate(PresetShape.Star5, w, h, ("adj", adj));

            double a = Pin(0, adj, 50_000);
            double swd2 = (w / 2) * 105_146 / 100_000;
            double shd2 = (h / 2) * 110_557 / 100_000;
            double svc = (h / 2) * 110_557 / 100_000;
            double dx1 = swd2 * Math.Cos(Radians(1_080_000));
            double dx2 = swd2 * Math.Cos(Radians(18_360_000));
            double dy1 = shd2 * Math.Sin(Radians(1_080_000));
            double dy2 = shd2 * Math.Sin(Radians(18_360_000));
            double iwd2 = swd2 * a / 50_000;
            double ihd2 = shd2 * a / 50_000;
            double sdx1 = iwd2 * Math.Cos(Radians(20_520_000));
            double sdy1 = ihd2 * Math.Sin(Radians(3_240_000));
            AreClose(swd2, g["swd2"], "swd2");
            AreClose(dx1, g["dx1"], "dx1");
            AreClose(dx2, g["dx2"], "dx2");
            AreClose(dy1, g["dy1"], "dy1");
            AreClose(dy2, g["dy2"], "dy2");
            AreClose((w / 2) + dx1, g["x4"], "x4");
            AreClose(svc - dy2, g["y2"], "y2");
            AreClose(sdx1, g["sdx1"], "sdx1");
            AreClose((w / 2) - sdx1, g["sx1"], "sx1");
            AreClose(svc - sdy1, g["sy1"], "sy1");
            AreClose(svc + ihd2, g["sy3"], "sy3");
            AreClose(svc - ihd2, g["yAdj"], "yAdj");
        }
    }

    // ------------------------------------------------------------------ pie (cat2, sat2 and ?:)

    [TestMethod]
    [DataRow(0L, 16_200_000L)]
    [DataRow(16_200_000L, 0L)]
    [DataRow(2_700_000L, 8_100_000L)]
    [DataRow(-100L, 30_000_000L)]
    public void Pie_GuidesMatchTheDefinition(long adj1, long adj2)
    {
        foreach ((double w, double h) in s_sizes)
        {
            Dictionary<string, double> g = Evaluate(PresetShape.Pie, w, h, ("adj1", adj1), ("adj2", adj2));

            double stAng = Pin(0, adj1, 21_599_999);
            double enAng = Pin(0, adj2, 21_599_999);
            double sw1 = enAng - stAng;
            double swAng = sw1 > 0 ? sw1 : sw1 + 21_600_000;
            double wt1 = (w / 2) * Math.Sin(Radians(stAng));
            double ht1 = (h / 2) * Math.Cos(Radians(stAng));
            double t1 = Math.Atan2(wt1, ht1);
            double dx1 = wt1 == 0 && ht1 == 0 ? w / 2 : (w / 2) * Math.Cos(t1);
            double dy1 = wt1 == 0 && ht1 == 0 ? 0 : (h / 2) * Math.Sin(t1);
            Assert.AreEqual(stAng, g["stAng"]);
            Assert.AreEqual(enAng, g["enAng"]);
            Assert.AreEqual(swAng, g["swAng"]);
            AreClose(wt1, g["wt1"], "wt1");
            AreClose(ht1, g["ht1"], "ht1");
            AreClose(dx1, g["dx1"], "dx1");
            AreClose(dy1, g["dy1"], "dy1");
            AreClose((w / 2) + dx1, g["x1"], "x1");
            AreClose((h / 2) + dy1, g["y1"], "y1");
            AreClose((w / 2) * Math.Cos(Radians(2_700_000)), g["idx"], "idx");
            AreClose((h / 2) - ((h / 2) * Math.Sin(Radians(2_700_000))), g["it"], "it");
        }
    }

    // ------------------------------------------------------------------ the tables against the parsed formulas

    [TestMethod]
    [DataRow(914_400.0, 914_400.0)]
    [DataRow(2_743_200.0, 914_400.0)]
    [DataRow(914_400.0, 2_743_200.0)]
    [DataRow(0.0, 914_400.0)]
    public void CompiledTables_EvaluateLikeTheSameFormulasParsedAsCustomGeometry(double width, double height)
    {
        // The gd entries of the attachment, copied as text.
        (PresetShape Preset, string[] Adjust, string[] Guides)[] cases =
        [
            (
                PresetShape.RoundRectangle,
                ["adj=val 16667"],
                ["a=pin 0 adj 50000", "x1=*/ ss a 100000", "x2=+- r 0 x1", "y2=+- b 0 x1", "il=*/ x1 29289 100000", "ir=+- r 0 il", "ib=+- b 0 il"]),
            (
                PresetShape.RightArrow,
                ["adj1=val 50000", "adj2=val 50000"],
                [
                    "maxAdj2=*/ 100000 w ss", "a1=pin 0 adj1 100000", "a2=pin 0 adj2 maxAdj2", "dx1=*/ ss a2 100000", "x1=+- r 0 dx1",
                    "dy1=*/ h a1 200000", "y1=+- vc 0 dy1", "y2=+- vc dy1 0", "dx2=*/ y1 dx1 hd2", "x2=+- x1 dx2 0",
                ]),
            (
                PresetShape.Pie,
                ["adj1=val 0", "adj2=val 16200000"],
                [
                    "stAng=pin 0 adj1 21599999", "enAng=pin 0 adj2 21599999", "sw1=+- enAng 0 stAng", "sw2=+- sw1 21600000 0",
                    "swAng=?: sw1 sw1 sw2", "wt1=sin wd2 stAng", "ht1=cos hd2 stAng", "dx1=cat2 wd2 ht1 wt1", "dy1=sat2 hd2 ht1 wt1",
                    "x1=+- hc dx1 0", "y1=+- vc dy1 0", "wt2=sin wd2 enAng", "ht2=cos hd2 enAng", "dx2=cat2 wd2 ht2 wt2",
                    "dy2=sat2 hd2 ht2 wt2", "x2=+- hc dx2 0", "y2=+- vc dy2 0", "idx=cos wd2 2700000", "idy=sin hd2 2700000",
                    "il=+- hc 0 idx", "ir=+- hc idx 0", "it=+- vc 0 idy", "ib=+- vc idy 0",
                ]),
        ];

        foreach ((PresetShape preset, string[] adjust, string[] guides) in cases)
        {
            var table = GuideProgram.ForPreset(preset);
            var parsed = GuideProgram.Compile([.. adjust.Select(Parse)], [.. guides.Select(Parse)]);
            Assert.AreEqual(parsed.AdjustCount, table.AdjustCount, preset.ToString());
            Assert.AreEqual(parsed.FormulaCount, table.FormulaCount, preset.ToString());

            Dictionary<string, double> expected = Collect(parsed, width, height);
            Dictionary<string, double> actual = Collect(table, width, height);
            CollectionAssert.AreEquivalent(expected.Keys.ToArray(), actual.Keys.ToArray());
            foreach ((string name, double value) in expected)
            {
                Assert.AreEqual(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(actual[name]), preset + "." + name);
            }
        }

        static GeometryGuide Parse(string text)
        {
            int equals = text.IndexOf('=', StringComparison.Ordinal);
            return new GeometryGuide(text[..equals], GuideFormula.Parse(text[(equals + 1)..]));
        }
    }

    // ------------------------------------------------------------------ every preset and warp

    [TestMethod]
    public void EveryPresetShape_EvaluatesWithoutDiagnosticsToFiniteValues()
    {
        for (int i = 0; i < PresetShapeTokens.Count; i++)
        {
            var preset = (PresetShape)i;
            var program = GuideProgram.ForPreset(preset);
            Assert.IsTrue(program.Issues.IsEmpty, preset.ToString());
            Assert.IsGreaterThan(0, program.BodyOffset, preset.ToString());
            foreach ((double w, double h) in s_sizes)
            {
                foreach ((string name, double value) in Collect(program, w, h))
                {
                    Assert.IsTrue(double.IsFinite(value), string.Create(CultureInfo.InvariantCulture, $"{preset}.{name} at {w}x{h} is {value}."));
                    Assert.AreNotEqual(long.MinValue, BitConverter.DoubleToInt64Bits(value), $"{preset}.{name} is a negative zero.");
                }
            }
        }
    }

    [TestMethod]
    public void EveryTextWarp_EvaluatesWithoutDiagnosticsToFiniteValues()
    {
        for (int i = 0; i < PresetTextWarpTokens.Count; i++)
        {
            var warp = (PresetTextWarp)i;
            var program = GuideProgram.ForTextWarp(warp);
            foreach ((double w, double h) in s_sizes)
            {
                foreach ((string name, double value) in Collect(program, w, h))
                {
                    Assert.IsTrue(double.IsFinite(value), string.Create(CultureInfo.InvariantCulture, $"{warp}.{name} at {w}x{h} is {value}."));
                }
            }
        }
    }

    [TestMethod]
    public void PresetPrograms_HaveTheAdjustValuesOfTheDefinition()
    {
        var arrow = GuideProgram.ForPreset(PresetShape.RightArrow);
        Assert.AreEqual(2, arrow.AdjustCount);
        Assert.AreEqual("adj1", arrow.GetName(0));
        Assert.AreEqual("adj2", arrow.GetName(1));
        Assert.AreEqual(10, arrow.GuideCount);
        Assert.IsTrue(arrow.TryGetSlot("x2", out int slot));
        Assert.AreEqual(arrow.GuideSlot(9), slot);

        var rect = GuideProgram.ForPreset(PresetShape.Rectangle);
        Assert.AreEqual(0, rect.FormulaCount);
    }
}
