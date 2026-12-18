// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Lines;

/// <summary>
/// Tests of the semantic comparison of lines (T10.02.07, FR-FMT-102): a declared default equals an omitted one, and every member that changes what is drawn separates two lines.
/// The expected values come from the defaults of FR-FMT-098, the dash arrays of spec 10 section 6.10 and the stop rules of section 6.7, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-102")]
[Requirement("FR-FMT-098")]
[Requirement("FR-FMT-099")]
public sealed class LineEquivalenceTests
{
    private static readonly ThemeContext s_context = new();
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);

    private static LineProperties RedLine()
    {
        return LineProperties.Solid(s_red, new Length(9_525));
    }

    private static void AssertEquivalent(LineProperties? first, LineProperties? second)
    {
        Assert.IsTrue(first.IsEquivalentTo(second, s_context), "first to second");
        Assert.IsTrue(second.IsEquivalentTo(first, s_context), "second to first");
    }

    private static void AssertDifferent(LineProperties? first, LineProperties? second)
    {
        Assert.IsFalse(first.IsEquivalentTo(second, s_context), "first to second");
        Assert.IsFalse(second.IsEquivalentTo(first, s_context), "second to first");
    }

    private static GradientFill TwoStops(ColorSpec first, ColorSpec second, GradientShading? shading = null)
    {
        return new GradientFill([new GradientStop(Ratio.Zero, first), new GradientStop(Ratio.One, second)], shading, null, TileFlip.None, null);
    }

    // ---- declared defaults equal omitted ones ----

    [TestMethod]
    public void IsEquivalentTo_AFullyDeclaredDefaultLine_EqualsOneThatDeclaresOnlyItsFill()
    {
        LineProperties declared = new(
            new Length(9_525),
            LineCap.Flat,
            CompoundLine.Single,
            PenAlignment.Center,
            Fill.Solid(s_red),
            LineDash.Solid,
            LineJoin.Round,
            new LineEnd(LineEndType.None, LineEndSize.Medium, LineEndSize.Medium),
            new LineEnd(LineEndType.None));
        LineProperties omitted = new(fill: Fill.Solid(s_red));

        AssertEquivalent(declared, omitted);
    }

    [TestMethod]
    public void IsEquivalentTo_EachDeclaredDefaultAlone_EqualsTheOmittedMember()
    {
        LineProperties plain = new(fill: Fill.Solid(s_red));

        AssertEquivalent(plain with { Width = new Length(9_525) }, plain);
        AssertEquivalent(plain with { Cap = LineCap.Flat }, plain);
        AssertEquivalent(plain with { Compound = CompoundLine.Single }, plain);
        AssertEquivalent(plain with { Alignment = PenAlignment.Center }, plain);
        AssertEquivalent(plain with { Dash = LineDash.Preset(PresetLineDash.Solid) }, plain);
        AssertEquivalent(plain with { Dash = LineDash.Preset(PresetLineDash.Unknown) }, plain);
        AssertEquivalent(plain with { Join = LineJoin.Round }, plain);
        AssertEquivalent(plain with { Head = new LineEnd(LineEndType.None) }, plain);
        AssertEquivalent(plain with { Tail = new LineEnd(LineEndType.None, LineEndSize.Large, LineEndSize.Small) }, plain);
    }

    [TestMethod]
    public void IsEquivalentTo_AMissingEndSize_IsMedium()
    {
        LineProperties missing = RedLine() with { Tail = new LineEnd(LineEndType.Triangle) };
        LineProperties declared = RedLine() with { Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Medium, LineEndSize.Medium) };
        LineProperties large = RedLine() with { Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Medium) };

        AssertEquivalent(missing, declared);
        AssertDifferent(missing, large);
    }

    [TestMethod]
    public void IsEquivalentTo_AMiterWithoutLimit_HasTheLimitOfEight()
    {
        LineProperties noLimit = RedLine() with { Join = LineJoin.Miter() };
        LineProperties eight = RedLine() with { Join = LineJoin.Miter(new Ratio(800_000)) };
        LineProperties four = RedLine() with { Join = LineJoin.Miter(new Ratio(400_000)) };

        AssertEquivalent(noLimit, eight);
        AssertDifferent(noLimit, four);
    }

    // ---- every member separates ----

    [TestMethod]
    public void IsEquivalentTo_ADifferentMember_Differs()
    {
        LineProperties line = RedLine();

        AssertDifferent(line, line with { Width = new Length(12_700) });
        AssertDifferent(line, line with { Cap = LineCap.Round });
        AssertDifferent(line, line with { Compound = CompoundLine.Double });
        AssertDifferent(line, line with { Alignment = PenAlignment.Inset });
        AssertDifferent(line, line with { Dash = LineDash.Preset(PresetLineDash.Dot) });
        AssertDifferent(line, line with { Join = LineJoin.Bevel });
        AssertDifferent(line, line with { Join = LineJoin.Miter() });
        AssertDifferent(line, line with { Head = new LineEnd(LineEndType.Arrow) });
        AssertDifferent(line, line with { Tail = new LineEnd(LineEndType.Oval) });
        AssertDifferent(line with { Head = new LineEnd(LineEndType.Arrow) }, line with { Tail = new LineEnd(LineEndType.Arrow) });
        AssertDifferent(line, line with { Fill = Fill.Solid(s_blue) });
    }

    // ---- visibility ----

    [TestMethod]
    public void IsEquivalentTo_LinesThatAreNotDrawn_AreEquivalentWhateverElseTheyDeclare()
    {
        AssertEquivalent(null, new LineProperties());
        AssertEquivalent(null, new LineProperties(fill: Fill.None));
        AssertEquivalent(new LineProperties(width: new Length(50_000), cap: LineCap.Round), new LineProperties(fill: Fill.None, dash: LineDash.Preset(PresetLineDash.Dot)));
        AssertEquivalent(new LineProperties(fill: TwoStops(s_red, s_blue) with { Stops = [] }), null);
    }

    [TestMethod]
    public void IsEquivalentTo_ADrawnLineAndAnInvisibleOne_Differ()
    {
        AssertDifferent(RedLine(), null);
        AssertDifferent(RedLine(), new LineProperties(width: new Length(9_525), fill: Fill.None));
        AssertDifferent(new LineProperties(width: new Length(9_525)), RedLine());
    }

    // ---- fills ----

    [TestMethod]
    public void IsEquivalentTo_ASchemeColorAndTheSrgbColorItStandsFor_AreEquivalent()
    {
        LineProperties scheme = new(fill: Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1)));
        LineProperties srgb = new(fill: Fill.Solid(ColorSpec.FromSrgb(0x44, 0x72, 0xC4)));
        LineProperties other = new(fill: Fill.Solid(ColorSpec.FromSrgb(0x44, 0x72, 0xC5)));

        AssertEquivalent(scheme, srgb);
        AssertDifferent(scheme, other);
    }

    [TestMethod]
    public void IsEquivalentTo_AGradientWithOneStop_IsTheSolidFillOfThatStop()
    {
        LineProperties oneStop = new(fill: new GradientFill([new GradientStop(new Ratio(30_000), s_red)], null, null, TileFlip.None, null));
        LineProperties solid = new(fill: Fill.Solid(s_red));

        AssertEquivalent(oneStop, solid);
        AssertDifferent(oneStop, new LineProperties(fill: Fill.Solid(s_blue)));
    }

    [TestMethod]
    public void IsEquivalentTo_GradientDefaults_AreTheOmittedMembers()
    {
        GradientFill omitted = TwoStops(s_red, s_blue);
        GradientFill declared = TwoStops(s_red, s_blue, new LinearShading(Angle.Zero, false)) with { RotateWithShape = true, TileRect = RelativeRect.None };

        AssertEquivalent(new LineProperties(fill: omitted), new LineProperties(fill: declared));
        AssertDifferent(new LineProperties(fill: omitted), new LineProperties(fill: TwoStops(s_red, s_blue, new LinearShading(new Angle(5_400_000), false))));
        AssertDifferent(new LineProperties(fill: omitted), new LineProperties(fill: TwoStops(s_red, s_blue, new LinearShading(Angle.Zero, true))));
        AssertDifferent(new LineProperties(fill: omitted), new LineProperties(fill: omitted with { RotateWithShape = false }));
        AssertDifferent(new LineProperties(fill: omitted), new LineProperties(fill: TwoStops(s_blue, s_red)));
    }

    [TestMethod]
    public void IsEquivalentTo_GradientStops_AreComparedInPositionOrder()
    {
        var shuffled = new GradientFill(
            [new GradientStop(Ratio.One, s_blue), new GradientStop(Ratio.Zero, s_red)],
            null,
            null,
            TileFlip.None,
            null);

        AssertEquivalent(new LineProperties(fill: shuffled), new LineProperties(fill: TwoStops(s_red, s_blue)));
    }

    [TestMethod]
    public void IsEquivalentTo_EqualPositionStops_KeepTheirDocumentOrder()
    {
        var redThenBlue = new GradientFill([new GradientStop(Ratio.Zero, s_red), new GradientStop(Ratio.Zero, s_blue)], null, null, TileFlip.None, null);
        var blueThenRed = new GradientFill([new GradientStop(Ratio.Zero, s_blue), new GradientStop(Ratio.Zero, s_red)], null, null, TileFlip.None, null);

        AssertDifferent(new LineProperties(fill: redThenBlue), new LineProperties(fill: blueThenRed));
    }

    [TestMethod]
    public void IsEquivalentTo_APatternWithMissingColors_UsesBlackAndWhite()
    {
        LineProperties missing = new(fill: new PatternFill(PresetPattern.Percent50, null, null));
        LineProperties declared = new(fill: Fill.Pattern(PresetPattern.Percent50, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 255, 255)));
        LineProperties otherPattern = new(fill: new PatternFill(PresetPattern.Percent25, null, null));

        AssertEquivalent(missing, declared);
        AssertDifferent(missing, otherPattern);
    }

    [TestMethod]
    public void IsEquivalentTo_PatternsThatAreMissingOrUnknown_RenderAsTheirBackgroundAlone()
    {
        LineProperties noPreset = new(fill: new PatternFill(null, s_red, s_blue));
        LineProperties unknown = new(fill: new PatternFill(PresetPattern.Unknown, s_blue, s_blue, "bogus"));
        LineProperties known = new(fill: new PatternFill(PresetPattern.Percent50, s_red, s_blue));

        AssertEquivalent(noPreset, unknown);
        AssertDifferent(noPreset, known);
    }

    [TestMethod]
    public void IsEquivalentTo_DifferentFillKinds_Differ()
    {
        AssertDifferent(new LineProperties(fill: Fill.Solid(s_red)), new LineProperties(fill: TwoStops(s_red, s_red)));
        AssertDifferent(new LineProperties(fill: Fill.Solid(s_red)), new LineProperties(fill: new PatternFill(PresetPattern.Percent50, s_red, s_red)));
    }

    // ---- dashes ----

    [TestMethod]
    public void IsEquivalentTo_ACustomDashOfAPresetArray_EqualsThePreset()
    {
        // lgDashDot is 8, 3, 1, 3 line widths (spec 10 section 6.10): 800,000, 300,000, 100,000 and 300,000 units.
        CustomDash custom = LineDash.Custom([new DashStop(new Ratio(800_000), new Ratio(300_000)), new DashStop(new Ratio(100_000), new Ratio(300_000))]);

        AssertEquivalent(RedLine() with { Dash = custom }, RedLine() with { Dash = LineDash.Preset(PresetLineDash.LargeDashDot) });
        AssertDifferent(RedLine() with { Dash = custom }, RedLine() with { Dash = LineDash.Preset(PresetLineDash.DashDot) });
    }

    [TestMethod]
    public void IsEquivalentTo_ARepeatedCustomPattern_EqualsTheSinglePattern()
    {
        DashStop dash = new(new Ratio(400_000), new Ratio(300_000));
        CustomDash repeated = LineDash.Custom([dash, dash, dash]);

        AssertEquivalent(RedLine() with { Dash = repeated }, RedLine() with { Dash = LineDash.Preset(PresetLineDash.Dash) });
    }

    [TestMethod]
    public void IsEquivalentTo_PresetsWithTheSamePattern_AreNotConfusedWithOthers()
    {
        // sysDot is 1, 1; dot is 1, 3.
        AssertDifferent(RedLine() with { Dash = LineDash.Preset(PresetLineDash.SystemDot) }, RedLine() with { Dash = LineDash.Preset(PresetLineDash.Dot) });
        AssertEquivalent(
            RedLine() with { Dash = LineDash.Preset(PresetLineDash.SystemDot) },
            RedLine() with { Dash = LineDash.Custom([new DashStop(Ratio.One, Ratio.One), new DashStop(Ratio.One, Ratio.One)]) });
    }

    [TestMethod]
    public void IsEquivalentTo_ACustomDashThatBreaksTheRepeat_Differs()
    {
        CustomDash broken = LineDash.Custom([new DashStop(new Ratio(400_000), new Ratio(300_000)), new DashStop(new Ratio(400_000), new Ratio(300_001))]);

        AssertDifferent(RedLine() with { Dash = broken }, RedLine() with { Dash = LineDash.Preset(PresetLineDash.Dash) });
    }

    // ---- ends ----

    [TestMethod]
    public void IsEquivalentTo_EndsOfTypeNone_IgnoreTheirSize()
    {
        AssertEquivalent(
            RedLine() with { Head = new LineEnd(LineEndType.None, LineEndSize.Large, LineEndSize.Large) },
            RedLine() with { Head = new LineEnd(LineEndType.None, LineEndSize.Small, null) });
    }

    // ---- arguments and contract ----

    [TestMethod]
    public void IsEquivalentTo_ANullContext_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RedLine().IsEquivalentTo(RedLine(), null!));
    }

    [TestMethod]
    public void IsEquivalentTo_ALineWithItself_IsEquivalent()
    {
        LineProperties line = RedLine() with { Dash = LineDash.Preset(PresetLineDash.Dash), Head = new LineEnd(LineEndType.Arrow, LineEndSize.Large) };

        AssertEquivalent(line, line);
    }

    // A theme that gives Accent1 the color 4472C4, the way the context of a shape does.
    private sealed class ThemeContext : IColorContext
    {
        private readonly Dictionary<SchemeColor, ColorSpec> _slots = new()
        {
            [SchemeColor.Accent1] = ColorSpec.FromSrgb(0x44, 0x72, 0xC4),
        };

        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return _slots.TryGetValue(slot, out ColorSpec? spec) ? spec : null;
        }
    }
}
