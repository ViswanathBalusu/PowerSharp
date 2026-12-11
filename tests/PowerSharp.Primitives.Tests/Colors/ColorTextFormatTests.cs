// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Colors;

/// <summary>Color text forms (T04.04.04, FR-CORE-213): Hex6, Hex8, CssHex, CssRgb and Vml, invariant and allocation-free.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-213")]
public sealed class ColorTextFormatTests
{
    private static readonly ColorTextFormat[] s_formats = [ColorTextFormat.Hex6, ColorTextFormat.Hex8, ColorTextFormat.CssHex, ColorTextFormat.CssRgb, ColorTextFormat.Vml];

    private static ColorF Of(byte r, byte g, byte b, byte a)
    {
        return Quantization.ToColorF(new Rgba32(r, g, b, a));
    }

    private static string[] AllForms(ColorF color)
    {
        string[] forms = new string[s_formats.Length];
        for (int i = 0; i < s_formats.Length; i++)
        {
            forms[i] = ColorText.Format(color, s_formats[i]);
        }

        return forms;
    }

    [TestMethod]
    public void Format_OpaqueColor_WritesEveryForm()
    {
        ColorF color = Of(0x44, 0x72, 0xC4, 255);

        Assert.AreEqual("4472C4", ColorText.Format(color, ColorTextFormat.Hex6));
        Assert.AreEqual("4472C4FF", ColorText.Format(color, ColorTextFormat.Hex8));
        Assert.AreEqual("#4472c4", ColorText.Format(color, ColorTextFormat.CssHex));
        Assert.AreEqual("rgb(68 114 196 / 1)", ColorText.Format(color, ColorTextFormat.CssRgb));
        Assert.AreEqual("#4472c4", ColorText.Format(color, ColorTextFormat.Vml));
    }

    [TestMethod]
    public void Format_TranslucentColor_WritesAlphaWhereTheFormCarriesIt()
    {
        ColorF color = Of(0x44, 0x72, 0xC4, 128);

        Assert.AreEqual("4472C4", ColorText.Format(color, ColorTextFormat.Hex6));
        Assert.AreEqual("4472C480", ColorText.Format(color, ColorTextFormat.Hex8));
        Assert.AreEqual("#4472c480", ColorText.Format(color, ColorTextFormat.CssHex));
        Assert.AreEqual("rgb(68 114 196 / 0.502)", ColorText.Format(color, ColorTextFormat.CssRgb));
        Assert.AreEqual("#4472c4", ColorText.Format(color, ColorTextFormat.Vml));
    }

    [TestMethod]
    public void Format_HalfAlpha_UsesTheTieRuleOfTheQuantizer()
    {
        // 0.5 x 255 = 127.5 rounds away from zero to 0x80 (FR-CORE-198); the CSS alpha number stays 0.5.
        ColorF color = new(0f, 0f, 0f, 0.5f);

        Assert.AreEqual("00000080", ColorText.Format(color, ColorTextFormat.Hex8));
        Assert.AreEqual("#00000080", ColorText.Format(color, ColorTextFormat.CssHex));
        Assert.AreEqual("rgb(0 0 0 / 0.5)", ColorText.Format(color, ColorTextFormat.CssRgb));
    }

    [TestMethod]
    public void Format_ExtremeAlphas_WriteZeroAndOne()
    {
        ColorF transparent = new(1f, 1f, 1f, 0f);
        Assert.AreEqual("FFFFFF00", ColorText.Format(transparent, ColorTextFormat.Hex8));
        Assert.AreEqual("#ffffff00", ColorText.Format(transparent, ColorTextFormat.CssHex));
        Assert.AreEqual("rgb(255 255 255 / 0)", ColorText.Format(transparent, ColorTextFormat.CssRgb));

        ColorF opaque = new(1f, 1f, 1f, 1f);
        Assert.AreEqual("#ffffff", ColorText.Format(opaque, ColorTextFormat.CssHex));
        Assert.AreEqual("rgb(255 255 255 / 1)", ColorText.Format(opaque, ColorTextFormat.CssRgb));
    }

    [TestMethod]
    public void Format_AlphaThatQuantizesToOpaque_OmitsTheCssHexAlpha()
    {
        // 254.7 / 255 quantizes to 255, so the 8-bit color is opaque and #rrggbb is the honest form.
        ColorF almost = new(0f, 0f, 0f, 254.7f / 255f);

        Assert.AreEqual("#000000", ColorText.Format(almost, ColorTextFormat.CssHex));
        Assert.AreEqual("000000FF", ColorText.Format(almost, ColorTextFormat.Hex8));
    }

    [TestMethod]
    public void Format_ComponentsAreQuantizedWithTheSharedRule()
    {
        ColorF color = new(0.5f, 0.25f, 127.4f / 255f, 1f);
        var q = Quantization.ToRgba32(color);

        Assert.AreEqual(q.R.ToString("X2", CultureInfo.InvariantCulture) + q.G.ToString("X2", CultureInfo.InvariantCulture) + q.B.ToString("X2", CultureInfo.InvariantCulture), ColorText.Format(color, ColorTextFormat.Hex6));
        Assert.AreEqual("80407F", ColorText.Format(color, ColorTextFormat.Hex6));
        Assert.AreEqual("rgb(128 64 127 / 1)", ColorText.Format(color, ColorTextFormat.CssRgb));
    }

    [TestMethod]
    public void Format_OutOfRangeAndNaN_AreClampedLikeTheQuantizer()
    {
        ColorF wild = new(2f, -1f, float.NaN, float.PositiveInfinity);

        Assert.AreEqual("FF0000FF", ColorText.Format(wild, ColorTextFormat.Hex8));
        Assert.AreEqual("rgb(255 0 0 / 1)", ColorText.Format(wild, ColorTextFormat.CssRgb));
        Assert.AreEqual("rgb(0 0 0 / 0)", ColorText.Format(new ColorF(float.NaN, float.NaN, float.NaN, float.NaN), ColorTextFormat.CssRgb));
    }

    [TestMethod]
    public void Format_EveryByteValue_MatchesTheInvariantReference()
    {
        for (int v = 0; v < 256; v++)
        {
            byte b = (byte)v;
            ColorF color = Of(b, (byte)(255 - v), b, b);
            string upper = b.ToString("X2", CultureInfo.InvariantCulture);
            string upperInverse = ((byte)(255 - v)).ToString("X2", CultureInfo.InvariantCulture);
            string number = b.ToString(CultureInfo.InvariantCulture);
            string numberInverse = (255 - v).ToString(CultureInfo.InvariantCulture);

            Assert.AreEqual(upper + upperInverse + upper, ColorText.Format(color, ColorTextFormat.Hex6));
            Assert.AreEqual(upper + upperInverse + upper + upper, ColorText.Format(color, ColorTextFormat.Hex8));
            Assert.AreEqual(("#" + upper + upperInverse + upper).ToLowerInvariant(), ColorText.Format(color, ColorTextFormat.Vml));
            string cssHex = ("#" + upper + upperInverse + upper + (b == 255 ? string.Empty : upper)).ToLowerInvariant();
            Assert.AreEqual(cssHex, ColorText.Format(color, ColorTextFormat.CssHex));
            Assert.StartsWith("rgb(" + number + " " + numberInverse + " " + number + " / ", ColorText.Format(color, ColorTextFormat.CssRgb));
        }
    }

    [TestMethod]
    public void Format_CssRgbAlpha_ReadsBackToTheSameByteForEveryAlpha()
    {
        for (int a = 0; a < 256; a++)
        {
            string text = ColorText.Format(Of(10, 20, 30, (byte)a), ColorTextFormat.CssRgb);
            string number = text.Substring("rgb(10 20 30 / ".Length, text.Length - "rgb(10 20 30 / ".Length - 1);

            decimal parsed = decimal.Parse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            Assert.AreEqual(a, (int)Math.Round(parsed * 255m, MidpointRounding.AwayFromZero), text);
            Assert.IsFalse(number.EndsWith('0') && number.Contains('.'), "no trailing zeros: " + text);
            Assert.IsTrue(number.Length <= 5, text);
        }
    }

    // The test projects run with InvariantGlobalization, so tr-TR and the other named cultures only exist where the
    // platform has culture data; the hostile clones of the invariant culture (other digits, separators and signs) always run.
    private static List<CultureInfo> HostileCultures()
    {
        var hostile = new NumberFormatInfo
        {
            NegativeSign = "~",
            PositiveSign = "!",
            NumberDecimalSeparator = ",",
            NumberGroupSeparator = ".",
            PercentSymbol = "pct",
            PercentDecimalSeparator = ";",
            NativeDigits = ["٠", "١", "٢", "٣", "٤", "٥", "٦", "٧", "٨", "٩"],
            DigitSubstitution = DigitShapes.NativeNational,
        };
        var hostileCulture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostileCulture.NumberFormat = hostile;

        var cultures = new List<CultureInfo> { hostileCulture, CultureInfo.InvariantCulture };
        foreach (string name in new[] { "tr-TR", "de-DE", "ar-SA", "fa-IR", "hi-IN", "th-TH" })
        {
            try
            {
                cultures.Add(CultureInfo.GetCultureInfo(name));
            }
            catch (CultureNotFoundException)
            {
                // Invariant globalization has no culture data; the hostile clone above still runs.
            }
        }

        return cultures;
    }

    [TestMethod]
    public void Format_UnderCulturesWithOtherDigitsAndSeparators_IsInvariant()
    {
        ColorF[] colors = [Of(1, 2, 3, 255), Of(0x44, 0x72, 0xC4, 128), Of(255, 0, 99, 7), new ColorF(0.1f, 0.2f, 0.3f, 0.333f)];
        string[][] expected = [.. colors.Select(AllForms)];

        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUi = CultureInfo.CurrentUICulture;
        try
        {
            foreach (CultureInfo culture in HostileCultures())
            {
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
                for (int i = 0; i < colors.Length; i++)
                {
                    CollectionAssert.AreEqual(expected[i], AllForms(colors[i]), culture.Name);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUi;
        }
    }

    [TestMethod]
    public void Format_UnderTurkishAndHostileCultures_KeepsAsciiLettersAndDigits()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            ColorF color = Of(0xAB, 0xCD, 0xEF, 0x1A);
            foreach (CultureInfo culture in HostileCultures())
            {
                CultureInfo.CurrentCulture = culture;

                Assert.AreEqual("ABCDEF", ColorText.Format(color, ColorTextFormat.Hex6), culture.Name);
                Assert.AreEqual("ABCDEF1A", ColorText.Format(color, ColorTextFormat.Hex8), culture.Name);
                Assert.AreEqual("#abcdef1a", ColorText.Format(color, ColorTextFormat.CssHex), culture.Name);
                Assert.AreEqual("rgb(171 205 239 / 0.102)", ColorText.Format(color, ColorTextFormat.CssRgb), culture.Name);
                Assert.AreEqual("#abcdef", ColorText.Format(color, ColorTextFormat.Vml), culture.Name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void Format_OutputIsAscii()
    {
        foreach (string text in AllForms(Of(200, 100, 50, 25)))
        {
            Assert.IsTrue(text.All(static c => c < 128), text);
        }
    }

    [TestMethod]
    public void TryFormat_EveryFormat_MatchesFormatAndReportsTheLength()
    {
        ColorF[] colors = [Of(0x44, 0x72, 0xC4, 255), Of(0, 0, 0, 0), Of(255, 255, 255, 1), Of(7, 8, 9, 254), new ColorF(0.3f, 0.6f, 0.9f, 0.777f)];
        foreach (ColorF color in colors)
        {
            foreach (ColorTextFormat format in s_formats)
            {
                char[] buffer = new char[ColorText.MaxFormattedLength];
                Array.Fill(buffer, '#');
                string expected = ColorText.Format(color, format);

                Assert.IsTrue(ColorText.TryFormat(color, format, buffer, out int written));
                Assert.AreEqual(expected, new string(buffer, 0, written));
                Assert.IsTrue(buffer.AsSpan(written).IndexOfAnyExcept('#') < 0, "nothing is written past the reported length");
            }
        }
    }

    [TestMethod]
    public void TryFormat_LongestForm_FitsExactlyMaxFormattedLength()
    {
        // The longest text: rgb(255 255 255 / 0.999), three-decimal alpha.
        ColorF longest = new(1f, 1f, 1f, 0.999f);
        string text = ColorText.Format(longest, ColorTextFormat.CssRgb);

        Assert.AreEqual("rgb(255 255 255 / 0.999)", text);
        Assert.AreEqual(ColorText.MaxFormattedLength, text.Length);
        foreach (ColorTextFormat format in s_formats)
        {
            for (int a = 0; a < 256; a++)
            {
                Assert.IsLessThanOrEqualTo(ColorText.MaxFormattedLength, ColorText.Format(Of(255, 255, 255, (byte)a), format).Length);
            }
        }
    }

    [TestMethod]
    public void TryFormat_BufferTooSmall_ReturnsFalseAndWritesNothing()
    {
        ColorF color = Of(0x44, 0x72, 0xC4, 128);
        foreach (ColorTextFormat format in s_formats)
        {
            int length = ColorText.Format(color, format).Length;
            char[] small = new char[length - 1];
            Array.Fill(small, 'x');

            Assert.IsFalse(ColorText.TryFormat(color, format, small, out int written), format.ToString());
            Assert.AreEqual(0, written);
            Assert.IsTrue(small.All(static c => c == 'x'), "the destination is untouched");

            char[] exact = new char[length];
            Assert.IsTrue(ColorText.TryFormat(color, format, exact, out written));
            Assert.AreEqual(length, written);
        }

        Assert.IsFalse(ColorText.TryFormat(color, ColorTextFormat.Hex6, [], out int none));
        Assert.AreEqual(0, none);
    }

    [TestMethod]
    public void TryFormat_DoesNotAllocate()
    {
        ColorF color = Of(0x44, 0x72, 0xC4, 128);
        Span<char> buffer = stackalloc char[ColorText.MaxFormattedLength];
        foreach (ColorTextFormat format in s_formats)
        {
            ColorText.TryFormat(color, format, buffer, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            foreach (ColorTextFormat format in s_formats)
            {
                ColorText.TryFormat(color, format, buffer, out _);
            }
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void Format_UndefinedFormat_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorText.Format(default, (ColorTextFormat)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorText.TryFormat(default, (ColorTextFormat)(-1), new char[ColorText.MaxFormattedLength], out _));
    }
}
