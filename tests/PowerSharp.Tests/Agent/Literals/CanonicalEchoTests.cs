// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Literals;

/// <summary>Canonical literals read back to the value they came from (T04.10.03, FR-CORE-214, FR-CORE-328).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-214")]
[Requirement("FR-CORE-328")]
public sealed class CanonicalEchoTests
{
    private const int Count = 10_000;

    [TestMethod]
    public void RandomColors_DescribeThenParse_AreEqual()
    {
        var random = new Random(1);
        for (int i = 0; i < Count; i++)
        {
            ColorSpec spec = RandomColor(random);
            string text = ColorText.Describe(spec);

            Assert.IsTrue(ColorText.TryParse(text, out ColorSpec? parsed, out ColorLiteralError error), text + ": " + error);
            Assert.AreEqual(spec, parsed, text);
        }
    }

    [TestMethod]
    public void RandomUnits_EchoThenParse_AreEqual()
    {
        var random = new Random(2);
        for (int i = 0; i < Count; i++)
        {
            var length = new Length(random.NextInt64(-30_000_000_000, 30_000_000_000));
            var angle = new Angle(random.Next(int.MinValue, int.MaxValue));
            var ratio = new Ratio(random.Next(int.MinValue, int.MaxValue));

            Assert.IsTrue(UnitLiterals.TryParseLength(length.Emu.ToString(CultureInfo.InvariantCulture), out Length parsedLength, out _, out _));
            Assert.AreEqual(length, parsedLength);
            Assert.AreEqual(angle, Angle.Parse(angle.ToString(), CultureInfo.InvariantCulture));
            Assert.AreEqual(ratio, Ratio.Parse(ratio.ToString(), CultureInfo.InvariantCulture));
        }
    }

    private static Ratio Percent(Random random, int minimum, int maximum)
    {
        return new Ratio(random.Next(minimum, maximum + 1));
    }

    private static ColorSpec RandomColor(Random random)
    {
        ColorSpec color = random.Next(6) switch
        {
            0 => ColorSpec.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)),
            1 => ColorSpec.FromScheme((SchemeColor)random.Next((int)SchemeColor.Unknown)),
            2 => ColorSpec.FromSystem((SystemColor)random.Next((int)SystemColor.Unknown)),
            3 => ColorSpec.FromPreset(Enum.GetValues<PresetColor>().Where(c => c != PresetColor.Unknown).ElementAt(random.Next(100))),
            4 => ColorSpec.FromHsl(new Angle(random.Next(Angle.FullCircleUnits)), Percent(random, 0, Ratio.UnitsPerWhole), Percent(random, 0, Ratio.UnitsPerWhole)),
            _ => ColorSpec.FromScRgb(Percent(random, -100_000, 300_000), Percent(random, 0, 100_000), Percent(random, 0, 100_000)),
        };
        for (int count = random.Next(5); count > 0; count--)
        {
            var kind = (ColorTransformKind)random.Next((int)ColorTransformKind.InverseGamma + 1);
            int value = kind switch
            {
                ColorTransformKind.Hue => random.Next(Angle.FullCircleUnits),
                ColorTransformKind.HueOffset => random.Next(-Angle.FullCircleUnits, Angle.FullCircleUnits),
                _ => new ColorTransform(kind, 0).HasValue ? random.Next(Ratio.UnitsPerWhole + 1) : 0,
            };
            color = color.AddTransform(new ColorTransform(kind, value));
        }

        return color;
    }
}
