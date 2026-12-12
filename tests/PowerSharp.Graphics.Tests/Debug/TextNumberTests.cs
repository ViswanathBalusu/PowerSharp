// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Debug;

// The number form of docs/formats/psdl-text.md section 3 (FR-DLS-091): the table of the document, the integer-only algorithm against a
// literal transcription of the document's steps in 128-bit arithmetic, and properties over many floats.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-091")]
[Requirement("FR-DLS-090")]
public sealed class TextNumberTests
{
    // ------------------------------------------------------------------ the table of the document

    [TestMethod]
    [DataRow(0f, "0")]
    [DataRow(-0f, "0")]
    [DataRow(0.00001f, "0")]
    [DataRow(1f, "1")]
    [DataRow(-12f, "-12")]
    [DataRow(960f, "960")]
    [DataRow(0.5f, "0.5")]
    [DataRow(10.25f, "10.25")]
    [DataRow(0.1f, "0.1")]
    [DataRow(1f / 3f, "0.3333")]
    [DataRow(1f / 4096f, "0.0002")]
    [DataRow(0.7853982f, "0.7854")]
    [DataRow(-0.00005f, "0")]
    [DataRow(3000.123f, "3000.123")]
    [DataRow(14.4f, "14.4")]
    [DataRow(0.9f, "0.9")]
    [DataRow(-0.75f, "-0.75")]
    [DataRow(0.05f, "0.05")]
    [DataRow(0.0002f, "0.0002")]
    [DataRow(0.2f, "0.2")]
    public void Write_TheTableOfTheDocument(float value, string expected)
    {
        Assert.AreEqual(expected, PsdlNumber.ToText(value));
    }

    [TestMethod]
    public void Write_MinusZeroAndTinyValuesAreZero()
    {
        Assert.AreEqual("0", PsdlNumber.ToText(BitConverter.Int32BitsToSingle(unchecked((int)0x80000000))));
        Assert.AreEqual("0", PsdlNumber.ToText(float.Epsilon));
        Assert.AreEqual("0", PsdlNumber.ToText(-float.Epsilon));
        Assert.AreEqual("0", PsdlNumber.ToText(1f / 8192f), "A tie at 0.5 step rounds to the even step 0.");
        Assert.AreEqual("0.0007", PsdlNumber.ToText(3f / 4096f));
        Assert.AreEqual("0.0005", PsdlNumber.ToText(3f / 8192f * 1.3333f), "Not a tie: 0.5 step plus a little.");
    }

    [TestMethod]
    public void Write_TiesGoToTheEvenStep()
    {
        // (2n + 1) / 8192 is exactly half a step above n / 4096: n = 0 (even) stays, n = 1 (odd) goes up to 2.
        Assert.AreEqual(0L, PsdlNumber.Steps(1f / 8192f));
        Assert.AreEqual(2L, PsdlNumber.Steps(3f / 8192f));
        Assert.AreEqual(2L, PsdlNumber.Steps(5f / 8192f));
        Assert.AreEqual(-2L, PsdlNumber.Steps(-3f / 8192f));
        Assert.AreEqual(0L, PsdlNumber.Steps(-1f / 8192f));
    }

    [TestMethod]
    public void Write_IsIntegerOnlyForIntegers()
    {
        for (int value = -5000; value <= 5000; value += 7)
        {
            Assert.AreEqual(value.ToString(CultureInfo.InvariantCulture), PsdlNumber.ToText(value));
        }

        Assert.AreEqual("2147483520", PsdlNumber.ToText(2147483520f));
        Assert.AreEqual("-1073741824", PsdlNumber.ToText(-1073741824f));
    }

    [TestMethod]
    public void Write_ValuesOf2To31AndMoreUseTheShortestRoundTripForm()
    {
        Assert.AreEqual(2147483648f.ToString("R", CultureInfo.InvariantCulture), PsdlNumber.ToText(2147483648f));
        Assert.AreEqual("3.4028235E+38", PsdlNumber.ToText(float.MaxValue));
        Assert.AreEqual("-3.4028235E+38", PsdlNumber.ToText(float.MinValue));
        Assert.AreEqual("Infinity", PsdlNumber.ToText(float.PositiveInfinity));
        Assert.AreEqual("NaN", PsdlNumber.ToText(float.NaN));
    }

    [TestMethod]
    public void SameNumber_ComparesAtTheResolutionOfTheText()
    {
        Assert.IsTrue(PsdlNumber.SameNumber(0f, -0f));
        Assert.IsTrue(PsdlNumber.SameNumber(10f, 10.00001f));
        Assert.IsFalse(PsdlNumber.SameNumber(10f, 10.0003f));
        Assert.IsTrue(PsdlNumber.IsWhole(1.00001f, 1));
        Assert.IsFalse(PsdlNumber.IsWhole(1.001f, 1));
        Assert.IsTrue(PsdlNumber.SameNumber(float.PositiveInfinity, float.PositiveInfinity));
        Assert.IsFalse(PsdlNumber.SameNumber(float.PositiveInfinity, float.MaxValue));
    }

    // ------------------------------------------------------------------ against the document's own steps

    [TestMethod]
    public void Write_AgreesWithTheDocumentAlgorithmInUInt128()
    {
        Random random = new(4096);
        for (int i = 0; i < 200_000; i++)
        {
            float value = RandomFloat(random, i);
            Assert.AreEqual(Reference(value), PsdlNumber.ToText(value), $"value bits 0x{BitConverter.SingleToInt32Bits(value):X8}");
        }
    }

    [TestMethod]
    public void Write_AgreesWithTheDocumentAlgorithmOnEveryStepNearZero()
    {
        // Every n / 4096 for |n| <= 20000, the value itself and a neighbour on each side: the exact and the near-tie cases.
        for (int n = -20000; n <= 20000; n++)
        {
            float exact = n / 4096f;
            Assert.AreEqual(Reference(exact), PsdlNumber.ToText(exact), $"n = {n}");
            float above = MathF.BitIncrement(exact);
            Assert.AreEqual(Reference(above), PsdlNumber.ToText(above), $"n = {n} + 1 ulp");
            float below = MathF.BitDecrement(exact);
            Assert.AreEqual(Reference(below), PsdlNumber.ToText(below), $"n = {n} - 1 ulp");
            float tie = ((2 * n) + 1) / 8192f;
            Assert.AreEqual(Reference(tie), PsdlNumber.ToText(tie), $"tie above n = {n}");
        }
    }

    // ------------------------------------------------------------------ properties

    [TestMethod]
    public void Write_ReadsBackToTheSameStepAndHasNoTrailingZeroOrExponent()
    {
        Random random = new(7);
        for (int i = 0; i < 100_000; i++)
        {
            float value = RandomFloat(random, i);
            if (Math.Abs((double)value) >= 2147483648.0)
            {
                continue;
            }

            string text = PsdlNumber.ToText(value);
            long steps = (long)Math.Round((double)value * 4096.0, MidpointRounding.ToEven);
            double parsed = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            Assert.AreEqual(steps, (long)Math.Round(parsed * 4096.0, MidpointRounding.ToEven), $"{text} must read back as the step of {value:R}.");
            Assert.IsFalse(text.Contains('E', StringComparison.Ordinal) || text.Contains('e', StringComparison.Ordinal), text);
            Assert.IsFalse(text.StartsWith('+'), text);
            Assert.IsFalse(text.EndsWith('.'), text);
            Assert.AreNotEqual("-0", text);
            Assert.IsFalse(text.Contains('.', StringComparison.Ordinal) && text.EndsWith('0'), $"{text} has a trailing zero.");
            Assert.IsTrue(text.Length <= PsdlNumber.MaxPlainLength, text);
        }
    }

    [TestMethod]
    public void Write_IsTheShortestDecimalThatReadsBack()
    {
        Random random = new(11);
        for (int i = 0; i < 50_000; i++)
        {
            float value = (float)(((random.NextDouble() * 2.0) - 1.0) * Math.Pow(10.0, random.Next(-1, 6)));
            string text = PsdlNumber.ToText(value);
            int point = text.IndexOf('.', StringComparison.Ordinal);
            if (point < 0)
            {
                continue;
            }

            int decimals = text.Length - point - 1;
            long steps = (long)Math.Round((double)value * 4096.0, MidpointRounding.ToEven);
            decimal exact = decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            decimal scale = (decimal)Math.Pow(10.0, decimals - 1);
            decimal floor = Math.Floor(exact * scale) / scale;
            decimal ceiling = Math.Ceiling(exact * scale) / scale;
            Assert.AreNotEqual(steps, ReadStep(floor), $"{text} is not the shortest: {floor} reads back too.");
            Assert.AreNotEqual(steps, ReadStep(ceiling), $"{text} is not the shortest: {ceiling} reads back too.");
        }
    }

    [TestMethod]
    public void Write_NeverNeedsMoreThanFourDecimals()
    {
        for (int n = -40000; n <= 40000; n++)
        {
            string text = PsdlNumber.ToText(n / 4096f);
            int point = text.IndexOf('.', StringComparison.Ordinal);
            Assert.IsTrue(point < 0 || text.Length - point - 1 <= 4, text);
        }
    }

    [TestMethod]
    public void Write_DoesNotDependOnTheCurrentCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            string[] names = ["de-DE", "ar-SA", "fa-IR", "fr-FR", "sv-SE"];
            foreach (string name in names)
            {
                CultureInfo culture;
                try
                {
                    culture = CultureInfo.GetCultureInfo(name);
                }
                catch (CultureNotFoundException)
                {
                    continue;
                }

                CultureInfo.CurrentCulture = culture;
                Assert.AreEqual("-1234.5678", PsdlNumber.ToText(-1234.5678f), name);
                Assert.AreEqual("0.3333", PsdlNumber.ToText(1f / 3f), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ------------------------------------------------------------------ the enumeration names

    [TestMethod]
    public void EnumNames_AreTheMemberNamesOfEveryDefinedValue()
    {
        AssertNames<PageKind>(PsdlNames.Of);
        AssertNames<FillRule>(PsdlNames.Of);
        AssertNames<StrokeCap>(PsdlNames.Of);
        AssertNames<StrokeJoin>(PsdlNames.Of);
        AssertNames<ExtendMode>(PsdlNames.Of);
        AssertNames<GradientSpace>(PsdlNames.Of);
        AssertNames<AlphaInterpolation>(PsdlNames.Of);
        AssertNames<ImageTileMode>(PsdlNames.Of);
        AssertNames<ImageAlignment>(PsdlNames.Of);
        AssertNames<EffectAlignment>(PsdlNames.Of);
        AssertNames<ImageInterpolation>(PsdlNames.Of);
        AssertNames<ImageFormat>(PsdlNames.Of);
        AssertNames<ImageColorSpace>(PsdlNames.Of);
        AssertNames<BlendMode>(PsdlNames.Of);
        AssertNames<CompositeOperator>(PsdlNames.Of);
        AssertNames<ArtifactKind>(PsdlNames.Of);
        AssertNames<StructureRole>(PsdlNames.Of);
        AssertNames<GlyphOrientation>(PsdlNames.Of);
        AssertNames<FontFaceStyle>(PsdlNames.Of);
        AssertNames<FontFaceStretch>(PsdlNames.Of);
    }

    [TestMethod]
    public void EnumNames_RejectAValueThatIsNotDefined()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => PsdlNames.Of((BlendMode)99));
        Assert.ThrowsExactly<InvalidOperationException>(() => PsdlNames.Of((CompositeOperator)99));
        Assert.ThrowsExactly<InvalidOperationException>(() => PsdlNames.Of((FontFaceStretch)0));
        Assert.ThrowsExactly<InvalidOperationException>(() => PsdlNames.Of((FillRule)(-1)));
    }

    private static void AssertNames<T>(Func<T, string> name)
        where T : struct, Enum
    {
        foreach (T value in Enum.GetValues<T>())
        {
            Assert.AreEqual(value.ToString(), name(value), typeof(T).Name);
        }
    }

    // ------------------------------------------------------------------ helpers

    private static long ReadStep(decimal value)
    {
        return (long)Math.Round((double)value * 4096.0, MidpointRounding.ToEven);
    }

    // A mix of magnitudes: small fractions, page-sized values, whole numbers, steps and random bit patterns below 2^31.
    private static float RandomFloat(Random random, int index)
    {
        switch (index % 6)
        {
            case 0:
                return (float)((random.NextDouble() * 2.0) - 1.0);
            case 1:
                return (float)(((random.NextDouble() * 2.0) - 1.0) * 1000.0);
            case 2:
                return random.Next(-100000, 100000);
            case 3:
                return random.Next(-50000, 50000) / 4096f;
            case 4:
                return (float)(((random.NextDouble() * 2.0) - 1.0) * Math.Pow(10.0, random.Next(-6, 10)));
            default:
                return BitConverter.Int32BitsToSingle(random.Next(int.MinValue, int.MaxValue)) is float f && float.IsFinite(f) ? f : 0.25f;
        }
    }

    // The steps of section 3, transcribed literally with 128-bit integers: k from 0 to 12, P nearest to m * 10^k / 4096.
    private static string Reference(float x)
    {
        double d = x;
        if (!(Math.Abs(d) < 2147483648.0))
        {
            return x.ToString("R", CultureInfo.InvariantCulture);
        }

        long n = (long)Math.Round(d * 4096.0, MidpointRounding.ToEven);
        if (n == 0)
        {
            return "0";
        }

        var m = (UInt128)Math.Abs(n);
        for (int k = 0; k <= 12; k++)
        {
            var power = (UInt128)BigInteger.Pow(10, k);
            UInt128 p = ((2 * m * power) + 4096) / 8192;
            UInt128 scaled = p * 4096;
            UInt128 target = m * power;
            UInt128 difference = scaled >= target ? scaled - target : target - scaled;
            if (2 * difference < power)
            {
                string digits = p.ToString(CultureInfo.InvariantCulture);
                string text;
                if (k == 0)
                {
                    text = digits;
                }
                else
                {
                    digits = digits.PadLeft(k + 1, '0');
                    text = digits[..^k] + "." + digits[^k..];
                    text = text.TrimEnd('0');
                }

                return n < 0 ? "-" + text : text;
            }
        }

        throw new InvalidOperationException("k = 12 always stops.");
    }
}
