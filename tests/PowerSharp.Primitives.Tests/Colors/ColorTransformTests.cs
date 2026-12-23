// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorTransformTests
{
    // Kinds and element names in the schema order of EG_ColorTransform, written out independently of the code under test.
    private static readonly (ColorTransformKind Kind, string Name)[] s_schemaOrder =
    [
        (ColorTransformKind.Tint, "tint"),
        (ColorTransformKind.Shade, "shade"),
        (ColorTransformKind.Complement, "comp"),
        (ColorTransformKind.Inverse, "inv"),
        (ColorTransformKind.Gray, "gray"),
        (ColorTransformKind.Alpha, "alpha"),
        (ColorTransformKind.AlphaOffset, "alphaOff"),
        (ColorTransformKind.AlphaModulation, "alphaMod"),
        (ColorTransformKind.Hue, "hue"),
        (ColorTransformKind.HueOffset, "hueOff"),
        (ColorTransformKind.HueModulation, "hueMod"),
        (ColorTransformKind.Saturation, "sat"),
        (ColorTransformKind.SaturationOffset, "satOff"),
        (ColorTransformKind.SaturationModulation, "satMod"),
        (ColorTransformKind.Luminance, "lum"),
        (ColorTransformKind.LuminanceOffset, "lumOff"),
        (ColorTransformKind.LuminanceModulation, "lumMod"),
        (ColorTransformKind.Red, "red"),
        (ColorTransformKind.RedOffset, "redOff"),
        (ColorTransformKind.RedModulation, "redMod"),
        (ColorTransformKind.Green, "green"),
        (ColorTransformKind.GreenOffset, "greenOff"),
        (ColorTransformKind.GreenModulation, "greenMod"),
        (ColorTransformKind.Blue, "blue"),
        (ColorTransformKind.BlueOffset, "blueOff"),
        (ColorTransformKind.BlueModulation, "blueMod"),
        (ColorTransformKind.Gamma, "gamma"),
        (ColorTransformKind.InverseGamma, "invGamma"),
    ];

    private static readonly string[] s_notNames =
    [
        string.Empty,
        " ",
        "Tint",
        "TINT",
        "lummod",
        "LumMod",
        "lumMod ",
        " lumMod",
        "a:lumMod",
        "lumMo",
        "lumModd",
        "invgamma",
        "tint\0",
        "ｔint",
        "tínt",
        "alphaOffset",
        "luminance",
    ];

    // The range of the value of each kind with a value: the kind, its inclusive bounds in units, and how to create it.
    // The Func creates a transform from a number of units through the validating factory.
    private static IEnumerable<(ColorTransformKind Kind, long Min, long Max, Func<int, ColorTransform> Create)> RangedFactories()
    {
        yield return (ColorTransformKind.Tint, 0, 100_000, u => ColorTransform.Tint(new Ratio(u)));
        yield return (ColorTransformKind.Shade, 0, 100_000, u => ColorTransform.Shade(new Ratio(u)));
        yield return (ColorTransformKind.Alpha, 0, 100_000, u => ColorTransform.Alpha(new Ratio(u)));
        yield return (ColorTransformKind.AlphaOffset, -100_000, 100_000, u => ColorTransform.AlphaOffset(new Ratio(u)));
        yield return (ColorTransformKind.AlphaModulation, 0, int.MaxValue, u => ColorTransform.AlphaModulation(new Ratio(u)));
        yield return (ColorTransformKind.Hue, 0, 21_599_999, u => ColorTransform.Hue(new Angle(u)));
        yield return (ColorTransformKind.HueOffset, int.MinValue, int.MaxValue, u => ColorTransform.HueOffset(new Angle(u)));
        yield return (ColorTransformKind.HueModulation, 0, int.MaxValue, u => ColorTransform.HueModulation(new Ratio(u)));
        yield return (ColorTransformKind.Saturation, int.MinValue, int.MaxValue, u => ColorTransform.Saturation(new Ratio(u)));
        yield return (ColorTransformKind.SaturationOffset, int.MinValue, int.MaxValue, u => ColorTransform.SaturationOffset(new Ratio(u)));
        yield return (ColorTransformKind.SaturationModulation, int.MinValue, int.MaxValue, u => ColorTransform.SaturationModulation(new Ratio(u)));
        yield return (ColorTransformKind.Luminance, int.MinValue, int.MaxValue, u => ColorTransform.Luminance(new Ratio(u)));
        yield return (ColorTransformKind.LuminanceOffset, int.MinValue, int.MaxValue, u => ColorTransform.LuminanceOffset(new Ratio(u)));
        yield return (ColorTransformKind.LuminanceModulation, int.MinValue, int.MaxValue, u => ColorTransform.LuminanceModulation(new Ratio(u)));
        yield return (ColorTransformKind.Red, int.MinValue, int.MaxValue, u => ColorTransform.Red(new Ratio(u)));
        yield return (ColorTransformKind.RedOffset, int.MinValue, int.MaxValue, u => ColorTransform.RedOffset(new Ratio(u)));
        yield return (ColorTransformKind.RedModulation, int.MinValue, int.MaxValue, u => ColorTransform.RedModulation(new Ratio(u)));
        yield return (ColorTransformKind.Green, int.MinValue, int.MaxValue, u => ColorTransform.Green(new Ratio(u)));
        yield return (ColorTransformKind.GreenOffset, int.MinValue, int.MaxValue, u => ColorTransform.GreenOffset(new Ratio(u)));
        yield return (ColorTransformKind.GreenModulation, int.MinValue, int.MaxValue, u => ColorTransform.GreenModulation(new Ratio(u)));
        yield return (ColorTransformKind.Blue, int.MinValue, int.MaxValue, u => ColorTransform.Blue(new Ratio(u)));
        yield return (ColorTransformKind.BlueOffset, int.MinValue, int.MaxValue, u => ColorTransform.BlueOffset(new Ratio(u)));
        yield return (ColorTransformKind.BlueModulation, int.MinValue, int.MaxValue, u => ColorTransform.BlueModulation(new Ratio(u)));
    }

    private static ColorTransform[] Valueless()
    {
        return
        [
            ColorTransform.Complement(),
            ColorTransform.Inverse(),
            ColorTransform.Gray(),
            ColorTransform.Gamma(),
            ColorTransform.InverseGamma(),
        ];
    }

    [TestMethod]
    [Requirement("FR-CORE-160")]
    public void ColorTransformKind_Members_AreTheTwentyEightElementsInSchemaOrder()
    {
        ColorTransformKind[] members = Enum.GetValues<ColorTransformKind>();

        Assert.HasCount(28, members);
        Assert.HasCount(28, s_schemaOrder);
        for (int i = 0; i < s_schemaOrder.Length; i++)
        {
            Assert.AreEqual(i, (int)s_schemaOrder[i].Kind, s_schemaOrder[i].Name);
            Assert.AreEqual(s_schemaOrder[i].Kind, members[i], s_schemaOrder[i].Name);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-162")]
    public void ElementName_EveryKind_IsTheDrawingMlLocalName()
    {
        foreach ((ColorTransformKind kind, string name) in s_schemaOrder)
        {
            Assert.AreEqual(name, new ColorTransform(kind, 0).ElementName);
            Assert.AreSame(new ColorTransform(kind, 0).ElementName, new ColorTransform(kind, 5).ElementName);
        }

        Assert.HasCount(28, s_schemaOrder.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).ToArray());
        Assert.AreEqual("tint", ColorTransform.Tint(Ratio.One).ElementName);
        Assert.AreEqual("lumMod", ColorTransform.LuminanceModulation(Ratio.One).ElementName);
        Assert.AreEqual("invGamma", ColorTransform.InverseGamma().ElementName);
    }

    [TestMethod]
    [Requirement("FR-CORE-162")]
    public void TryGetKind_EveryName_FindsTheKindFromUtf16AndUtf8()
    {
        foreach ((ColorTransformKind kind, string name) in s_schemaOrder)
        {
            Assert.IsTrue(ColorTransform.TryGetKind(name.AsSpan(), out ColorTransformKind fromChars), name);
            Assert.AreEqual(kind, fromChars, name);
            Assert.IsTrue(ColorTransform.TryGetKind(Encoding.UTF8.GetBytes(name), out ColorTransformKind fromBytes), name);
            Assert.AreEqual(kind, fromBytes, name);

            // The lookup does not depend on where the name sits in a larger buffer.
            string padded = "xx" + name + "yy";
            Assert.IsTrue(ColorTransform.TryGetKind(padded.AsSpan(2, name.Length), out ColorTransformKind fromSlice), name);
            Assert.AreEqual(kind, fromSlice, name);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-162")]
    public void TryGetKind_NotAnElementNameOrWrongCase_ReturnsFalse()
    {
        foreach (string name in s_notNames)
        {
            Assert.IsFalse(ColorTransform.TryGetKind(name.AsSpan(), out ColorTransformKind fromChars), name);
            Assert.AreEqual(default, fromChars);
            Assert.IsFalse(ColorTransform.TryGetKind(Encoding.UTF8.GetBytes(name), out ColorTransformKind fromBytes), name);
            Assert.AreEqual(default, fromBytes);
        }

        foreach ((ColorTransformKind _, string name) in s_schemaOrder)
        {
            string upper = name.ToUpperInvariant();
            string capitalized = char.ToUpperInvariant(name[0]) + name[1..];
            foreach (string variant in new[] { upper, capitalized }.Where(variant => variant != name))
            {
                Assert.IsFalse(ColorTransform.TryGetKind(variant.AsSpan(), out _), variant);
                Assert.IsFalse(ColorTransform.TryGetKind(Encoding.UTF8.GetBytes(variant), out _), variant);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-162")]
    [Requirement("NFR-CORE-007")]
    public void TryGetKind_AndElementName_DoNotAllocate()
    {
        byte[] utf8LumMod = Encoding.UTF8.GetBytes("lumMod");
        byte[] utf8Missing = Encoding.UTF8.GetBytes("lummod");

        // Warm up so that JIT and static initialization are not measured.
        int mismatches = Exercise(utf8LumMod, utf8Missing);

        // The runtime recompiles hot methods while a busy process runs, which can charge bytes to one measurement; code that allocates does so in all of them.
        long allocated = long.MaxValue;
        for (int attempt = 0; attempt < 5 && allocated != 0; attempt++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                mismatches += Exercise(utf8LumMod, utf8Missing);
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(0, mismatches);
    }

    // Counts wrong results instead of asserting, because assertion helpers may box their arguments.
    private static int Exercise(ReadOnlySpan<byte> utf8LumMod, ReadOnlySpan<byte> utf8Missing)
    {
        int mismatches = 0;
        for (int i = 0; i < 28; i++)
        {
            var transform = new ColorTransform((ColorTransformKind)i, 0);
            mismatches += ColorTransform.TryGetKind(transform.ElementName.AsSpan(), out ColorTransformKind kind) && kind == transform.Kind ? 0 : 1;
            mismatches += transform.IsInSchemaRange ? 0 : 1;
            mismatches += transform.HasValue == (i is not (2 or 3 or 4 or 26 or 27)) ? 0 : 1;
        }

        mismatches += ColorTransform.TryGetKind(utf8LumMod, out ColorTransformKind lumMod) && lumMod == ColorTransformKind.LuminanceModulation ? 0 : 1;
        mismatches += ColorTransform.TryGetKind(utf8Missing, out _) ? 1 : 0;
        return mismatches;
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void Factories_ValuesAtTheBoundsOfTheSimpleType_AreAcceptedAndStoredAsUnits()
    {
        int checkedKinds = 0;
        foreach ((ColorTransformKind kind, long min, long max, Func<int, ColorTransform> create) in RangedFactories())
        {
            ColorTransform atMin = create((int)min);
            ColorTransform atMax = create((int)max);

            Assert.AreEqual(kind, atMin.Kind);
            Assert.AreEqual((int)min, atMin.Value, kind.ToString());
            Assert.AreEqual((int)max, atMax.Value, kind.ToString());
            Assert.IsTrue(atMin.IsInSchemaRange, kind.ToString());
            Assert.IsTrue(atMax.IsInSchemaRange, kind.ToString());
            Assert.IsTrue(atMin.HasValue, kind.ToString());
            checkedKinds++;
        }

        Assert.AreEqual(23, checkedKinds);
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void Factories_ValuesJustOutsideTheSimpleType_ThrowArgumentOutOfRangeException()
    {
        int bounded = 0;
        foreach ((ColorTransformKind kind, long min, long max, Func<int, ColorTransform> create) in RangedFactories())
        {
            if (min > int.MinValue)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => create((int)(min - 1)), kind + " below the minimum");
                bounded++;
            }

            if (max < int.MaxValue)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => create((int)(max + 1)), kind + " above the maximum");
                bounded++;
            }
        }

        // tint, shade and alpha (both sides), alphaOff (both), alphaMod and hueMod (below), hue (both).
        Assert.AreEqual((3 * 2) + 2 + 2 + 2, bounded);
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void Factories_ExceptionNamesTheValueParameter()
    {
        ArgumentOutOfRangeException tint = Assert.Throws<ArgumentOutOfRangeException>(() => ColorTransform.Tint(new Ratio(100_001)));
        ArgumentOutOfRangeException hue = Assert.Throws<ArgumentOutOfRangeException>(() => ColorTransform.Hue(Angle.FromDegrees(360)));

        Assert.AreEqual("value", tint.ParamName);
        Assert.AreEqual("value", hue.ParamName);
        Assert.Contains("tint", tint.Message);
        Assert.Contains("hue", hue.Message);
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void Factories_HueAngle_ExcludesAFullTurn()
    {
        Assert.AreEqual(0, ColorTransform.Hue(Angle.Zero).Value);
        Assert.AreEqual(21_599_999, ColorTransform.Hue(new Angle(21_599_999)).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTransform.Hue(new Angle(21_600_000)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorTransform.Hue(new Angle(-1)));
        Assert.AreEqual(-21_600_000, ColorTransform.HueOffset(new Angle(-21_600_000)).Value);
        Assert.AreEqual(43_200_000, ColorTransform.HueOffset(new Angle(43_200_000)).Value);
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void Factories_WithoutAValue_StoreZeroAndHaveNoValue()
    {
        ColorTransformKind[] expected =
        [
            ColorTransformKind.Complement,
            ColorTransformKind.Inverse,
            ColorTransformKind.Gray,
            ColorTransformKind.Gamma,
            ColorTransformKind.InverseGamma,
        ];

        ColorTransform[] transforms = Valueless();

        Assert.HasCount(5, transforms);
        for (int i = 0; i < transforms.Length; i++)
        {
            Assert.AreEqual(expected[i], transforms[i].Kind);
            Assert.AreEqual(0, transforms[i].Value);
            Assert.IsFalse(transforms[i].HasValue, transforms[i].ElementName);
            Assert.IsTrue(transforms[i].IsInSchemaRange, transforms[i].ElementName);
            Assert.AreEqual(Ratio.Zero, transforms[i].RatioValue);
            Assert.AreEqual(Angle.Zero, transforms[i].AngleValue);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void Constructor_AnyValue_IsStoredExactlyAndReportedByIsInSchemaRange()
    {
        var tooLarge = new ColorTransform(ColorTransformKind.Tint, 150_000);
        var negative = new ColorTransform(ColorTransformKind.Alpha, -1);
        var offsetBeyond = new ColorTransform(ColorTransformKind.AlphaOffset, 100_001);
        var offsetBelow = new ColorTransform(ColorTransformKind.AlphaOffset, -100_001);
        var negativeMod = new ColorTransform(ColorTransformKind.AlphaModulation, -1);
        var fullTurn = new ColorTransform(ColorTransformKind.Hue, 21_600_000);
        var negativeHue = new ColorTransform(ColorTransformKind.Hue, -60_000);
        var hugeSat = new ColorTransform(ColorTransformKind.SaturationOffset, int.MaxValue);
        var valueOnComp = new ColorTransform(ColorTransformKind.Complement, 7);
        var lumMod = new ColorTransform(ColorTransformKind.LuminanceModulation, 60_000);

        Assert.AreEqual(150_000, tooLarge.Value);
        Assert.IsFalse(tooLarge.IsInSchemaRange);
        Assert.IsFalse(negative.IsInSchemaRange);
        Assert.IsFalse(offsetBeyond.IsInSchemaRange);
        Assert.IsFalse(offsetBelow.IsInSchemaRange);
        Assert.IsFalse(negativeMod.IsInSchemaRange);
        Assert.IsFalse(fullTurn.IsInSchemaRange);
        Assert.IsFalse(negativeHue.IsInSchemaRange);
        Assert.IsTrue(hugeSat.IsInSchemaRange);
        Assert.AreEqual(int.MaxValue, hugeSat.Value);
        Assert.IsFalse(valueOnComp.IsInSchemaRange);
        Assert.AreEqual(7, valueOnComp.Value);
        Assert.IsTrue(lumMod.IsInSchemaRange);

        // Kinds with Int32 ranges accept every value, in every family.
        foreach ((ColorTransformKind kind, long min, long max, Func<int, ColorTransform> _) in RangedFactories().Where(entry => entry.Min == int.MinValue))
        {
            Assert.IsTrue(new ColorTransform(kind, int.MinValue).IsInSchemaRange, kind.ToString());
            Assert.IsTrue(new ColorTransform(kind, int.MaxValue).IsInSchemaRange, kind.ToString());
            Assert.AreEqual(int.MaxValue, max);
            Assert.AreEqual(int.MinValue, min);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void IsInSchemaRange_EveryKindAtItsBounds_MatchesTheSimpleType()
    {
        foreach ((ColorTransformKind kind, long min, long max, Func<int, ColorTransform> _) in RangedFactories())
        {
            Assert.IsTrue(new ColorTransform(kind, (int)min).IsInSchemaRange, kind + " at the minimum");
            Assert.IsTrue(new ColorTransform(kind, (int)max).IsInSchemaRange, kind + " at the maximum");
            if (min > int.MinValue)
            {
                Assert.IsFalse(new ColorTransform(kind, (int)(min - 1)).IsInSchemaRange, kind + " below the minimum");
            }

            if (max < int.MaxValue)
            {
                Assert.IsFalse(new ColorTransform(kind, (int)(max + 1)).IsInSchemaRange, kind + " above the maximum");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void UndefinedKind_HasNoNameAndIsNeverInRange()
    {
        foreach (ColorTransformKind kind in new[] { (ColorTransformKind)28, (ColorTransformKind)(-1), (ColorTransformKind)1000 })
        {
            var transform = new ColorTransform(kind, 0);

            Assert.AreEqual(string.Empty, transform.ElementName);
            Assert.IsFalse(transform.HasValue);
            Assert.IsFalse(transform.IsInSchemaRange);
            Assert.AreEqual(Ratio.Zero, transform.RatioValue);
            Assert.AreEqual(Angle.Zero, transform.AngleValue);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void RatioValueAndAngleValue_FollowTheUnitOfTheKind()
    {
        var tint = ColorTransform.Tint(Ratio.FromPercent(40));
        var hueOff = ColorTransform.HueOffset(Angle.FromDegrees(-90));
        var hue = ColorTransform.Hue(Angle.FromDegrees(120));
        var lumMod = ColorTransform.LuminanceModulation(Ratio.FromPercent(75));

        Assert.AreEqual(new Ratio(40_000), tint.RatioValue);
        Assert.AreEqual(Angle.Zero, tint.AngleValue);
        Assert.AreEqual(new Angle(-5_400_000), hueOff.AngleValue);
        Assert.AreEqual(Ratio.Zero, hueOff.RatioValue);
        Assert.AreEqual(Angle.FromDegrees(120), hue.AngleValue);
        Assert.AreEqual(new Ratio(75_000), lumMod.RatioValue);
        Assert.IsTrue(tint.HasValue);
        Assert.IsTrue(hue.HasValue);

        // A stored out-of-range value is still readable as a typed value.
        Assert.AreEqual(new Ratio(150_000), new ColorTransform(ColorTransformKind.Tint, 150_000).RatioValue);
        Assert.AreEqual(new Angle(21_600_000), new ColorTransform(ColorTransformKind.Hue, 21_600_000).AngleValue);
    }

    [TestMethod]
    [Requirement("FR-CORE-161")]
    public void HasValue_IsFalseOnlyForTheFiveKindsWithoutAttribute()
    {
        foreach ((ColorTransformKind kind, string name) in s_schemaOrder)
        {
            bool expected = kind is not (ColorTransformKind.Complement or ColorTransformKind.Inverse or ColorTransformKind.Gray or ColorTransformKind.Gamma or ColorTransformKind.InverseGamma);

            Assert.AreEqual(expected, new ColorTransform(kind, 0).HasValue, name);
        }
    }

    [TestMethod]
    [Requirement("FR-CORE-135")]
    public void Lighter_AppendsLuminanceModulationAndOffset()
    {
        var accent = ColorSpec.FromScheme(SchemeColor.Accent1);

        ColorSpec lighter = accent.Lighter(Ratio.FromPercent(40));

        Assert.IsEmpty(accent.Transforms);
        Assert.HasCount(2, lighter.Transforms);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceModulation, 60_000), lighter.Transforms[0]);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceOffset, 40_000), lighter.Transforms[1]);
        Assert.AreEqual(SchemeColor.Accent1, lighter.Scheme);
    }

    [TestMethod]
    [Requirement("FR-CORE-135")]
    public void Darker_AppendsLuminanceModulation()
    {
        var accent = ColorSpec.FromScheme(SchemeColor.Accent2);

        ColorSpec darker = accent.Darker(Ratio.FromPercent(25));

        Assert.IsEmpty(accent.Transforms);
        Assert.HasCount(1, darker.Transforms);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), darker.Transforms[0]);
    }

    [TestMethod]
    [Requirement("FR-CORE-135")]
    public void LighterAndDarker_ExistingTransformsAndOpaqueContent_StayInPlace()
    {
        ColorSpec original = ColorSpec.FromScheme(SchemeColor.Accent3)
            .WithTransforms([ColorTransform.Alpha(Ratio.FromPercent(50))])
            .WithOpaqueChildren([new OpaqueChild(1, "<x:y xmlns:x=\"urn:x\"/>")])
            .WithOpaqueAttributes([new OpaqueAttribute(0, null, "extra", "1")]);

        ColorSpec lighter = original.Lighter(Ratio.FromPercent(20));
        ColorSpec darker = original.Darker(Ratio.FromPercent(20));

        Assert.HasCount(3, lighter.Transforms);
        Assert.AreEqual(ColorTransformKind.Alpha, lighter.Transforms[0].Kind);
        Assert.AreEqual(ColorTransformKind.LuminanceModulation, lighter.Transforms[1].Kind);
        Assert.AreEqual(ColorTransformKind.LuminanceOffset, lighter.Transforms[2].Kind);
        Assert.HasCount(2, darker.Transforms);
        Assert.AreEqual(original.OpaqueChildren.Single(), lighter.OpaqueChildren.Single());
        Assert.AreEqual(original.OpaqueAttributes.Single(), darker.OpaqueAttributes.Single());
        Assert.HasCount(1, original.Transforms);
        Assert.AreEqual(lighter, original.Lighter(Ratio.FromPercent(20)));
        Assert.AreEqual(lighter, original.AddTransform(ColorTransform.LuminanceModulation(new Ratio(80_000))).AddTransform(ColorTransform.LuminanceOffset(new Ratio(20_000))));
    }

    [TestMethod]
    [Requirement("FR-CORE-135")]
    public void LighterAndDarker_AmountBounds_AreZeroToOneHundredPercent()
    {
        var accent = ColorSpec.FromScheme(SchemeColor.Accent4);

        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceModulation, 100_000), accent.Lighter(Ratio.Zero).Transforms[0]);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceOffset, 0), accent.Lighter(Ratio.Zero).Transforms[1]);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceModulation, 0), accent.Lighter(Ratio.One).Transforms[0]);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceOffset, 100_000), accent.Lighter(Ratio.One).Transforms[1]);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.LuminanceModulation, 0), accent.Darker(Ratio.One).Transforms[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => accent.Lighter(new Ratio(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => accent.Lighter(new Ratio(100_001)));
        Assert.Throws<ArgumentOutOfRangeException>(() => accent.Darker(new Ratio(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => accent.Darker(new Ratio(100_001)));
    }

    [TestMethod]
    [Requirement("FR-CORE-160")]
    public void ColorTransform_Equality_CoversKindAndValue()
    {
        Assert.AreEqual(ColorTransform.Tint(new Ratio(1)), new ColorTransform(ColorTransformKind.Tint, 1));
        Assert.AreNotEqual(ColorTransform.Tint(new Ratio(1)), new ColorTransform(ColorTransformKind.Shade, 1));
        Assert.AreNotEqual(ColorTransform.Tint(new Ratio(1)), new ColorTransform(ColorTransformKind.Tint, 2));
        Assert.AreEqual(ColorTransform.Gray(), default(ColorTransform) with { Kind = ColorTransformKind.Gray });
        Assert.AreEqual(ColorTransform.Tint(new Ratio(1)).GetHashCode(), new ColorTransform(ColorTransformKind.Tint, 1).GetHashCode());
    }
}
