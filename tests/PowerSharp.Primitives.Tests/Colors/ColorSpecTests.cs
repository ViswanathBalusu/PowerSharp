// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorSpecTests
{
    private static ColorTransform Lum(int value)
    {
        return new ColorTransform(ColorTransformKind.LuminanceModulation, value);
    }

    private static ColorTransform Alpha(ColorTransformKind kind, int value)
    {
        return new ColorTransform(kind, value);
    }

    // ---- factories (FR-CORE-130, FR-CORE-133) ----

    [TestMethod]
    [Requirement("FR-CORE-130")]
    [Requirement("FR-CORE-133")]
    public void FromSrgb_Components_CreatesAnSrgbSpecWithoutTransforms()
    {
        var spec = ColorSpec.FromSrgb(0x44, 0x72, 0xC4);

        Assert.AreEqual(ColorKind.Srgb, spec.Kind);
        Assert.AreEqual(new Rgb24(0x44, 0x72, 0xC4), spec.Srgb);
        Assert.IsEmpty(spec.Transforms);
        Assert.IsEmpty(spec.OpaqueChildren);
        Assert.IsEmpty(spec.OpaqueAttributes);
        Assert.IsNull(spec.UnknownToken);
        Assert.IsNull(spec.LastColor);
        Assert.AreEqual(ColorSpec.FromSrgb(new Rgb24(0x44, 0x72, 0xC4)), spec);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromScRgb_Ratios_CreatesAScRgbSpecAndKeepsOutOfRangeValues()
    {
        var spec = ColorSpec.FromScRgb(new Ratio(50_000), new Ratio(-5_000), new Ratio(150_000));

        Assert.AreEqual(ColorKind.ScRgb, spec.Kind);
        Assert.AreEqual(new ScRgbValue(new Ratio(50_000), new Ratio(-5_000), new Ratio(150_000)), spec.ScRgb);
        Assert.IsEmpty(spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromHsl_Values_CreatesAnHslSpecAndKeepsOutOfRangeValues()
    {
        var spec = ColorSpec.FromHsl(Angle.FromDegrees(120), new Ratio(75_000), new Ratio(120_000));

        Assert.AreEqual(ColorKind.Hsl, spec.Kind);
        Assert.AreEqual(new HslValue(Angle.FromDegrees(120), new Ratio(75_000), new Ratio(120_000)), spec.Hsl);
        Assert.IsEmpty(spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromScheme_EveryKnownSlot_CreatesASchemeSpec()
    {
        for (int i = 0; i < ColorTokens.SchemeColorCount; i++)
        {
            var slot = (SchemeColor)i;
            var spec = ColorSpec.FromScheme(slot);

            Assert.AreEqual(ColorKind.Scheme, spec.Kind);
            Assert.AreEqual(slot, spec.Scheme);
            Assert.IsNull(spec.UnknownToken);
            Assert.IsEmpty(spec.Transforms);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromSystem_WithAndWithoutLastColor_CreatesASystemSpec()
    {
        var plain = ColorSpec.FromSystem(SystemColor.WindowText);
        var withLast = ColorSpec.FromSystem(SystemColor.Window, new Rgb24(0xFF, 0xFF, 0xFF));

        Assert.AreEqual(ColorKind.System, plain.Kind);
        Assert.AreEqual(SystemColor.WindowText, plain.System);
        Assert.IsNull(plain.LastColor);
        Assert.AreEqual(SystemColor.Window, withLast.System);
        Assert.AreEqual(new Rgb24(0xFF, 0xFF, 0xFF), withLast.LastColor);
        Assert.AreNotEqual(ColorSpec.FromSystem(SystemColor.Window), withLast);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromPreset_KnownColor_CreatesAPresetSpec()
    {
        var spec = ColorSpec.FromPreset(PresetColor.AliceBlue);

        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(PresetColor.AliceBlue, spec.Preset);
        Assert.IsNull(spec.UnknownToken);
        Assert.IsEmpty(spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromScheme_SystemAndPreset_RejectUnknownAndUndefinedMembers()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromScheme(SchemeColor.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromScheme((SchemeColor)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromScheme((SchemeColor)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromSystem(SystemColor.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromSystem((SystemColor)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromPreset(PresetColor.Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromPreset((PresetColor)(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorSpec.FromPreset((PresetColor)9999));
    }

    // ---- FromHex (FR-CORE-133) ----

    [TestMethod]
    [Requirement("FR-CORE-133")]
    [DataRow("4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("4472c4", 0x44, 0x72, 0xC4)]
    [DataRow("#4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("#4472c4", 0x44, 0x72, 0xC4)]
    [DataRow("000000", 0, 0, 0)]
    [DataRow("#FFffFF", 255, 255, 255)]
    [DataRow("0a1B2c", 0x0A, 0x1B, 0x2C)]
    public void FromHex_SixDigitsWithOptionalHash_CreatesTheSrgbSpec(string hex, int r, int g, int b)
    {
        var spec = ColorSpec.FromHex(hex);

        Assert.AreEqual(ColorKind.Srgb, spec.Kind);
        Assert.AreEqual(new Rgb24((byte)r, (byte)g, (byte)b), spec.Srgb);
        Assert.IsEmpty(spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    [DataRow("")]
    [DataRow("#")]
    [DataRow("fff")]
    [DataRow("#fff")]
    [DataRow("44 72C4")]
    [DataRow("4472C4FF")]
    [DataRow("#4472C4FF")]
    [DataRow("4472C")]
    [DataRow("4472C45")]
    [DataRow("##4472C4")]
    [DataRow("4472G4")]
    [DataRow("4472C4 ")]
    [DataRow(" 4472C4")]
    [DataRow("0x4472C4")]
    [DataRow("４４７２Ｃ４")]
    [DataRow("4472C4#")]
    public void FromHex_OtherShapes_ThrowsFormatException(string hex)
    {
        Assert.Throws<FormatException>(() => ColorSpec.FromHex(hex));
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    public void FromHex_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ColorSpec.FromHex(null!));
    }

    // ---- unknown tokens (FR-CORE-130, FR-CORE-140) ----

    [TestMethod]
    [Requirement("FR-CORE-130")]
    [Requirement("FR-CORE-140")]
    public void FromUnknown_RawText_KeepsTheTokenAndCompares()
    {
        var spec = ColorSpec.FromUnknown("zzz");

        Assert.AreEqual(ColorKind.Unknown, spec.Kind);
        Assert.AreEqual("zzz", spec.UnknownToken);
        Assert.AreEqual(ColorSpec.FromUnknown("zzz"), spec);
        Assert.AreNotEqual(ColorSpec.FromUnknown("zzy"), spec);
        Assert.AreEqual("m", ColorSpec.FromUnknown("m").UnknownToken);
        Assert.AreEqual(string.Empty, ColorSpec.FromUnknown(string.Empty).UnknownToken);
        Assert.Throws<ArgumentNullException>(() => ColorSpec.FromUnknown(null!));
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void FromUnknownToken_SchemeSystemAndPreset_KeepTheKindWithTheUnknownMember()
    {
        var scheme = ColorSpec.FromUnknownToken(ColorKind.Scheme, "Accent1");
        var system = ColorSpec.FromUnknownToken(ColorKind.System, "3DDkShadow", new Rgb24(1, 2, 3));
        var preset = ColorSpec.FromUnknownToken(ColorKind.Preset, "Navyish");

        Assert.AreEqual(ColorKind.Scheme, scheme.Kind);
        Assert.AreEqual(SchemeColor.Unknown, scheme.Scheme);
        Assert.AreEqual("Accent1", scheme.UnknownToken);
        Assert.AreEqual(ColorKind.System, system.Kind);
        Assert.AreEqual(SystemColor.Unknown, system.System);
        Assert.AreEqual("3DDkShadow", system.UnknownToken);
        Assert.AreEqual(new Rgb24(1, 2, 3), system.LastColor);
        Assert.AreEqual(ColorKind.Preset, preset.Kind);
        Assert.AreEqual(PresetColor.Unknown, preset.Preset);
        Assert.AreEqual("Navyish", preset.UnknownToken);
        Assert.AreNotEqual(scheme, ColorSpec.FromUnknown("Accent1"));
    }

    [TestMethod]
    [Requirement("FR-CORE-140")]
    public void FromUnknownToken_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => ColorSpec.FromUnknownToken(ColorKind.Scheme, null!));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Srgb, "x"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.ScRgb, "x"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Hsl, "x"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken((ColorKind)99, "x"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Scheme, "accent1"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.System, "windowText"));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Scheme, "Accent1", new Rgb24(1, 2, 3)));
        Assert.Throws<ArgumentException>(() => ColorSpec.FromUnknownToken(ColorKind.Unknown, "x", new Rgb24(1, 2, 3)));
    }

    // ---- transforms (FR-CORE-131, FR-CORE-134) ----

    [TestMethod]
    [Requirement("FR-CORE-131")]
    public void WithTransforms_RepeatedTransforms_KeepDocumentOrderAndRepeats()
    {
        ColorTransform[] transforms = [Lum(60_000), new(ColorTransformKind.LuminanceOffset, 40_000), Lum(60_000), Lum(80_000)];

        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms(transforms);

        CollectionAssert.AreEqual(transforms, spec.Transforms.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-132")]
    public void WithTransforms_SourceListChangedAfterwards_DoesNotChangeTheSpec()
    {
        List<ColorTransform> source = [Lum(60_000)];
        var original = ColorSpec.FromSrgb(1, 2, 3);

        ColorSpec spec = original.WithTransforms(source);
        source.Add(Lum(1));
        source[0] = Lum(2);

        Assert.HasCount(1, spec.Transforms);
        Assert.AreEqual(Lum(60_000), spec.Transforms[0]);
        Assert.IsEmpty(original.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-132")]
    public void Transforms_Exposed_AreReadOnly()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3).AddTransform(Lum(60_000));

        Assert.Throws<NotSupportedException>(() => ((IList<ColorTransform>)spec.Transforms).Add(Lum(1)));
        Assert.Throws<NotSupportedException>(() => ((IList<ColorTransform>)spec.Transforms)[0] = Lum(1));
        Assert.Throws<NotSupportedException>(() => ((IList<OpaqueChild>)spec.OpaqueChildren).Add(new OpaqueChild(0, "<x/>")));
        Assert.Throws<NotSupportedException>(() => ((IList<OpaqueAttribute>)spec.OpaqueAttributes).Add(new OpaqueAttribute(-1, null, "a", "b")));
        Assert.AreEqual(Lum(60_000), spec.Transforms[0]);
    }

    [TestMethod]
    [Requirement("FR-CORE-132")]
    [Requirement("FR-CORE-134")]
    public void WithTransforms_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ColorSpec.FromSrgb(1, 2, 3).WithTransforms(null!));
        Assert.Throws<ArgumentNullException>(() => ColorSpec.FromSrgb(1, 2, 3).WithOpaqueChildren(null!));
        Assert.Throws<ArgumentNullException>(() => ColorSpec.FromSrgb(1, 2, 3).WithOpaqueAttributes(null!));
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void AddTransform_AppendsAndLeavesTheSourceUnchanged()
    {
        ColorSpec original = ColorSpec.FromScheme(SchemeColor.Accent2).AddTransform(Lum(75_000));

        ColorSpec added = original.AddTransform(new ColorTransform(ColorTransformKind.Tint, 40_000));

        Assert.AreNotSame(original, added);
        Assert.HasCount(1, original.Transforms);
        Assert.HasCount(2, added.Transforms);
        Assert.AreEqual(Lum(75_000), added.Transforms[0]);
        Assert.AreEqual(ColorTransformKind.Tint, added.Transforms[1].Kind);
        Assert.AreEqual(SchemeColor.Accent2, added.Scheme);
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void WithTransforms_Empty_RemovesAllTransforms()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3).AddTransform(Lum(1)).AddTransform(Lum(2));

        Assert.IsEmpty(spec.WithTransforms([]).Transforms);
        Assert.AreEqual(ColorSpec.FromSrgb(1, 2, 3), spec.WithTransforms([]));
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void WithTransforms_ValuesOutsideTheSchemaRange_AreStoredAsGiven()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3).AddTransform(new ColorTransform(ColorTransformKind.Tint, 250_000));

        Assert.AreEqual(250_000, spec.Transforms[0].Value);
    }

    // ---- WithAlpha (FR-CORE-134) ----

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void WithAlpha_NoAlphaTransforms_AppendsOneAlpha()
    {
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).AddTransform(Lum(75_000));

        ColorSpec result = spec.WithAlpha(new Ratio(50_000));

        Assert.HasCount(1, spec.Transforms);
        CollectionAssert.AreEqual(
            new[] { Lum(75_000), Alpha(ColorTransformKind.Alpha, 50_000) },
            result.Transforms.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    [DataRow(ColorTransformKind.Alpha)]
    [DataRow(ColorTransformKind.AlphaOffset)]
    [DataRow(ColorTransformKind.AlphaModulation)]
    public void WithAlpha_EachAlphaKind_IsRemoved(ColorTransformKind existing)
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3).AddTransform(Alpha(existing, 25_000)).AddTransform(Lum(60_000));

        ColorSpec result = spec.WithAlpha(new Ratio(80_000));

        CollectionAssert.AreEqual(
            new[] { Lum(60_000), Alpha(ColorTransformKind.Alpha, 80_000) },
            result.Transforms.ToArray());
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void WithAlpha_AllThreeAlphaKindsAndRepeats_ReplacedByASingleAlphaAtTheEnd()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3)
            .AddTransform(Alpha(ColorTransformKind.AlphaModulation, 50_000))
            .AddTransform(Lum(60_000))
            .AddTransform(Alpha(ColorTransformKind.Alpha, 30_000))
            .AddTransform(new ColorTransform(ColorTransformKind.Tint, 10_000))
            .AddTransform(Alpha(ColorTransformKind.AlphaOffset, -10_000))
            .AddTransform(Alpha(ColorTransformKind.Alpha, 20_000));

        ColorSpec result = spec.WithAlpha(Ratio.One);

        CollectionAssert.AreEqual(
            new[] { Lum(60_000), new ColorTransform(ColorTransformKind.Tint, 10_000), Alpha(ColorTransformKind.Alpha, 100_000) },
            result.Transforms.ToArray());
        Assert.HasCount(6, spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void WithAlpha_Bounds_AreAcceptedAndOthersRejected()
    {
        var spec = ColorSpec.FromSrgb(1, 2, 3);

        Assert.AreEqual(0, spec.WithAlpha(Ratio.Zero).Transforms[0].Value);
        Assert.AreEqual(100_000, spec.WithAlpha(Ratio.One).Transforms[0].Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => spec.WithAlpha(new Ratio(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => spec.WithAlpha(new Ratio(100_001)));
    }

    [TestMethod]
    [Requirement("FR-CORE-134")]
    public void WithAlpha_KeepsTheColorValuesAndOpaqueContentInPlace()
    {
        // Transforms: 0 alphaMod, 1 lumMod, 2 alpha, 3 tint. Children sit before transform 0, 2 and after all.
        ColorSpec spec = ColorSpec.FromSrgb(0x10, 0x20, 0x30)
            .WithTransforms(
            [
                Alpha(ColorTransformKind.AlphaModulation, 50_000),
                Lum(60_000),
                Alpha(ColorTransformKind.Alpha, 30_000),
                new ColorTransform(ColorTransformKind.Tint, 10_000),
            ])
            .WithOpaqueChildren([new OpaqueChild(0, "<a/>"), new OpaqueChild(2, "<b/>"), new OpaqueChild(4, "<c/>")])
            .WithOpaqueAttributes(
            [
                new OpaqueAttribute(OpaqueAttribute.OnColorElement, "urn:x", "color", "1"),
                new OpaqueAttribute(0, null, "dropped", "2"),
                new OpaqueAttribute(1, null, "onLum", "3"),
                new OpaqueAttribute(3, null, "onTint", "4"),
            ]);

        ColorSpec result = spec.WithAlpha(new Ratio(40_000));

        Assert.AreEqual(new Rgb24(0x10, 0x20, 0x30), result.Srgb);
        CollectionAssert.AreEqual(
            new[] { Lum(60_000), new ColorTransform(ColorTransformKind.Tint, 10_000), Alpha(ColorTransformKind.Alpha, 40_000) },
            result.Transforms.ToArray());
        CollectionAssert.AreEqual(
            new[] { new OpaqueChild(0, "<a/>"), new OpaqueChild(1, "<b/>"), new OpaqueChild(2, "<c/>") },
            result.OpaqueChildren.ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                new OpaqueAttribute(OpaqueAttribute.OnColorElement, "urn:x", "color", "1"),
                new OpaqueAttribute(0, null, "onLum", "3"),
                new OpaqueAttribute(1, null, "onTint", "4"),
            },
            result.OpaqueAttributes.ToArray());
    }

    // ---- opaque content (FR-CORE-136) ----

    [TestMethod]
    [Requirement("FR-CORE-136")]
    public void WithOpaqueChildrenAndAttributes_ValidContent_IsKeptInOrder()
    {
        OpaqueChild[] children = [new(0, "<x:a xmlns:x=\"urn:x\"/>"), new(0, "<x:b xmlns:x=\"urn:x\"/>"), new(2, "<x:c xmlns:x=\"urn:x\"/>")];
        OpaqueAttribute[] attributes = [new(OpaqueAttribute.OnColorElement, "urn:x", "p", "1"), new(1, null, "q", "2")];

        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent3)
            .AddTransform(Lum(60_000))
            .AddTransform(Lum(40_000))
            .WithOpaqueChildren(children)
            .WithOpaqueAttributes(attributes);

        CollectionAssert.AreEqual(children, spec.OpaqueChildren.ToArray());
        CollectionAssert.AreEqual(attributes, spec.OpaqueAttributes.ToArray());
        Assert.AreEqual(SchemeColor.Accent3, spec.Scheme);
        Assert.HasCount(2, spec.Transforms);
    }

    [TestMethod]
    [Requirement("FR-CORE-136")]
    public void WithOpaqueChildren_InvalidItems_Throw()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3).AddTransform(Lum(1)).AddTransform(Lum(2));

        Assert.Throws<ArgumentException>(() => spec.WithOpaqueChildren([new OpaqueChild(-1, "<a/>")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueChildren([new OpaqueChild(3, "<a/>")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueChildren([new OpaqueChild(1, "<a/>"), new OpaqueChild(0, "<b/>")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueChildren([new OpaqueChild(0, null!)]));
        Assert.HasCount(1, spec.WithOpaqueChildren([new OpaqueChild(2, "<a/>")]).OpaqueChildren);
    }

    [TestMethod]
    [Requirement("FR-CORE-136")]
    public void WithOpaqueAttributes_InvalidItems_Throw()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3).AddTransform(Lum(1));

        Assert.Throws<ArgumentException>(() => spec.WithOpaqueAttributes([new OpaqueAttribute(-2, null, "a", "b")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueAttributes([new OpaqueAttribute(1, null, "a", "b")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueAttributes([new OpaqueAttribute(0, null, string.Empty, "b")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueAttributes([new OpaqueAttribute(0, null, null!, "b")]));
        Assert.Throws<ArgumentException>(() => spec.WithOpaqueAttributes([new OpaqueAttribute(0, null, "a", null!)]));
        Assert.HasCount(1, spec.WithOpaqueAttributes([new OpaqueAttribute(0, null, "a", string.Empty)]).OpaqueAttributes);
    }

    [TestMethod]
    [Requirement("FR-CORE-136")]
    public void WithTransforms_ShorterList_ClampsChildrenAndDropsAttributesOfRemovedTransforms()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3)
            .WithTransforms([Lum(1), Lum(2), Lum(3)])
            .WithOpaqueChildren([new OpaqueChild(1, "<a/>"), new OpaqueChild(3, "<b/>")])
            .WithOpaqueAttributes(
            [
                new OpaqueAttribute(OpaqueAttribute.OnColorElement, null, "c", "0"),
                new OpaqueAttribute(0, null, "t0", "1"),
                new OpaqueAttribute(2, null, "t2", "2"),
            ]);

        ColorSpec shorter = spec.WithTransforms([Lum(9), Lum(8)]);

        CollectionAssert.AreEqual(new[] { new OpaqueChild(1, "<a/>"), new OpaqueChild(2, "<b/>") }, shorter.OpaqueChildren.ToArray());
        CollectionAssert.AreEqual(
            new[] { new OpaqueAttribute(OpaqueAttribute.OnColorElement, null, "c", "0"), new OpaqueAttribute(0, null, "t0", "1") },
            shorter.OpaqueAttributes.ToArray());
        Assert.HasCount(3, spec.OpaqueAttributes);
        Assert.AreEqual(3, spec.OpaqueChildren[1].Index);
    }

    [TestMethod]
    [Requirement("FR-CORE-136")]
    public void AddTransform_KeepsOpaqueContentAtItsPosition()
    {
        ColorSpec spec = ColorSpec.FromSrgb(1, 2, 3)
            .AddTransform(Lum(1))
            .WithOpaqueChildren([new OpaqueChild(1, "<a/>")])
            .WithOpaqueAttributes([new OpaqueAttribute(0, null, "t0", "1")]);

        ColorSpec added = spec.AddTransform(Lum(2));

        CollectionAssert.AreEqual(spec.OpaqueChildren.ToArray(), added.OpaqueChildren.ToArray());
        CollectionAssert.AreEqual(spec.OpaqueAttributes.ToArray(), added.OpaqueAttributes.ToArray());
    }

    // ---- equality and hashing (FR-CORE-132) ----

    [TestMethod]
    [Requirement("FR-CORE-132")]
    public void Equals_SameContentBuiltSeparately_IsEqualWithEqualHashCodes()
    {
        ColorSpec a = Build();
        ColorSpec b = Build();

        Assert.AreNotSame(a, b);
        Assert.AreEqual(a, b);
        Assert.IsTrue(a.Equals((object)b));
        Assert.IsTrue(((IEquatable<ColorSpec>)a).Equals(b));
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());

        static ColorSpec Build()
        {
            return ColorSpec.FromSystem(SystemColor.Window, new Rgb24(9, 8, 7))
                .WithTransforms([Lum(60_000), new ColorTransform(ColorTransformKind.LuminanceOffset, 40_000)])
                .WithOpaqueChildren([new OpaqueChild(1, "<x/>")])
                .WithOpaqueAttributes([new OpaqueAttribute(0, "urn:x", "p", "v")]);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-132")]
    public void Equals_EachMemberDifference_IsNotEqual()
    {
        ColorSpec baseSpec = ColorSpec.FromSystem(SystemColor.Window, new Rgb24(9, 8, 7))
            .WithTransforms([Lum(60_000), new ColorTransform(ColorTransformKind.LuminanceOffset, 40_000)])
            .WithOpaqueChildren([new OpaqueChild(1, "<x/>")])
            .WithOpaqueAttributes([new OpaqueAttribute(0, "urn:x", "p", "v")]);

        ColorSpec[] different =
        [
            ColorSpec.FromSystem(SystemColor.Menu, new Rgb24(9, 8, 7)).WithTransforms(baseSpec.Transforms).WithOpaqueChildren(baseSpec.OpaqueChildren).WithOpaqueAttributes(baseSpec.OpaqueAttributes),
            ColorSpec.FromSystem(SystemColor.Window, new Rgb24(9, 8, 6)).WithTransforms(baseSpec.Transforms).WithOpaqueChildren(baseSpec.OpaqueChildren).WithOpaqueAttributes(baseSpec.OpaqueAttributes),
            ColorSpec.FromSystem(SystemColor.Window).WithTransforms(baseSpec.Transforms).WithOpaqueChildren(baseSpec.OpaqueChildren).WithOpaqueAttributes(baseSpec.OpaqueAttributes),
            baseSpec.WithTransforms([Lum(60_000)]),
            baseSpec.WithTransforms([Lum(60_001), new ColorTransform(ColorTransformKind.LuminanceOffset, 40_000)]),
            baseSpec.WithTransforms([Lum(60_000), new ColorTransform(ColorTransformKind.LuminanceModulation, 40_000)]),
            baseSpec.WithOpaqueChildren([new OpaqueChild(1, "<y/>")]),
            baseSpec.WithOpaqueChildren([new OpaqueChild(2, "<x/>")]),
            baseSpec.WithOpaqueChildren([]),
            baseSpec.WithOpaqueAttributes([new OpaqueAttribute(0, "urn:x", "p", "w")]),
            baseSpec.WithOpaqueAttributes([new OpaqueAttribute(1, "urn:x", "p", "v")]),
            baseSpec.WithOpaqueAttributes([new OpaqueAttribute(0, null, "p", "v")]),
            baseSpec.WithOpaqueAttributes([]),
        ];

        foreach (ColorSpec other in different)
        {
            Assert.AreNotEqual(baseSpec, other, other.ToString());
            Assert.IsFalse(baseSpec.Equals(other));
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-131")]
    [Requirement("FR-CORE-132")]
    public void Equals_TransformOrder_Matters()
    {
        ColorSpec first = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms([Lum(60_000), new ColorTransform(ColorTransformKind.LuminanceOffset, 40_000)]);
        ColorSpec second = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms([new ColorTransform(ColorTransformKind.LuminanceOffset, 40_000), Lum(60_000)]);

        Assert.AreNotEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-CORE-132")]
    public void Equals_OpaqueContentIncluded_AndKindsDiffer()
    {
        var plain = ColorSpec.FromSrgb(1, 2, 3);
        ColorSpec withChild = plain.WithTransforms([Lum(1)]).WithOpaqueChildren([new OpaqueChild(0, "<x/>")]);
        ColorSpec withoutChild = plain.WithTransforms([Lum(1)]);

        Assert.AreNotEqual(withChild, withoutChild);
        Assert.AreNotEqual(ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromScheme(SchemeColor.Background1));
        Assert.AreNotEqual(ColorSpec.FromUnknown(string.Empty), ColorSpec.FromSrgb(0, 0, 0));
        Assert.AreNotEqual(ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromSystem(SystemColor.ScrollBar));
    }

    [TestMethod]
    [Requirement("FR-CORE-132")]
    public void Equals_NullAndOtherTypes_IsFalse()
    {
        var spec = ColorSpec.FromSrgb(1, 2, 3);

        Assert.IsFalse(spec.Equals((ColorSpec?)null));
        Assert.IsFalse(spec.Equals((object?)null));
        Assert.IsFalse(spec.Equals("010203"));
        Assert.IsTrue(spec.Equals(spec));
    }

    // ---- ToString ----

    [TestMethod]
    [Requirement("FR-CORE-130")]
    public void ToString_EachKind_NamesTheKindAndTheValue()
    {
        Assert.AreEqual("Srgb 4472C4", ColorSpec.FromHex("4472c4").ToString());
        Assert.AreEqual("Srgb 4472C4 +1 transforms", ColorSpec.FromHex("4472c4").AddTransform(Lum(1)).ToString());
        Assert.AreEqual("ScRgb 50000,0,100000", ColorSpec.FromScRgb(new Ratio(50_000), Ratio.Zero, Ratio.One).ToString());
        Assert.AreEqual("Hsl 3600000,100000,50000", ColorSpec.FromHsl(Angle.FromDegrees(60), Ratio.One, new Ratio(50_000)).ToString());
        Assert.AreEqual("Scheme accent1", ColorSpec.FromScheme(SchemeColor.Accent1).ToString());
        Assert.AreEqual("System windowText", ColorSpec.FromSystem(SystemColor.WindowText).ToString());
        Assert.AreEqual("Scheme Accent1", ColorSpec.FromUnknownToken(ColorKind.Scheme, "Accent1").ToString());
        Assert.AreEqual("Unknown zzz", ColorSpec.FromUnknown("zzz").ToString());
    }

    [TestMethod]
    [Requirement("FR-CORE-130")]
    public void ColorKind_Members_AreTheSixModelsAndUnknown()
    {
        CollectionAssert.AreEqual(
            new[] { ColorKind.Srgb, ColorKind.ScRgb, ColorKind.Hsl, ColorKind.Scheme, ColorKind.System, ColorKind.Preset, ColorKind.Unknown },
            Enum.GetValues<ColorKind>());
    }
}
