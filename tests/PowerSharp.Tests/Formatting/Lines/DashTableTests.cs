// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Lines;

/// <summary>
/// Tests of the dash model of T10.02.02: the 11 preset dash arrays against their ECMA-376 bit-pattern descriptions
/// (<c>ST_PresetLineDashVal</c>, FR-FMT-093), the custom dash with its positive ratios (FR-FMT-094) and the dash member of
/// <see cref="LineProperties"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-093")]
[Requirement("FR-FMT-094")]
public sealed class DashTableTests
{
    // The ECMA-376 descriptions of the presets (ST_PresetLineDashVal): a 1 is a segment of one line width that is drawn and a 0 is a
    // segment of one line width that is blank. The pattern repeats.
    private static readonly (PresetLineDash Preset, string Bits)[] s_ecma =
    [
        (PresetLineDash.Solid, "1"),
        (PresetLineDash.Dot, "1000"),
        (PresetLineDash.Dash, "1111000"),
        (PresetLineDash.LargeDash, "11111111000"),
        (PresetLineDash.DashDot, "11110001000"),
        (PresetLineDash.LargeDashDot, "111111110001000"),
        (PresetLineDash.LargeDashDotDot, "1111111100010001000"),
        (PresetLineDash.SystemDash, "1110"),
        (PresetLineDash.SystemDot, "10"),
        (PresetLineDash.SystemDashDot, "111010"),
        (PresetLineDash.SystemDashDotDot, "11101010"),
    ];

    // The arrays of the table of spec 10 section 6.10, written out so that the run-length derivation below is not the only check.
    private static readonly int[][] s_tableArrays =
    [
        [],
        [1, 3],
        [4, 3],
        [8, 3],
        [4, 3, 1, 3],
        [8, 3, 1, 3],
        [8, 3, 1, 3, 1, 3],
        [3, 1],
        [1, 1],
        [3, 1, 1, 1],
        [3, 1, 1, 1, 1, 1],
    ];

    private static readonly string[] s_presetNames =
    [
        "Solid", "Dot", "Dash", "LargeDash", "DashDot", "LargeDashDot", "LargeDashDotDot",
        "SystemDash", "SystemDot", "SystemDashDot", "SystemDashDotDot", "Unknown",
    ];

    // Run lengths of the repeating bit pattern: drawn run, blank run, drawn run, ... A pattern of 1s only is a solid line.
    private static int[] RunLengths(string bits)
    {
        if (bits.IndexOf('0', StringComparison.Ordinal) < 0)
        {
            return [];
        }

        var runs = new List<int>();
        int count = 1;
        for (int i = 1; i < bits.Length; i++)
        {
            if (bits[i] == bits[i - 1])
            {
                count++;
            }
            else
            {
                runs.Add(count);
                count = 1;
            }
        }

        runs.Add(count);
        return [.. runs];
    }

    // ---- The preset enumeration ----

    [TestMethod]
    public void PresetEnumeration_HasThe11SchemaValuesAndUnknownInOrder()
    {
        Assert.AreEqual(12, Enum.GetValues<PresetLineDash>().Length);
        for (int i = 0; i < s_presetNames.Length; i++)
        {
            Assert.AreEqual(s_presetNames[i], ((PresetLineDash)i).ToString());
        }
    }

    // ---- The table ----

    [TestMethod]
    public void Table_HoldsThe11Presets()
    {
        Assert.AreEqual(11, PresetDashTable.Count);
        Assert.AreEqual(11, s_ecma.Length);
    }

    [TestMethod]
    public void EveryPresetArray_IsTheRunLengthsOfItsEcmaBitPattern()
    {
        foreach ((PresetLineDash preset, string bits) in s_ecma)
        {
            CollectionAssert.AreEqual(RunLengths(bits), PresetDashTable.GetDashArray(preset).ToArray(), preset.ToString());
        }
    }

    [TestMethod]
    public void EveryPresetArray_EqualsTheTableOfSpec10Section610()
    {
        for (int i = 0; i < s_tableArrays.Length; i++)
        {
            var preset = (PresetLineDash)i;
            CollectionAssert.AreEqual(s_tableArrays[i], PresetDashTable.GetDashArray(preset).ToArray(), preset.ToString());
        }
    }

    [TestMethod]
    public void EveryPresetDescription_IsTheEcmaBitPattern()
    {
        foreach ((PresetLineDash preset, string bits) in s_ecma)
        {
            Assert.AreEqual(bits, PresetDashTable.GetDescription(preset), preset.ToString());
        }
    }

    [TestMethod]
    public void EveryPresetArray_HasTheLengthOfItsPattern()
    {
        foreach ((PresetLineDash preset, string bits) in s_ecma)
        {
            int sum = 0;
            foreach (int run in PresetDashTable.GetDashArray(preset))
            {
                sum += run;
            }

            // A solid preset has no array; its pattern is one drawn segment.
            Assert.AreEqual(preset == PresetLineDash.Solid ? 0 : bits.Length, sum, preset.ToString());
        }
    }

    [TestMethod]
    public void NonSolidPresetArrays_HaveAnEvenCountStartWithADrawnRunAndAreAllPositive()
    {
        foreach ((PresetLineDash preset, _) in s_ecma)
        {
            int[] array = PresetDashTable.GetDashArray(preset).ToArray();
            Assert.AreEqual(0, array.Length % 2, preset.ToString());
            Assert.IsTrue(Array.TrueForAll(array, static run => run > 0), preset.ToString());
        }
    }

    [TestMethod]
    public void OnlySolidAndUnknown_AreSolid()
    {
        foreach (PresetLineDash preset in Enum.GetValues<PresetLineDash>())
        {
            bool expected = preset is PresetLineDash.Solid or PresetLineDash.Unknown;
            Assert.AreEqual(expected, PresetDashTable.IsSolid(preset), preset.ToString());
        }
    }

    [TestMethod]
    public void Unknown_ResolvesLikeSolid()
    {
        Assert.AreEqual(0, PresetDashTable.GetDashArray(PresetLineDash.Unknown).Length);
        Assert.AreEqual("1", PresetDashTable.GetDescription(PresetLineDash.Unknown));
    }

    [TestMethod]
    public void UndefinedPreset_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetDashTable.GetDashArray((PresetLineDash)12));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetDashTable.GetDashArray((PresetLineDash)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetDashTable.GetDescription((PresetLineDash)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetDashTable.IsSolid((PresetLineDash)12));
    }

    [TestMethod]
    public void GetDashArray_CanNotChangeTheTable()
    {
        // The returned span is read-only; two reads see the same values.
        CollectionAssert.AreEqual(
            PresetDashTable.GetDashArray(PresetLineDash.DashDot).ToArray(),
            PresetDashTable.GetDashArray(PresetLineDash.DashDot).ToArray());
    }

    // ---- PresetDash ----

    [TestMethod]
    public void PresetDash_KeepsItsValueAndHasValueEquality()
    {
        var dash = new PresetDash(PresetLineDash.SystemDot);

        Assert.AreEqual(PresetLineDash.SystemDot, dash.Value);
        Assert.AreEqual(new PresetDash(PresetLineDash.SystemDot), dash);
        Assert.AreEqual(new PresetDash(PresetLineDash.SystemDot).GetHashCode(), dash.GetHashCode());
        Assert.AreNotEqual(new PresetDash(PresetLineDash.Dot), dash);
        Assert.AreEqual(PresetLineDash.Dot, (dash with { Value = PresetLineDash.Dot }).Value);

        dash.Deconstruct(out PresetLineDash value);
        Assert.AreEqual(PresetLineDash.SystemDot, value);
    }

    [TestMethod]
    public void PresetDash_AcceptsUnknown()
    {
        Assert.AreEqual(PresetLineDash.Unknown, new PresetDash(PresetLineDash.Unknown).Value);
    }

    [TestMethod]
    public void PresetDash_RejectsAnUndefinedValue()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PresetDash((PresetLineDash)12));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PresetDash(PresetLineDash.Solid) with { Value = (PresetLineDash)(-3) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LineDash.Preset((PresetLineDash)40));
    }

    [TestMethod]
    public void LineDash_FactoriesCreateTheTwoKinds()
    {
        Assert.AreEqual(new PresetDash(PresetLineDash.Solid), LineDash.Solid);
        Assert.AreEqual(new PresetDash(PresetLineDash.LargeDash), LineDash.Preset(PresetLineDash.LargeDash));
        Assert.AreEqual(
            new CustomDash([new DashStop(new Ratio(100_000), new Ratio(300_000))]),
            LineDash.Custom([new DashStop(new Ratio(100_000), new Ratio(300_000))]));
        Assert.AreNotEqual<LineDash>(LineDash.Solid, LineDash.Custom([new DashStop(new Ratio(100_000), new Ratio(100_000))]));
    }

    // ---- CustomDash (FR-FMT-094) ----

    [TestMethod]
    public void CustomDash_KeepsTheStopsInOrder()
    {
        var first = new DashStop(new Ratio(400_000), new Ratio(300_000));
        var second = new DashStop(new Ratio(100_000), new Ratio(50_000));

        var dash = new CustomDash([first, second]);

        Assert.AreEqual(2, dash.Stops.Count);
        Assert.AreEqual(first, dash.Stops[0]);
        Assert.AreEqual(second, dash.Stops[1]);
        Assert.AreEqual(new Ratio(400_000), dash.Stops[0].Dash);
        Assert.AreEqual(new Ratio(300_000), dash.Stops[0].Space);
    }

    [TestMethod]
    public void CustomDash_AcceptsASingleStopAndTheSmallestPositiveRatios()
    {
        var dash = new CustomDash([new DashStop(new Ratio(1), new Ratio(1))]);

        Assert.AreEqual(1, dash.Stops.Count);
        Assert.AreEqual(1, dash.Stops[0].Dash.Units);
    }

    [TestMethod]
    public void CustomDash_KeepsMoreStopsThanTheRenderingLimit()
    {
        // MaxCustomDashStops (256) limits rendering only; the extra stops are preserved (spec 10 section 8).
        var stops = new DashStop[300];
        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = new DashStop(new Ratio(1_000 + i), new Ratio(2_000 + i));
        }

        var dash = new CustomDash(stops);

        Assert.AreEqual(300, dash.Stops.Count);
        Assert.AreEqual(new Ratio(1_299), dash.Stops[299].Dash);
    }

    [TestMethod]
    public void CustomDash_RejectsAnEmptyList()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new CustomDash([]));
        Assert.ThrowsExactly<ArgumentException>(() => new CustomDash(Array.Empty<DashStop>()));
        Assert.ThrowsExactly<ArgumentException>(() => LineDash.Custom([]));
        Assert.ThrowsExactly<ArgumentException>(() => new CustomDash([new DashStop(new Ratio(1), new Ratio(1))]) with { Stops = [] });
    }

    [TestMethod]
    public void CustomDash_RejectsANullList()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CustomDash(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CustomDash([new DashStop(new Ratio(1), new Ratio(1))]) with { Stops = null! });
    }

    [TestMethod]
    public void CustomDash_RejectsAZeroOrNegativeDashOrGap()
    {
        var good = new DashStop(new Ratio(100_000), new Ratio(100_000));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([new DashStop(Ratio.Zero, new Ratio(100_000))]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([new DashStop(new Ratio(100_000), Ratio.Zero)]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([new DashStop(new Ratio(-1), new Ratio(100_000))]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([new DashStop(new Ratio(100_000), new Ratio(-5))]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([new DashStop(new Ratio(int.MinValue), new Ratio(int.MinValue))]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([good, default]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CustomDash([good]) with { Stops = [good, new DashStop(Ratio.Zero, Ratio.One)] });
    }

    [TestMethod]
    public void CustomDash_CopiesTheListAndExposesItReadOnly()
    {
        var source = new List<DashStop> { new(new Ratio(100_000), new Ratio(200_000)) };

        var dash = new CustomDash(source);
        source.Add(new DashStop(new Ratio(300_000), new Ratio(400_000)));
        source[0] = new DashStop(new Ratio(9), new Ratio(9));

        Assert.AreEqual(1, dash.Stops.Count);
        Assert.AreEqual(new Ratio(100_000), dash.Stops[0].Dash);
        Assert.IsFalse(dash.Stops is DashStop[]);
        Assert.IsFalse(dash.Stops is List<DashStop>);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<DashStop>)dash.Stops).Add(default));
    }

    [TestMethod]
    public void CustomDash_ComparesAndHashesByElement()
    {
        DashStop[] stops = [new(new Ratio(100_000), new Ratio(200_000)), new(new Ratio(300_000), new Ratio(100_000))];
        var one = new CustomDash(stops);
        var two = new CustomDash([stops[0], stops[1]]);
        var reordered = new CustomDash([stops[1], stops[0]]);
        var shorter = new CustomDash([stops[0]]);

        Assert.AreEqual(one, two);
        Assert.IsTrue(one == two);
        Assert.AreEqual(one.GetHashCode(), two.GetHashCode());
        Assert.AreNotEqual(one, reordered);
        Assert.AreNotEqual(one, shorter);
        Assert.IsFalse(one.Equals(null));
        Assert.AreEqual(one, one with { Stops = stops });
    }

    [TestMethod]
    public void CustomDash_DiffersFromAPresetDash()
    {
        Assert.AreNotEqual<LineDash>(new PresetDash(PresetLineDash.Dot), new CustomDash([new DashStop(new Ratio(100_000), new Ratio(300_000))]));
    }

    [TestMethod]
    public void CustomDash_ToStringDoesNotListTheStopsAndDeconstructReturnsThem()
    {
        var dash = new CustomDash([new DashStop(new Ratio(100_000), new Ratio(300_000))]);

        StringAssert.Contains(dash.ToString(), "Stops = 1", StringComparison.Ordinal);
        dash.Deconstruct(out IReadOnlyList<DashStop> stops);
        Assert.AreSame(dash.Stops, stops);
    }

    // ---- The dash member of LineProperties ----

    [TestMethod]
    public void LineProperties_DeclaresNoDashByDefault()
    {
        Assert.IsNull(new LineProperties().Dash);
    }

    [TestMethod]
    public void LineProperties_KeepsAPresetAndACustomDash()
    {
        PresetDash preset = LineDash.Preset(PresetLineDash.SystemDashDot);
        CustomDash custom = LineDash.Custom([new DashStop(new Ratio(200_000), new Ratio(100_000))]);

        Assert.AreSame(preset, new LineProperties(dash: preset).Dash);
        Assert.AreSame(custom, new LineProperties(dash: custom).Dash);
        Assert.AreSame(custom, (new LineProperties() with { Dash = custom }).Dash);
        Assert.IsNull((new LineProperties(dash: preset) with { Dash = null }).Dash);
    }

    [TestMethod]
    public void LineProperties_TakesTheDashAfterTheFillInConstructorAndDeconstruct()
    {
        Fill fill = Fill.Solid(ColorSpec.FromSrgb(0x10, 0x20, 0x30));
        PresetDash dash = LineDash.Preset(PresetLineDash.Dash);
        LineJoin join = LineJoin.Bevel;

        var line = new LineProperties(new Length(12_700), LineCap.Round, CompoundLine.Double, PenAlignment.Inset, fill, dash, join);
        (Length? _, LineCap? _, CompoundLine? _, PenAlignment? _, Fill? deconstructedFill, LineDash? deconstructedDash, LineJoin? deconstructedJoin, LineEnd? _, LineEnd? _, LineSketch? _) = line;

        Assert.AreSame(fill, line.Fill);
        Assert.AreSame(dash, line.Dash);
        Assert.AreSame(join, line.Join);
        Assert.AreSame(fill, deconstructedFill);
        Assert.AreSame(dash, deconstructedDash);
        Assert.AreSame(join, deconstructedJoin);
    }

    [TestMethod]
    public void LineProperties_With_ReplacesOrKeepsTheDash()
    {
        PresetDash dash = LineDash.Preset(PresetLineDash.LargeDashDotDot);
        var line = new LineProperties(width: new Length(12_700), dash: dash);

        Assert.AreSame(dash, line.With(cap: LineCap.Square).Dash);
        Assert.AreEqual(PresetLineDash.Dot, ((PresetDash)line.With(dash: LineDash.Preset(PresetLineDash.Dot)).Dash!).Value);
        Assert.AreEqual(new Length(12_700), line.With(dash: LineDash.Solid).Width);
    }

    [TestMethod]
    public void LineProperties_ComparesTheDash()
    {
        var dotted = new LineProperties(dash: LineDash.Preset(PresetLineDash.Dot));

        Assert.AreEqual(dotted, new LineProperties(dash: LineDash.Preset(PresetLineDash.Dot)));
        Assert.AreEqual(dotted.GetHashCode(), new LineProperties(dash: LineDash.Preset(PresetLineDash.Dot)).GetHashCode());
        Assert.AreNotEqual(dotted, new LineProperties(dash: LineDash.Preset(PresetLineDash.Dash)));
        Assert.AreNotEqual(dotted, new LineProperties());
        Assert.AreNotEqual(new LineProperties(dash: LineDash.Solid), new LineProperties());
    }
}
