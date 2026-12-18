// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary>
/// Tests of the checks that the options of every web exporter share (T30.01.01, IR-WEB-002): each range at and just beyond its bounds, the
/// path rule, the slide number format rule, the size of a stylesheet and the language tag. Every refusal is a plain
/// <see cref="ArgumentException"/> that names the property.
/// </summary>
/// <remarks>The bounds are the numbers of IR-WEB-002 written out in the data rows, not read from the constants of the class under test.</remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-WEB-002")]
public sealed class WebOptionsValidationTests
{
    private const string Property = "TheProperty";

    private const int OneMebibyte = 1024 * 1024;

    private static ArgumentException Refused(Action check)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(check);
        Assert.AreEqual(Property, exception.ParamName, "The exception names the property.");
        return exception;
    }

    // ------------------------------------------------------------------ ranges

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(90)]
    [DataRow(100)]
    public void JpegQuality_InsideOneToHundred_IsAccepted(int value)
    {
        WebOptionsValidation.RequireJpegQuality(value, Property);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(101)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void JpegQuality_Outside_IsRefusedWithTheValue(int value)
    {
        ArgumentException exception = Refused(() => WebOptionsValidation.RequireJpegQuality(value, Property));

        Assert.Contains(value.ToString(CultureInfo.InvariantCulture), exception.Message);
        Assert.Contains("1 to 100", exception.Message);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(36f)]
    [DataRow(150f)]
    [DataRow(2400f)]
    public void SufficientResolution_NullOrInside_IsAccepted(float? value)
    {
        WebOptionsValidation.RequireSufficientResolution(value, Property);
    }

    [TestMethod]
    [DataRow(35.99f)]
    [DataRow(0f)]
    [DataRow(-150f)]
    [DataRow(2400.01f)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    [DataRow(float.NaN)]
    public void SufficientResolution_Outside_IsRefused(float value)
    {
        _ = Refused(() => WebOptionsValidation.RequireSufficientResolution(value, Property));
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(1L)]
    [DataRow(10L * 1024 * 1024)]
    [DataRow(2L * 1024 * 1024 * 1024)]
    public void MaxEmbeddedBytes_ZeroToTwoGibiBytes_IsAccepted(long value)
    {
        WebOptionsValidation.RequireMaxEmbeddedBytes(value, Property);
    }

    [TestMethod]
    [DataRow(-1L)]
    [DataRow((2L * 1024 * 1024 * 1024) + 1)]
    [DataRow(long.MaxValue)]
    [DataRow(long.MinValue)]
    public void MaxEmbeddedBytes_Outside_IsRefused(long value)
    {
        _ = Refused(() => WebOptionsValidation.RequireMaxEmbeddedBytes(value, Property));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(25)]
    [DataRow(50)]
    public void GifTransitionRate_OneToFifty_IsAccepted(int value)
    {
        WebOptionsValidation.RequireGifTransitionRate(value, Property);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(51)]
    [DataRow(-5)]
    public void GifTransitionRate_Outside_IsRefused(int value)
    {
        _ = Refused(() => WebOptionsValidation.RequireGifTransitionRate(value, Property));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(30)]
    [DataRow(120)]
    public void FrameRate_OneToHundredTwenty_IsAccepted(int value)
    {
        WebOptionsValidation.RequireFrameRate(value, Property);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(121)]
    [DataRow(-30)]
    public void FrameRate_Outside_IsRefused(int value)
    {
        _ = Refused(() => WebOptionsValidation.RequireFrameRate(value, Property));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(100_000)]
    [DataRow(1_000_000)]
    public void MaxFrames_OneToOneMillion_IsAccepted(int value)
    {
        WebOptionsValidation.RequireMaxFrames(value, Property);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1_000_001)]
    [DataRow(-1)]
    [DataRow(int.MaxValue)]
    public void MaxFrames_Outside_IsRefused(int value)
    {
        _ = Refused(() => WebOptionsValidation.RequireMaxFrames(value, Property));
    }

    // ------------------------------------------------------------------ paths

    [TestMethod]
    [DataRow("index.html")]
    [DataRow("slides/slide-1.svg")]
    [DataRow("a/b/c.d.e")]
    [DataRow("Ünïcode/名前.html")]
    public void RelativePath_OfAValidFileName_IsAccepted(string path)
    {
        WebOptionsValidation.RequireRelativePath(path, Property);
        WebOptionsValidation.RequireOptionalRelativePath(path, Property);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/index.html")]
    [DataRow("a/../b.html")]
    [DataRow("..")]
    [DataRow("a//b.html")]
    [DataRow("a/")]
    [DataRow("a\\b.html")]
    [DataRow("c:/x.html")]
    [DataRow("a?.html")]
    [DataRow("NUL.html")]
    [DataRow("name.")]
    [DataRow("tab\there.html")]
    public void RelativePath_BreakingTheRulesOfTheExportPathValidator_IsRefusedWithoutRepeatingThePath(string path)
    {
        ArgumentException exception = Refused(() => WebOptionsValidation.RequireRelativePath(path, Property));

        Assert.StartsWith("The value is not a relative export path", exception.Message);
        if (path.Length > 2)
        {
            Assert.DoesNotContain(path, exception.Message);
        }

        _ = Refused(() => WebOptionsValidation.RequireOptionalRelativePath(path, Property));
    }

    [TestMethod]
    public void RelativePath_Null_IsRefusedWhenRequiredAndAcceptedWhenOptional()
    {
        _ = Refused(() => WebOptionsValidation.RequireRelativePath(null, Property));
        WebOptionsValidation.RequireOptionalRelativePath(null, Property);
    }

    // ------------------------------------------------------------------ slide number format

    [TestMethod]
    [DataRow("")]
    [DataRow("Slide")]
    [DataRow("Slide {0}")]
    [DataRow("{0} / {1}")]
    [DataRow("{1} slides, this is {0}")]
    [DataRow("{1}")]
    [DataRow("{{0}}")]
    [DataRow("{{ {0} }}")]
    [DataRow("{{{0}}}")]
    [DataRow("100%")]
    public void SlideNumberFormat_WithAtMostOneOfEachPlaceholder_IsAccepted(string format)
    {
        WebOptionsValidation.RequireSlideNumberFormat(format, Property);
    }

    [TestMethod]
    [DataRow("{0} {0}")]
    [DataRow("{1}{1}")]
    [DataRow("{0}{1}{0}")]
    [DataRow("{2}")]
    [DataRow("{0:D3}")]
    [DataRow("{0,5}")]
    [DataRow("{ 0}")]
    [DataRow("{}")]
    [DataRow("{")]
    [DataRow("}")]
    [DataRow("{0")]
    [DataRow("Slide {")]
    [DataRow("{{{")]
    [DataRow("}}}")]
    [DataRow("a } b")]
    [DataRow("{name}")]
    public void SlideNumberFormat_WithARepeatedOtherOrBrokenPlaceholder_IsRefused(string format)
    {
        _ = Refused(() => WebOptionsValidation.RequireSlideNumberFormat(format, Property));
    }

    [TestMethod]
    public void SlideNumberFormat_Length_IsLimitedTo64Characters()
    {
        WebOptionsValidation.RequireSlideNumberFormat(new string('x', 61) + "{0}", Property); // 64 characters.
        WebOptionsValidation.RequireSlideNumberFormat(new string('x', 64), Property);
        _ = Refused(() => WebOptionsValidation.RequireSlideNumberFormat(new string('x', 65), Property));
        _ = Refused(() => WebOptionsValidation.RequireSlideNumberFormat(null, Property));
    }

    // ------------------------------------------------------------------ stylesheet

    [TestMethod]
    public void Css_NullEmptyAndUpToOneMebibyteOfUtf8_IsAccepted()
    {
        WebOptionsValidation.RequireCss(null, Property);
        WebOptionsValidation.RequireCss(string.Empty, Property);
        WebOptionsValidation.RequireCss(new string('a', OneMebibyte), Property);
        WebOptionsValidation.RequireCss(new string('\u20AC', OneMebibyte / 3), Property); // 3 bytes each: 1,048,575 bytes.
        WebOptionsValidation.RequireCss(string.Concat(Enumerable.Repeat("\U0001F600", OneMebibyte / 4)), Property); // 4 bytes each: exactly 1 MiB.
    }

    [TestMethod]
    public void Css_BeyondOneMebibyteOfUtf8_IsRefused()
    {
        _ = Refused(() => WebOptionsValidation.RequireCss(new string('a', OneMebibyte + 1), Property));
        _ = Refused(() => WebOptionsValidation.RequireCss(new string('\u20AC', (OneMebibyte / 3) + 1), Property)); // 1,048,578 bytes in 349,526 characters.
        _ = Refused(() => WebOptionsValidation.RequireCss(string.Concat(Enumerable.Repeat("\U0001F600", (OneMebibyte / 4) + 1)), Property));
    }

    // ------------------------------------------------------------------ language

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("en")]
    [DataRow("en-US")]
    [DataRow("zh-Hant-TW")]
    [DataRow("de-CH-1901")]
    [DataRow("sl-rozaj-biske")]
    [DataRow("x-private")]
    [DataRow("EN-us")]
    public void Language_NullEmptyOrWellFormed_IsAccepted(string? tag)
    {
        WebOptionsValidation.RequireLanguage(tag, Property);
    }

    [TestMethod]
    [DataRow("en_US")]
    [DataRow("e")]
    [DataRow("123")]
    [DataRow("en-")]
    [DataRow("-en")]
    [DataRow("a b")]
    [DataRow("en-US-")]
    [DataRow("toolonglanguagesubtag")]
    public void Language_NotWellFormed_IsRefused(string tag)
    {
        _ = Refused(() => WebOptionsValidation.RequireLanguage(tag, Property));
    }

    // ------------------------------------------------------------------ enumerations

    [TestMethod]
    public void Defined_AMemberIsAcceptedAndAnythingElseRefused()
    {
        WebOptionsValidation.RequireDefined(DayOfWeek.Saturday, Property);
        ArgumentException exception = Refused(() => WebOptionsValidation.RequireDefined((DayOfWeek)99, Property));

        Assert.Contains("DayOfWeek", exception.Message);
    }

    [TestMethod]
    public void Refusals_NameTheirPropertyWhateverItIs()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => WebOptionsValidation.RequireMaxFrames(0, "MaxFrames"));

        Assert.AreEqual("MaxFrames", exception.ParamName);
        Assert.Contains("MaxFrames", exception.Message);
    }
}
