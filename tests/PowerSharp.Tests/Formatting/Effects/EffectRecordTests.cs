// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effects;

/// <summary>
/// Tests of the shape effect records of T10.03.01: <see cref="EffectList"/> and its eight members, with the schema defaults of
/// SR-FMT-062 to SR-FMT-069 typed out here as raw unit counts, and the 20-token table of <see cref="PresetShadowKindTokens"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-120")]
[Requirement("FR-FMT-121")]
[Requirement("FR-FMT-122")]
[Requirement("FR-FMT-123")]
[Requirement("FR-FMT-124")]
[Requirement("FR-FMT-125")]
[Requirement("FR-FMT-126")]
[Requirement("FR-FMT-127")]
[Requirement("FR-FMT-128")]
[Requirement("SR-FMT-062")]
[Requirement("SR-FMT-063")]
[Requirement("SR-FMT-064")]
[Requirement("SR-FMT-065")]
[Requirement("SR-FMT-066")]
[Requirement("SR-FMT-067")]
[Requirement("SR-FMT-068")]
[Requirement("SR-FMT-069")]
public sealed class EffectRecordTests
{
    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromScheme(SchemeColor.Accent1);

    // ---- EffectList ----

    [TestMethod]
    public void EmptyList_IsNotNull_AndDiffersFromAListWithAMember()
    {
        EffectProperties? inherit = null;
        EffectProperties none = EffectList.Empty;

        Assert.IsNotNull(none);
        Assert.IsNull(inherit);
        Assert.IsInstanceOfType<EffectList>(none);
        Assert.IsTrue(EffectList.Empty.IsEmpty);
        Assert.AreSame(EffectList.Empty, none);
        Assert.AreEqual(new EffectList(), EffectList.Empty);

        EffectList withBlur = EffectList.Empty with { Blur = new Blur(new Length(12_700)) };
        Assert.IsFalse(withBlur.IsEmpty);
        Assert.AreNotEqual(EffectList.Empty, withBlur);
        Assert.IsTrue(EffectList.Empty.Equals(new EffectList()));
    }

    [TestMethod]
    public void EmptyList_HasNoneOfTheEightMembers()
    {
        EffectList empty = EffectList.Empty;

        Assert.IsNull(empty.Blur);
        Assert.IsNull(empty.FillOverlay);
        Assert.IsNull(empty.Glow);
        Assert.IsNull(empty.InnerShadow);
        Assert.IsNull(empty.OuterShadow);
        Assert.IsNull(empty.PresetShadow);
        Assert.IsNull(empty.Reflection);
        Assert.IsNull(empty.SoftEdge);
    }

    [TestMethod]
    public void List_HoldsEachMember_AndEnablingAndDisablingIsSettingAndClearingIt()
    {
        var blur = new Blur(new Length(100));
        var overlay = new FillOverlay(Fill.Solid(s_red), BlendMode.Multiply);
        var glow = new Glow(s_blue, new Length(200));
        var inner = new InnerShadow(s_red, new Length(1), new Length(2), new Angle(3));
        var outer = OuterShadow.Default(s_blue);
        var preset = new PresetShadow(PresetShadowKind.Shadow5, s_red);
        Reflection reflection = Reflection.Default;
        var soft = new SoftEdge(new Length(300));

        var all = new EffectList(blur, overlay, glow, inner, outer, preset, reflection, soft);

        Assert.AreSame(blur, all.Blur);
        Assert.AreSame(overlay, all.FillOverlay);
        Assert.AreSame(glow, all.Glow);
        Assert.AreSame(inner, all.InnerShadow);
        Assert.AreSame(outer, all.OuterShadow);
        Assert.AreSame(preset, all.PresetShadow);
        Assert.AreSame(reflection, all.Reflection);
        Assert.AreSame(soft, all.SoftEdge);
        Assert.IsFalse(all.IsEmpty);

        EffectList cleared = all with { Blur = null, FillOverlay = null, Glow = null, InnerShadow = null, OuterShadow = null, PresetShadow = null, Reflection = null, SoftEdge = null };
        Assert.AreEqual(EffectList.Empty, cleared);
        Assert.IsTrue(cleared.IsEmpty);
    }

    [TestMethod]
    public void Lists_CompareByValue()
    {
        var a = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(1, 2, 3), new Length(5)), SoftEdge: new SoftEdge(new Length(9)));
        var b = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(1, 2, 3), new Length(5)), SoftEdge: new SoftEdge(new Length(9)));
        var c = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(1, 2, 3), new Length(6)), SoftEdge: new SoftEdge(new Length(9)));

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, c);
    }

    // ---- Schema defaults (SR-FMT-062 to SR-FMT-069) ----

    [TestMethod]
    public void Blur_DefaultsToRadiusZeroAndGrowTrue()
    {
        Blur d = Blur.Default;
        Assert.AreEqual(0L, d.Radius.Emu);
        Assert.IsTrue(d.Grow);

        var explicitRadius = new Blur(new Length(63_500));
        Assert.AreEqual(63_500L, explicitRadius.Radius.Emu);
        Assert.IsTrue(explicitRadius.Grow);
        Assert.IsFalse(new Blur(Length.Zero, false).Grow);
    }

    [TestMethod]
    public void FillOverlay_HoldsAFillAndABlendMode_AndTheFiveBlendModesAreInSchemaOrder()
    {
        Fill[] fills = [Fill.None, Fill.Group, Fill.Solid(s_red), Fill.Pattern(PresetPattern.Percent50, s_red, s_blue)];
        foreach (Fill fill in fills)
        {
            var overlay = new FillOverlay(fill, BlendMode.Screen);
            Assert.AreSame(fill, overlay.Fill);
            Assert.AreEqual(BlendMode.Screen, overlay.Blend);
        }

        // ST_BlendMode: over, mult, screen, darken, lighten.
        string[] expected = ["Over", "Multiply", "Screen", "Darken", "Lighten"];
        Assert.AreEqual(5, Enum.GetValues<BlendMode>().Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], ((BlendMode)i).ToString());
        }
    }

    [TestMethod]
    public void Glow_DefaultsToRadiusZero()
    {
        var glow = new Glow(s_red);

        Assert.AreSame(s_red, glow.Color);
        Assert.AreEqual(0L, glow.Radius.Emu);
    }

    [TestMethod]
    public void InnerShadow_DefaultsBlurDistanceAndDirectionToZero()
    {
        var inner = new InnerShadow(s_red);

        Assert.AreSame(s_red, inner.Color);
        Assert.AreEqual(0L, inner.BlurRadius.Emu);
        Assert.AreEqual(0L, inner.Distance.Emu);
        Assert.AreEqual(0, inner.Direction.Units);
    }

    [TestMethod]
    public void OuterShadow_Default_HasTheSchemaDefaults()
    {
        var s = OuterShadow.Default(s_red);

        Assert.AreSame(s_red, s.Color);
        Assert.AreEqual(0L, s.BlurRadius.Emu);
        Assert.AreEqual(0L, s.Distance.Emu);
        Assert.AreEqual(0, s.Direction.Units);
        Assert.AreEqual(100_000, s.ScaleX.Units);
        Assert.AreEqual(100_000, s.ScaleY.Units);
        Assert.AreEqual(0, s.SkewX.Units);
        Assert.AreEqual(0, s.SkewY.Units);
        Assert.AreEqual(RectAlignment.Bottom, s.Alignment);
        Assert.IsTrue(s.RotateWithShape);
    }

    [TestMethod]
    public void PresetShadow_DefaultsDistanceAndDirectionToZero_AndKeepsTheRawToken()
    {
        var known = new PresetShadow(PresetShadowKind.Shadow20, s_blue);
        var unknown = new PresetShadow(PresetShadowKind.Unknown, s_blue, new Length(7), new Angle(8), "shdw99");

        Assert.AreEqual(PresetShadowKind.Shadow20, known.Preset);
        Assert.AreEqual(0L, known.Distance.Emu);
        Assert.AreEqual(0, known.Direction.Units);
        Assert.IsNull(known.RawToken);
        Assert.AreEqual("shdw99", unknown.RawToken);
        Assert.AreEqual(7L, unknown.Distance.Emu);
        Assert.AreEqual(8, unknown.Direction.Units);
    }

    [TestMethod]
    public void Reflection_Default_HasTheFourteenSchemaDefaults()
    {
        Reflection r = Reflection.Default;

        Assert.AreEqual(0L, r.BlurRadius.Emu);
        Assert.AreEqual(100_000, r.StartOpacity.Units);
        Assert.AreEqual(0, r.StartPosition.Units);
        Assert.AreEqual(0, r.EndOpacity.Units);
        Assert.AreEqual(100_000, r.EndPosition.Units);
        Assert.AreEqual(0L, r.Distance.Emu);
        Assert.AreEqual(0, r.Direction.Units);
        Assert.AreEqual(5_400_000, r.FadeDirection.Units);
        Assert.AreEqual(100_000, r.ScaleX.Units);
        Assert.AreEqual(100_000, r.ScaleY.Units);
        Assert.AreEqual(0, r.SkewX.Units);
        Assert.AreEqual(0, r.SkewY.Units);
        Assert.AreEqual(RectAlignment.Bottom, r.Alignment);
        Assert.IsTrue(r.RotateWithShape);
    }

    [TestMethod]
    public void SoftEdge_HoldsItsRadius()
    {
        Assert.AreEqual(25_400L, new SoftEdge(new Length(25_400)).Radius.Emu);
    }

    // ---- Null colors and fills ----

    [TestMethod]
    public void ColorAndFillMembers_RejectNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new Glow(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new InnerShadow(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PresetShadow(PresetShadowKind.Shadow1, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => OuterShadow.Default(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FillOverlay(null!, BlendMode.Over));
        Assert.ThrowsExactly<ArgumentNullException>(() => new Glow(s_red) with { Color = null! });
        Assert.ThrowsExactly<ArgumentNullException>(() => new FillOverlay(Fill.None, BlendMode.Over) with { Fill = null! });
    }

    [TestMethod]
    public void Records_CompareByValue_AndWithReplacesOneMember()
    {
        var a = OuterShadow.Default(ColorSpec.FromSrgb(9, 9, 9));
        var b = OuterShadow.Default(ColorSpec.FromSrgb(9, 9, 9));
        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());

        OuterShadow moved = a with { Distance = new Length(38_100), Direction = new Angle(2_700_000) };
        Assert.AreNotEqual(a, moved);
        Assert.AreEqual(38_100L, moved.Distance.Emu);
        Assert.AreEqual(0L, a.Distance.Emu);
        Assert.AreEqual(a.Color, moved.Color);
    }

    // ---- PresetShadowKind ----

    [TestMethod]
    public void TokenTable_HasTwentyDistinctTokens_ShdwOneToShdwTwenty()
    {
        Assert.AreEqual(20, PresetShadowKindTokens.Count);
        Assert.AreEqual(20, (int)PresetShadowKind.Unknown);
        Assert.AreEqual(21, Enum.GetValues<PresetShadowKind>().Length);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int n = 1; n <= 20; n++)
        {
            string token = "shdw" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var kind = (PresetShadowKind)(n - 1);

            Assert.AreEqual("Shadow" + n.ToString(System.Globalization.CultureInfo.InvariantCulture), kind.ToString(), token);
            Assert.AreEqual(token, PresetShadowKindTokens.GetToken(kind), token);
            Assert.AreSame(PresetShadowKindTokens.GetToken(kind), PresetShadowKindTokens.GetToken(kind), token);
            Assert.AreEqual(kind, PresetShadowKindTokens.GetKind(token.AsSpan()), token);
            Assert.AreEqual(kind, PresetShadowKindTokens.GetKind(Encoding.UTF8.GetBytes(token)), token);
            Assert.IsTrue(seen.Add(token), token);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("shdw0")]
    [DataRow("shdw21")]
    [DataRow("shdw01")]
    [DataRow("SHDW1")]
    [DataRow("Shdw1")]
    [DataRow("shdw1 ")]
    [DataRow(" shdw1")]
    [DataRow("shdw")]
    [DataRow("shadow1")]
    [DataRow("shdw-1")]
    [DataRow("shdw1unknownTokenLongerThanSixteenChars")]
    public void TokensNotInTheSchema_MapToUnknown(string token)
    {
        Assert.AreEqual(PresetShadowKind.Unknown, PresetShadowKindTokens.GetKind(token.AsSpan()));
        Assert.AreEqual(PresetShadowKind.Unknown, PresetShadowKindTokens.GetKind(Encoding.UTF8.GetBytes(token)));
    }

    [TestMethod]
    public void NonAsciiUtf8_MapsToUnknown()
    {
        byte[] bytes = [(byte)'s', 0xC3, 0xB6, (byte)'d', (byte)'w', (byte)'1'];

        Assert.AreEqual(PresetShadowKind.Unknown, PresetShadowKindTokens.GetKind(bytes));
    }

    [TestMethod]
    public void UnknownAndUndefinedMembers_HaveNoToken()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetShadowKindTokens.GetToken(PresetShadowKind.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetShadowKindTokens.GetToken((PresetShadowKind)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresetShadowKindTokens.GetToken((PresetShadowKind)1000));
    }
}
