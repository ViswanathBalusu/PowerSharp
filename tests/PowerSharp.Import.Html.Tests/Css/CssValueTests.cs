// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Css;

/// <summary>
/// Tests of <see cref="CssLengths"/>, <see cref="CssColors"/>, <see cref="FontSizes"/> and <see cref="CssValueDiagnostics"/> (T31.24.06, FR-IMP-353, FR-IMP-355 to
/// FR-IMP-357). Values come through the real tokenizer and declaration parser. The expected lengths follow from the unit table of CSS Values and Units Level 4
/// (1in = 2.54cm = 96px = 72pt = 6pc, 1Q = 1/40cm); the expected colors are the published values of the specifications (red in lab(), lch(), oklab() and oklch(), the
/// pageant maroon example of CSS Color 4, the named colors of <see cref="System.Drawing.Color"/>) or were computed with a separate script (numpy, written from the
/// formulas of CSS Color Level 4 section 17) at inputs away from a rounding boundary.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-353")]
[Requirement("FR-IMP-355")]
[Requirement("FR-IMP-356")]
[Requirement("FR-IMP-357")]
public sealed class CssValueTests
{
    private const double Delta = 1e-9;

    private static IReadOnlyList<CssToken> Tokens(string value)
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, CancellationToken.None);
        var parser = new DeclarationParser(HtmlImportLimits.Default, guard, null, new HashSet<string> { "x" });
        CssDeclarationList list = parser.Parse("x:" + value);
        Assert.AreEqual(1, list.Declarations.Count, "The value '" + value + "' did not parse as one declaration.");
        return list.Declarations[0].Value;
    }

    private static CssLengthContext Element(double fontSize = 14, double root = 12, double? percent = 200, double? width = null, double? height = null)
    {
        return CssLengthContext.ForElement(fontSize, root, percent, width, height);
    }

    // ------------------------------------------------------------------ lengths

    [TestMethod]
    [DataRow("12pt", 12.0)]
    [DataRow("16px", 12.0)]
    [DataRow("10PX", 7.5)]
    [DataRow("1in", 72.0)]
    [DataRow("1pc", 12.0)]
    [DataRow("2.54cm", 72.0)]
    [DataRow("25.4mm", 72.0)]
    [DataRow("101.6Q", 72.0)]
    [DataRow("40q", 28.346456692913385)]
    [DataRow("1cm", 28.346456692913385)]
    [DataRow("1mm", 2.8346456692913386)]
    [DataRow("0", 0.0)]
    [DataRow("+0", 0.0)]
    [DataRow("0.5in", 36.0)]
    [DataRow("1e2pt", 100.0)]
    public void Length_AbsoluteUnits_ConvertByTheTable(string text, double expected)
    {
        CssValueStatus status = CssLengths.TryParse(Tokens(text), Element(), allowNegative: true, out double points);

        Assert.AreEqual(CssValueStatus.Valid, status);
        Assert.AreEqual(expected, points, Delta);
    }

    [TestMethod]
    [DataRow("2em", 28.0)]
    [DataRow("1.5rem", 18.0)]
    [DataRow("50%", 100.0)]
    [DataRow("2ex", 14.0)]
    [DataRow("4ch", 28.0)]
    [DataRow("1rex", 6.0)]
    [DataRow("2rch", 12.0)]
    [DataRow("1ic", 14.0)]
    [DataRow("1ric", 12.0)]
    public void Length_RelativeUnits_UseTheElementAndTheBaseSize(string text, double expected)
    {
        // The element is 14 pt, the base size 12 pt and 100% is 200 pt.
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens(text), Element(), allowNegative: true, out double points));
        Assert.AreEqual(expected, points, Delta);
    }

    [TestMethod]
    public void Length_FontSizeContext_RefersEmAndPercentToTheParent()
    {
        var context = CssLengthContext.ForFontSize(parentFontSizePoints: 10, rootFontSizePoints: 12);

        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("2em"), context, allowNegative: false, out double em));
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("150%"), context, allowNegative: false, out double percent));
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("1rem"), context, allowNegative: false, out double rem));
        Assert.AreEqual(20.0, em, Delta);
        Assert.AreEqual(15.0, percent, Delta);
        Assert.AreEqual(12.0, rem, Delta);
    }

    [TestMethod]
    [DataRow("10vw", 72.0)]
    [DataRow("10vh", 54.0)]
    [DataRow("10vmin", 54.0)]
    [DataRow("10vmax", 72.0)]
    [DataRow("10vi", 72.0)]
    [DataRow("10vb", 54.0)]
    [DataRow("50svw", 360.0)]
    [DataRow("50LVH", 270.0)]
    [DataRow("100dvmin", 540.0)]
    public void Length_ViewportUnits_UseTheTargetTextBody(string text, double expected)
    {
        // The target text body is 720 pt wide and 540 pt high.
        CssLengthContext context = Element(width: 720, height: 540);

        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens(text), context, allowNegative: true, out double points));
        Assert.AreEqual(expected, points, Delta);
    }

    [TestMethod]
    [DataRow("10vw")]
    [DataRow("10vh")]
    [DataRow("10vmin")]
    [DataRow("10vmax")]
    public void Length_ViewportUnits_AreIgnoredWhenTheSizeIsUnknown(string text)
    {
        Assert.AreEqual(CssValueStatus.Unsupported, CssLengths.TryParse(Tokens(text), Element(), allowNegative: true, out double points));
        Assert.AreEqual(0.0, points);
    }

    [TestMethod]
    public void Length_ViewportUnits_NeedTheAxesTheyUse()
    {
        CssLengthContext widthOnly = Element(width: 720);

        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("10vw"), widthOnly, allowNegative: true, out double vw));
        Assert.AreEqual(72.0, vw, Delta);
        Assert.AreEqual(CssValueStatus.Unsupported, CssLengths.TryParse(Tokens("10vh"), widthOnly, allowNegative: true, out _));
        Assert.AreEqual(CssValueStatus.Unsupported, CssLengths.TryParse(Tokens("10vmin"), widthOnly, allowNegative: true, out _));
        Assert.AreEqual(CssValueStatus.Unsupported, CssLengths.TryParse(Tokens("10vmax"), widthOnly, allowNegative: true, out _));
    }

    [TestMethod]
    public void Length_Percentage_NeedsABasis()
    {
        Assert.AreEqual(CssValueStatus.Unsupported, CssLengths.TryParse(Tokens("10%"), Element(percent: null), allowNegative: true, out _));
    }

    [TestMethod]
    [DataRow("5", "Invalid")]
    [DataRow("5furlongs", "Invalid")]
    [DataRow("1px 2px", "Invalid")]
    [DataRow("red", "Invalid")]
    [DataRow("auto", "Invalid")]
    [DataRow("\"5px\"", "Invalid")]
    [DataRow("#fff", "Invalid")]
    [DataRow("5lh", "Unsupported")]
    [DataRow("5rlh", "Unsupported")]
    [DataRow("5cap", "Unsupported")]
    [DataRow("5cqw", "Unsupported")]
    [DataRow("calc(1px + 2px)", "Unsupported")]
    [DataRow("var(--x)", "Unsupported")]
    public void Length_Invalid_AndUnsupportedForms(string text, string expected)
    {
        Assert.AreEqual(Enum.Parse<CssValueStatus>(expected), CssLengths.TryParse(Tokens(text), Element(), allowNegative: true, out double points));
        Assert.AreEqual(0.0, points);
    }

    [TestMethod]
    public void Length_Negative_IsOnlyAcceptedWhenTheCallerAllowsIt()
    {
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("-5px"), Element(), allowNegative: true, out double allowed));
        Assert.AreEqual(-3.75, allowed, Delta);
        Assert.AreEqual(CssValueStatus.Invalid, CssLengths.TryParse(Tokens("-5px"), Element(), allowNegative: false, out _));
        Assert.AreEqual(CssValueStatus.Invalid, CssLengths.TryParse(Tokens("-1%"), Element(), allowNegative: false, out _));

        // Negative zero is zero.
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("-0px"), Element(), allowNegative: false, out double zero));
        Assert.IsFalse(double.IsNegative(zero));
    }

    [TestMethod]
    public void Length_HugeValues_StayFinite()
    {
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("1e300px"), Element(), allowNegative: true, out double huge));
        Assert.AreEqual(CssLengths.MaxPoints, huge);
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("-1e300in"), Element(), allowNegative: true, out double negative));
        Assert.AreEqual(-CssLengths.MaxPoints, negative);
        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("1e300em"), CssLengthContext.ForElement(1e300, 12), allowNegative: true, out double product));
        Assert.AreEqual(CssLengths.MaxPoints, product);
    }

    [TestMethod]
    public void Length_BadContext_IsSanitized()
    {
        var context = new CssLengthContext(double.NaN, -5, double.PositiveInfinity, -1, double.NaN);

        Assert.AreEqual(0.0, context.EmPoints);
        Assert.AreEqual(0.0, context.RootEmPoints);
        Assert.IsNull(context.PercentBasisPoints);
        Assert.IsNull(context.ViewportWidthPoints);
        Assert.IsNull(context.ViewportHeightPoints);
    }

    [TestMethod]
    public void Length_AbsoluteFactors_AreExposed()
    {
        Assert.IsTrue(CssLengths.TryGetAbsoluteFactor("PT", out double pt));
        Assert.IsTrue(CssLengths.TryGetAbsoluteFactor("q", out double q));
        Assert.AreEqual(1.0, pt, Delta);
        Assert.AreEqual(0.7086614173228346, q, Delta);
        Assert.IsFalse(CssLengths.TryGetAbsoluteFactor("em", out double em));
        Assert.AreEqual(0.0, em);
    }

    [TestMethod]
    public void Length_ValueWithWhitespaceAtItsEnds_IsRead()
    {
        var tokens = new List<CssToken>
        {
            new(CssTokenKind.Whitespace),
            new(CssTokenKind.Dimension, "pt", 6),
            new(CssTokenKind.Whitespace),
        };

        Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(tokens, Element(), allowNegative: true, out double points));
        Assert.AreEqual(6.0, points, Delta);
        Assert.AreEqual(CssValueStatus.Invalid, CssLengths.TryParse(Array.Empty<CssToken>(), Element(), allowNegative: true, out _));
    }

    // ------------------------------------------------------------------ colors

    private static (CssValueStatus Status, CssColor Color) Color(string text)
    {
        CssValueStatus status = CssColors.TryParse(Tokens(text), out CssColor color);
        return (status, color);
    }

    private static void AssertColor(string text, int r, int g, int b, double alpha = 1.0)
    {
        (CssValueStatus status, CssColor color) = Color(text);

        Assert.AreEqual(CssValueStatus.Valid, status, text);
        Assert.IsFalse(color.IsCurrentColor, text);
        Assert.AreEqual((r, g, b), (color.Rgb.R, color.Rgb.G, color.Rgb.B), text);
        Assert.AreEqual(alpha, color.Alpha, 1e-12, text);
    }

    [TestMethod]
    [DataRow("#fff", 255, 255, 255)]
    [DataRow("#F80", 255, 136, 0)]
    [DataRow("#336699", 51, 102, 153)]
    [DataRow("#3366CC", 51, 102, 204)]
    [DataRow("#000", 0, 0, 0)]
    public void Color_Hex_OpaqueForms(string text, int r, int g, int b)
    {
        AssertColor(text, r, g, b);
    }

    [TestMethod]
    public void Color_Hex_AlphaForms()
    {
        AssertColor("#f808", 255, 136, 0, 136 / 255.0);
        AssertColor("#33669980", 51, 102, 153, 128 / 255.0);
        AssertColor("#336699FF", 51, 102, 153, 1.0);
        AssertColor("#0000", 0, 0, 0, 0.0);
    }

    [TestMethod]
    [DataRow("#")]
    [DataRow("#1")]
    [DataRow("#12")]
    [DataRow("#12345")]
    [DataRow("#1234567")]
    [DataRow("#123456789")]
    [DataRow("#ggg")]
    [DataRow("#12x456")]
    public void Color_Hex_WrongLengthsAndDigitsAreInvalid(string text)
    {
        // The tokenizer reads "#" alone as a delimiter, so it is not even a hash.
        Assert.AreEqual(CssValueStatus.Invalid, Color(text).Status, text);
    }

    [TestMethod]
    public void Color_Named_KeywordsKeepTheirCaseInsensitivity()
    {
        AssertColor("red", 255, 0, 0);
        AssertColor("RebeccaPurple", 102, 51, 153);
        AssertColor("LIGHTGOLDENRODYELLOW", 250, 250, 210);
        AssertColor("gray", 128, 128, 128);
        AssertColor("grey", 128, 128, 128);
        AssertColor("transparent", 0, 0, 0, 0.0);
        Assert.AreEqual(CssColor.Transparent, Color("TRANSPARENT").Color);
        Assert.AreEqual(CssColor.CurrentColor, Color("currentColor").Color);
        Assert.IsTrue(Color("CURRENTCOLOR").Color.IsCurrentColor);
    }

    [TestMethod]
    public void Color_Named_TableMatchesTheFrameworkColors()
    {
        // System.Drawing names the 140 SVG colors without the grey spellings and without rebeccapurple; CSS Color 4 adds seven grey spellings and rebeccapurple: 148.
        int compared = 0;
        foreach (System.Drawing.KnownColor known in Enum.GetValues<System.Drawing.KnownColor>())
        {
            var reference = System.Drawing.Color.FromKnownColor(known);
            if (reference.IsSystemColor || known == System.Drawing.KnownColor.Transparent)
            {
                continue;
            }

            Assert.IsTrue(CssColors.TryGetNamed(known.ToString().ToUpperInvariant(), out Rgb24 css), known.ToString());
            Assert.AreEqual((reference.R, reference.G, reference.B), (css.R, css.G, css.B), known.ToString());
            compared++;
        }

        Assert.IsTrue(compared is 140 or 141, "System.Drawing names " + compared + " colors.");
        string[] greySpellings = ["darkgrey", "dimgrey", "darkslategrey", "grey", "lightgrey", "lightslategrey", "slategrey"];
        foreach (string spelling in greySpellings)
        {
            Assert.IsTrue(CssColors.TryGetNamed(spelling, out Rgb24 grey));
            Assert.IsTrue(CssColors.TryGetNamed(spelling.Replace("grey", "gray", StringComparison.Ordinal), out Rgb24 gray));
            Assert.AreEqual(gray, grey, spelling);
        }

        Assert.AreEqual(148, CssColors.NamedColorCount);
        Assert.IsFalse(CssColors.TryGetNamed("transparent", out _));
        Assert.IsFalse(CssColors.TryGetNamed("notacolor", out Rgb24 none));
        Assert.AreEqual(default(Rgb24), none);
    }

    [TestMethod]
    [DataRow("rgb(255, 128, 0)", 255, 128, 0, 1.0)]
    [DataRow("rgb(255 128 0)", 255, 128, 0, 1.0)]
    [DataRow("RGB( 255 , 128 , 0 )", 255, 128, 0, 1.0)]
    [DataRow("rgb(255,128,0)", 255, 128, 0, 1.0)]
    [DataRow("rgba(255, 0, 0, .5)", 255, 0, 0, 0.5)]
    [DataRow("rgba(255 0 0 / 50%)", 255, 0, 0, 0.5)]
    [DataRow("rgb(255 0 0 / 0.25)", 255, 0, 0, 0.25)]
    [DataRow("rgb(0%, 100%, 20%)", 0, 255, 51, 1.0)]
    [DataRow("rgb(20% 20 30)", 51, 20, 30, 1.0)]
    [DataRow("rgb(33% 66% 99%)", 84, 168, 252, 1.0)]
    [DataRow("rgb(12.4 200.6 3.2)", 12, 201, 3, 1.0)]
    [DataRow("rgb(300 -20 0)", 255, 0, 0, 1.0)]
    [DataRow("rgb(300, -20, 0)", 255, 0, 0, 1.0)]
    [DataRow("rgb(120% -5% 0%)", 255, 0, 0, 1.0)]
    [DataRow("rgb(none 128 none)", 0, 128, 0, 1.0)]
    [DataRow("rgb(0 0 0 / 3)", 0, 0, 0, 1.0)]
    [DataRow("rgb(0 0 0 / -1)", 0, 0, 0, 0.0)]
    [DataRow("rgb(0 0 0 / 200%)", 0, 0, 0, 1.0)]
    [DataRow("rgb(0 0 0 / none)", 0, 0, 0, 0.0)]
    public void Color_Rgb_Forms(string text, int r, int g, int b, double alpha)
    {
        AssertColor(text, r, g, b, alpha);
    }

    [TestMethod]
    [DataRow("hsl(210, 50%, 40%)", 51, 102, 153, 1.0)]
    [DataRow("hsl(210 50% 40%)", 51, 102, 153, 1.0)]
    [DataRow("hsla(210, 50%, 40%, 0.5)", 51, 102, 153, 0.5)]
    [DataRow("hsl(210deg 50% 40% / 25%)", 51, 102, 153, 0.25)]
    [DataRow("hsl(120 100% 50%)", 0, 255, 0, 1.0)]
    [DataRow("hsl(0 0% 60%)", 153, 153, 153, 1.0)]
    [DataRow("hsl(300 25% 75%)", 207, 175, 207, 1.0)]
    [DataRow("hsl(45 80% 60%)", 235, 194, 71, 1.0)]
    [DataRow("hsl(-60 100% 50%)", 255, 0, 255, 1.0)]
    [DataRow("hsl(420 100% 50%)", 255, 255, 0, 1.0)]
    [DataRow("hsl(480 100% 50%)", 0, 255, 0, 1.0)]
    [DataRow("hsl(0.5turn 100% 50%)", 0, 255, 255, 1.0)]
    [DataRow("hsl(200grad 100% 50%)", 0, 255, 255, 1.0)]
    [DataRow("hsl(none 100% 50%)", 255, 0, 0, 1.0)]
    [DataRow("hsl(120 150% 50%)", 0, 255, 0, 1.0)]
    [DataRow("hsl(120 -50% 50%)", 128, 128, 128, 1.0)]
    [DataRow("hsl(200 50% 150%)", 255, 255, 255, 1.0)]
    [DataRow("hsl(200 50% -10%)", 0, 0, 0, 1.0)]
    [DataRow("hsl(120 100 50)", 0, 255, 0, 1.0)]
    public void Color_Hsl_Forms(string text, int r, int g, int b, double alpha)
    {
        AssertColor(text, r, g, b, alpha);
    }

    [TestMethod]
    [DataRow("hwb(0 0% 0%)", 255, 0, 0)]
    [DataRow("hwb(120 25% 40%)", 64, 153, 64)]
    [DataRow("hwb(200 15% 25%)", 38, 140, 191)]
    [DataRow("hwb(0 80% 40%)", 170, 170, 170)]
    [DataRow("hwb(0 50% 50%)", 128, 128, 128)]
    [DataRow("hwb(0 100% 0%)", 255, 255, 255)]
    [DataRow("hwb(0 0% 100%)", 0, 0, 0)]
    [DataRow("hwb(120 150% 0%)", 255, 255, 255)]
    [DataRow("hwb(60 0% 0%)", 255, 255, 0)]
    public void Color_Hwb_Forms(string text, int r, int g, int b)
    {
        AssertColor(text, r, g, b);
    }

    [TestMethod]
    [DataRow("lab(54.2905 80.8049 69.8910)", 255, 0, 0)]
    [DataRow("lab(54.2905% 80.8049 69.8910)", 255, 0, 0)]
    [DataRow("lch(54.2905 106.8390 40.8526)", 255, 0, 0)]
    [DataRow("lab(29.2345% 39.3825 20.0664)", 125, 35, 41)]
    [DataRow("lab(50 0 0)", 119, 119, 119)]
    [DataRow("lab(100 0 0)", 255, 255, 255)]
    [DataRow("lab(0 0 0)", 0, 0, 0)]
    [DataRow("lab(70 -40 30)", 102, 190, 113)]
    [DataRow("lab(20 20 20)", 79, 35, 20)]
    [DataRow("lab(90 -30 60)", 196, 241, 103)]
    [DataRow("lab(80 100 -100)", 255, 100, 255)]
    [DataRow("lab(60% -50% 20%)", 0, 170, 97)]
    [DataRow("lab(120% 0 0)", 255, 255, 255)]
    [DataRow("lab(-5 0 0)", 0, 0, 0)]
    [DataRow("lab(none none none)", 0, 0, 0)]
    [DataRow("lch(70 50 200)", 0, 194, 201)]
    [DataRow("lch(40 60 330)", 155, 50, 145)]
    [DataRow("lch(50 -10 0)", 119, 119, 119)]
    [DataRow("lch(60% 30% 120)", 121, 155, 72)]
    [DataRow("lch(50 40 3.14159rad)", 0, 136, 117)]
    [DataRow("lch(50 40 200grad)", 0, 136, 117)]
    [DataRow("lch(50 40 0.5turn)", 0, 136, 117)]
    public void Color_LabAndLch_Forms(string text, int r, int g, int b)
    {
        AssertColor(text, r, g, b);
    }

    [TestMethod]
    [DataRow("oklab(0.62796 0.22486 0.12585)", 255, 0, 0)]
    [DataRow("oklch(0.62796 0.25768 29.2339)", 255, 0, 0)]
    [DataRow("oklch(86.644% 0.29483 142.495)", 0, 255, 0)]
    [DataRow("oklch(0.45201 0.31321 264.052deg)", 0, 0, 255)]
    [DataRow("oklab(1 0 0)", 255, 255, 255)]
    [DataRow("oklab(0 0 0)", 0, 0, 0)]
    [DataRow("oklab(0.5 0 0)", 99, 99, 99)]
    [DataRow("oklab(0.7 -0.1 0.1)", 119, 178, 83)]
    [DataRow("oklab(0.9 0.05 -0.05)", 240, 209, 255)]
    [DataRow("oklab(0.6 25% -10%)", 169, 102, 150)]
    [DataRow("oklab(2 0 0)", 255, 255, 255)]
    [DataRow("oklch(0.6 0.15 250)", 39, 132, 213)]
    [DataRow("oklch(0.8 0.3 100)", 237, 185, 0)]
    [DataRow("oklch(0.3 0.1 300)", 54, 30, 87)]
    [DataRow("oklch(70% 40% 0.25turn)", 197, 152, 0)]
    public void Color_OklabAndOklch_Forms(string text, int r, int g, int b)
    {
        AssertColor(text, r, g, b);
    }

    [TestMethod]
    [DataRow("color(srgb 1 0.5 0)", 255, 128, 0)]
    [DataRow("color(srgb 1.2 -0.3 0.6)", 255, 0, 153)]
    [DataRow("color(srgb 100% 0% none)", 255, 0, 0)]
    [DataRow("color(srgb-linear 0.2 0.4 0.6)", 124, 170, 203)]
    [DataRow("color(srgb-linear 1 0 0.02)", 255, 0, 39)]
    [DataRow("color(display-p3 1 0 0)", 255, 0, 0)]
    [DataRow("color(display-p3 0.5 0.25 0.75)", 137, 59, 198)]
    [DataRow("color(display-p3 0.9 0.8 0.1)", 235, 203, 0)]
    [DataRow("color(display-p3 0.6 0.6 0.6)", 153, 153, 153)]
    [DataRow("color(display-p3 0.9 0.1 0.3)", 251, 0, 72)]
    [DataRow("color(a98-rgb 0.2 0.6 0.4)", 0, 154, 99)]
    [DataRow("color(a98-rgb 1 1 1)", 255, 255, 255)]
    [DataRow("color(rec2020 0.3 0.6 0.9)", 0, 169, 239)]
    [DataRow("color(rec2020 1 1 1)", 255, 255, 255)]
    [DataRow("color(prophoto-rgb 0.5 0.5 0.5)", 146, 146, 146)]
    [DataRow("color(prophoto-rgb 0.4 0.6 0.3)", 73, 178, 75)]
    [DataRow("color(prophoto-rgb 1 1 1)", 255, 255, 255)]
    [DataRow("color(xyz 0.9504559270516716 1 1.0890577507598784)", 255, 255, 255)]
    [DataRow("color(xyz-d65 0.2 0.3 0.4)", 0, 167, 164)]
    [DataRow("color(xyz 0.2 0.3 0.4)", 0, 167, 164)]
    [DataRow("color(xyz-d50 0.2 0.3 0.4)", 0, 168, 189)]
    [DataRow("color(xyz-d50 0.9642956764295677 1 0.8251046025104602)", 255, 255, 255)]
    public void Color_ColorFunction_PredefinedSpaces(string text, int r, int g, int b)
    {
        AssertColor(text, r, g, b);
    }

    [TestMethod]
    public void Color_DisplayP3Linear_EqualsDisplayP3ThroughItsTransferFunction()
    {
        // 0.6 encoded is 0.3185468 linear (the sRGB curve, which Display P3 shares).
        Assert.AreEqual(Color("color(display-p3 0.6 0.6 0.6)").Color.Rgb, Color("color(display-p3-linear 0.31854677812509186 0.31854677812509186 0.31854677812509186)").Color.Rgb);
    }

    [TestMethod]
    [DataRow("rgb(1 2 3 / 0.5)", 1, 2, 3, 0.5)]
    [DataRow("lab(50 0 0 / 25%)", 119, 119, 119, 0.25)]
    [DataRow("lch(50 0 0 / none)", 119, 119, 119, 0.0)]
    [DataRow("oklab(1 0 0 / .1)", 255, 255, 255, 0.1)]
    [DataRow("color(srgb 1 0 0 / 50%)", 255, 0, 0, 0.5)]
    [DataRow("hwb(0 0% 0% / 0.4)", 255, 0, 0, 0.4)]
    public void Color_Alpha_AfterTheSlash(string text, int r, int g, int b, double alpha)
    {
        AssertColor(text, r, g, b, alpha);
    }

    [TestMethod]
    public void Color_Comments_BetweenTokensDoNotMatter()
    {
        AssertColor("/* a */ rgb(/* b */ 1 /* c */ 2 /* d */ 3 /* e */)", 1, 2, 3);
        AssertColor("rgb(1/* c */,/* d */2,3)", 1, 2, 3);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("notacolor")]
    [DataRow("inherit")]
    [DataRow("red blue")]
    [DataRow("red,blue")]
    [DataRow("10px")]
    [DataRow("\"red\"")]
    [DataRow("rgb()")]
    [DataRow("rgb(255, 0)")]
    [DataRow("rgb(255 0 0 0)")]
    [DataRow("rgb(1, 2, 3 / 0.5)")]
    [DataRow("rgb(1 2 3, 0.5)")]
    [DataRow("rgb(1, 2 3)")]
    [DataRow("rgb(10%, 20, 30)")]
    [DataRow("rgb(none, 0, 0)")]
    [DataRow("rgb(1, 2, 3, none)")]
    [DataRow("rgb(1 2 3 / 2px)")]
    [DataRow("rgb(1 2 3 /)")]
    [DataRow("rgb(1 2 3) x")]
    [DataRow("rgb(1 2 3) rgb(1 2 3)")]
    [DataRow("rgb(1px 2 3)")]
    [DataRow("rgb(#fff)")]
    [DataRow("rgb(a b c)")]
    [DataRow("hsl(120, 1, 0.5)")]
    [DataRow("hsl(120, 100%, 50%, none)")]
    [DataRow("hsl(120 100% 50% 1)")]
    [DataRow("hsl(120px 100% 50%)")]
    [DataRow("hsl(100% 100% 50%)")]
    [DataRow("hsl(red 100% 50%)")]
    [DataRow("hwb(0, 0%, 0%)")]
    [DataRow("hwb(0 0%)")]
    [DataRow("lab(50, 0, 0)")]
    [DataRow("lab(50 0)")]
    [DataRow("lab(50 0 0 0)")]
    [DataRow("lch(50 0 10px)")]
    [DataRow("oklab(0.5 0 0 / 1 / 1)")]
    [DataRow("color(foo 1 1 1)")]
    [DataRow("color(srgb 1 1)")]
    [DataRow("color(srgb 1 1 1 1)")]
    [DataRow("color(1 1 1)")]
    [DataRow("color()")]
    [DataRow("foo(1 2 3)")]
    public void Color_MalformedValues_AreInvalid(string text)
    {
        // The value text is kept as written; an empty declaration value is not a declaration, so it goes through an empty token list instead.
        IReadOnlyList<CssToken> tokens = text.Length == 0 ? [] : Tokens(text);

        Assert.AreEqual(CssValueStatus.Invalid, CssColors.TryParse(tokens, out CssColor color), text);
        Assert.AreEqual(default(CssColor), color);
    }

    [TestMethod]
    [DataRow("canvas")]
    [DataRow("CanvasText")]
    [DataRow("ButtonFace")]
    [DataRow("AccentColor")]
    [DataRow("color-mix(in srgb, red, blue)")]
    [DataRow("light-dark(red, blue)")]
    [DataRow("device-cmyk(0 1 1 0)")]
    [DataRow("var(--x)")]
    [DataRow("calc(1)")]
    [DataRow("rgb(from red r g b)")]
    [DataRow("rgb(calc(1) 0 0)")]
    [DataRow("rgb(var(--x) 0 0)")]
    [DataRow("hsl(from red h s l)")]
    [DataRow("color(--custom 1 1 1)")]
    [DataRow("lab(calc(50) 0 0)")]
    public void Color_UnsupportedForms_AreReportedAsUnsupported(string text)
    {
        Assert.AreEqual(CssValueStatus.Unsupported, Color(text).Status, text);
    }

    [TestMethod]
    public void Color_SrgbRoundTrip_ThroughOklabIsWithinOneStep()
    {
        // The forward direction uses the linear-sRGB-to-LMS matrices that Ottosson published with Oklab, not the XYZ route of CSS Color 4 that the code under test uses.
        int[] steps = [0, 17, 51, 102, 153, 204, 238, 255];
        foreach (int r in steps)
        {
            foreach (int g in steps)
            {
                foreach (int b in steps)
                {
                    (double l, double a, double bb) = ToOklab(r, g, b);
                    string text = "oklab(" + l.ToString("R", CultureInfo.InvariantCulture) + " " + a.ToString("R", CultureInfo.InvariantCulture) + " " + bb.ToString("R", CultureInfo.InvariantCulture) + ")";
                    CssColor color = Color(text).Color;

                    Assert.IsTrue(Math.Abs(color.Rgb.R - r) <= 1 && Math.Abs(color.Rgb.G - g) <= 1 && Math.Abs(color.Rgb.B - b) <= 1, text + " gave " + color.Rgb + " for " + (r, g, b));
                }
            }
        }

        static double Linear(int v)
        {
            double c = v / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        static (double, double, double) ToOklab(int r, int g, int b)
        {
            double lr = Linear(r);
            double lg = Linear(g);
            double lb = Linear(b);
            double l = Math.Cbrt((0.4122214708 * lr) + (0.5363325363 * lg) + (0.0514459929 * lb));
            double m = Math.Cbrt((0.2119034982 * lr) + (0.6806995451 * lg) + (0.1073969566 * lb));
            double s = Math.Cbrt((0.0883024619 * lr) + (0.2817188376 * lg) + (0.6299787005 * lb));
            return (
                (0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s),
                (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s),
                (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
        }
    }

    [TestMethod]
    public void Color_Conversion_DoesNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string culture in new[] { "tr-TR", "de-DE", "ar-SA" })
            {
                try
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                }
                catch (CultureNotFoundException)
                {
                    // A globalization-invariant runtime has no other cultures; the loop then checks the invariant one.
                    CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                }

                AssertColor("INDIGO", 75, 0, 130);
                AssertColor("RGB(1.5 2.5 3.5 / .5)", 2, 3, 4, 0.5);
                AssertColor("LCH(50 0 0)", 119, 119, 119);
                Assert.AreEqual(CssValueStatus.Valid, CssLengths.TryParse(Tokens("1.5CM"), Element(), allowNegative: true, out double points));
                Assert.AreEqual(42.51968503937008, points, Delta);
                Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("X-LARGE"), CssLengthContext.ForFontSize(12, 12), out double size));
                Assert.AreEqual(18.0, size, Delta);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ------------------------------------------------------------------ font sizes

    [TestMethod]
    [DataRow("xx-small", 7.2)]
    [DataRow("x-small", 9.0)]
    [DataRow("small", 10.666666666666666)]
    [DataRow("medium", 12.0)]
    [DataRow("large", 14.4)]
    [DataRow("x-large", 18.0)]
    [DataRow("xx-large", 24.0)]
    [DataRow("xxx-large", 36.0)]
    [DataRow("XX-Large", 24.0)]
    public void FontSize_Keywords_ScaleTheBaseSize(string keyword, double expected)
    {
        // The parent is 20 pt and the base size 12 pt: keywords ignore the parent.
        var context = CssLengthContext.ForFontSize(parentFontSizePoints: 20, rootFontSizePoints: 12);

        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens(keyword), context, out double points));
        Assert.AreEqual(expected, points, Delta);
        Assert.IsTrue(FontSizes.TryGetAbsoluteFactor(keyword, out double factor));
        Assert.AreEqual(expected / 12.0, factor, Delta);
    }

    [TestMethod]
    public void FontSize_SmallerAndLarger_ScaleTheParentByTheStep()
    {
        var context = CssLengthContext.ForFontSize(parentFontSizePoints: 12, rootFontSizePoints: 18);

        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("larger"), context, out double larger));
        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("SMALLER"), context, out double smaller));
        Assert.AreEqual(14.4, larger, Delta);
        Assert.AreEqual(10.0, smaller, Delta);
        Assert.AreEqual(14.4, FontSizes.Larger(12), Delta);
        Assert.AreEqual(10.0, FontSizes.Smaller(12), Delta);
    }

    [TestMethod]
    public void FontSize_Lengths_ReferToTheParent()
    {
        var context = CssLengthContext.ForFontSize(parentFontSizePoints: 10, rootFontSizePoints: 12, viewportWidthPoints: 720, viewportHeightPoints: 540);

        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("2em"), context, out double em));
        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("120%"), context, out double percent));
        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("10px"), context, out double px));
        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("1rem"), context, out double rem));
        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("5vh"), context, out double vh));
        Assert.AreEqual(CssValueStatus.Valid, FontSizes.TryParse(Tokens("0"), context, out double zero));
        Assert.AreEqual(20.0, em, Delta);
        Assert.AreEqual(12.0, percent, Delta);
        Assert.AreEqual(7.5, px, Delta);
        Assert.AreEqual(12.0, rem, Delta);
        Assert.AreEqual(27.0, vh, Delta);
        Assert.AreEqual(0.0, zero);
    }

    [TestMethod]
    [DataRow("math", "Unsupported")]
    [DataRow("5vw", "Unsupported")]
    [DataRow("inherit", "Invalid")]
    [DataRow("initial", "Invalid")]
    [DataRow("huge", "Invalid")]
    [DataRow("-1px", "Invalid")]
    [DataRow("-5%", "Invalid")]
    [DataRow("12", "Invalid")]
    [DataRow("12px 14px", "Invalid")]
    [DataRow("medium large", "Invalid")]
    [DataRow("calc(1px)", "Unsupported")]
    public void FontSize_InvalidAndUnsupportedValues(string text, string expected)
    {
        Assert.AreEqual(Enum.Parse<CssValueStatus>(expected), FontSizes.TryParse(Tokens(text), CssLengthContext.ForFontSize(12, 12), out double points), text);
        Assert.AreEqual(0.0, points);
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("3", 3)]
    [DataRow("7", 7)]
    [DataRow("+1", 4)]
    [DataRow("+2", 5)]
    [DataRow("+4", 7)]
    [DataRow("+9", 7)]
    [DataRow("-1", 2)]
    [DataRow("-2", 1)]
    [DataRow("-9", 1)]
    [DataRow("0", 1)]
    [DataRow("8", 7)]
    [DataRow("  4  ", 4)]
    [DataRow("\t\n5", 5)]
    [DataRow("6abc", 6)]
    [DataRow("2.9", 2)]
    [DataRow("+2px", 5)]
    [DataRow("0003", 3)]
    [DataRow("99999999999999999999", 7)]
    [DataRow("+99999999999999999999", 7)]
    [DataRow("-99999999999999999999", 1)]
    public void FontSize_LegacySize_FollowsTheHtmlRules(string text, int expected)
    {
        Assert.IsTrue(FontSizes.TryParseLegacySize(text, out int size), text);
        Assert.AreEqual(expected, size, text);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("+")]
    [DataRow("-")]
    [DataRow("abc")]
    [DataRow("- 2")]
    [DataRow("++2")]
    [DataRow("+-2")]
    [DataRow(".5")]
    [DataRow("x3")]
    public void FontSize_LegacySize_WithoutANumberFails(string text)
    {
        Assert.IsFalse(FontSizes.TryParseLegacySize(text, out int size), text);
        Assert.AreEqual(0, size);
    }

    [TestMethod]
    public void FontSize_LegacySize_MapsToXSmallThroughXxxLarge()
    {
        string[] keywords = ["x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large"];
        for (int size = 1; size <= 7; size++)
        {
            Assert.IsTrue(FontSizes.TryGetAbsoluteFactor(keywords[size - 1], out double factor));
            Assert.AreEqual(12.0 * factor, FontSizes.FromLegacySize(size, 12.0), Delta, "size " + size);
        }

        Assert.AreEqual(9.0, FontSizes.FromLegacySize(1, 12), Delta);
        Assert.AreEqual(12.0, FontSizes.FromLegacySize(3, 12), Delta);
        Assert.AreEqual(36.0, FontSizes.FromLegacySize(7, 12), Delta);
        Assert.AreEqual(9.0, FontSizes.FromLegacySize(-4, 12), Delta);
        Assert.AreEqual(36.0, FontSizes.FromLegacySize(40, 12), Delta);
    }

    [TestMethod]
    public void FontSize_Keywords_AreNotAcceptedForOtherWords()
    {
        Assert.IsFalse(FontSizes.TryGetAbsoluteFactor("larger", out double factor));
        Assert.AreEqual(0.0, factor);
        Assert.IsFalse(FontSizes.TryGetAbsoluteFactor("xxxx-large", out _));
    }

    // ------------------------------------------------------------------ diagnostics

    [TestMethod]
    public void Diagnostics_Report_CountsEachPropertyOncePerKind()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "css");
        var diagnostics = new CssValueDiagnostics(aggregator);

        Assert.IsTrue(diagnostics.Report("color", CssValueStatus.Valid));
        Assert.IsFalse(diagnostics.Report("color", CssValueStatus.Invalid));
        Assert.IsFalse(diagnostics.Report("color", CssValueStatus.Invalid));
        Assert.IsFalse(diagnostics.Report("width", CssValueStatus.Invalid));
        Assert.IsFalse(diagnostics.Report("width", CssValueStatus.Unsupported));
        Assert.IsFalse(diagnostics.Report("width", CssValueStatus.Unsupported));
        Assert.IsFalse(diagnostics.Report("height", CssValueStatus.Unsupported));

        Assert.AreEqual(2, aggregator.GetCount(DiagnosticDescriptors.HtmlCssValueInvalid.Code));
        Assert.AreEqual(2, aggregator.GetCount(DiagnosticDescriptors.HtmlCssIgnored.Code));
    }

    [TestMethod]
    public void Diagnostics_Report_WithoutAnAggregatorReportsNothing()
    {
        var diagnostics = new CssValueDiagnostics(null);

        Assert.IsTrue(diagnostics.Report("color", CssValueStatus.Valid));
        Assert.IsFalse(diagnostics.Report("color", CssValueStatus.Invalid));
        Assert.ThrowsExactly<ArgumentNullException>(() => diagnostics.Report(null!, CssValueStatus.Invalid));
    }

    [TestMethod]
    public void Diagnostics_Report_RemembersAtMostTheCapOfNames()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "css");
        var diagnostics = new CssValueDiagnostics(aggregator);

        for (int i = 0; i < DeclarationParser.MaxRememberedNames + 10; i++)
        {
            diagnostics.Report("p" + i.ToString(CultureInfo.InvariantCulture), CssValueStatus.Invalid);
        }

        Assert.AreEqual(DeclarationParser.MaxRememberedNames, aggregator.GetCount(DiagnosticDescriptors.HtmlCssValueInvalid.Code));
    }

    [TestMethod]
    public void Pipeline_DeclarationValues_ReachTheValueParsersAndTheDiagnostics()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "css");
        var guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = aggregator };
        var parser = new DeclarationParser(HtmlImportLimits.Default, guard, aggregator);
        var diagnostics = new CssValueDiagnostics(aggregator);
        CssDeclarationList list = parser.Parse("color: RGB(10 20 30 / 50%); background-color: oklch(0.62796 0.25768 29.2339); font-size: 120%; width: 10vw; margin-left: 2.54cm; height: 3 ; letter-spacing: 1foo");
        var context = CssLengthContext.ForElement(12, 12, 100);
        var results = new List<string>();

        foreach (CssDeclaration declaration in list.Effective)
        {
            CssValueStatus status;
            switch (declaration.Name)
            {
                case "color" or "background-color":
                    status = CssColors.TryParse(declaration.Value, out CssColor color);
                    results.Add(declaration.Name + "=" + color.Rgb.ToHex() + "/" + color.Alpha.ToString("0.##", CultureInfo.InvariantCulture));
                    break;
                case "font-size":
                    status = FontSizes.TryParse(declaration.Value, CssLengthContext.ForFontSize(10, 12), out double size);
                    results.Add(declaration.Name + "=" + size.ToString("0.##", CultureInfo.InvariantCulture));
                    break;
                default:
                    status = CssLengths.TryParse(declaration.Value, context, allowNegative: true, out double points);
                    results.Add(declaration.Name + "=" + points.ToString("0.##", CultureInfo.InvariantCulture));
                    break;
            }

            _ = diagnostics.Report(declaration.Name, status);
        }

        Assert.AreEqual("color=0A141E/0.5; background-color=FF0000/1; font-size=12; width=0; margin-left=72; height=0; letter-spacing=0", string.Join("; ", results));
        Assert.AreEqual(2, aggregator.GetCount(DiagnosticDescriptors.HtmlCssValueInvalid.Code));
        Assert.AreEqual(1, aggregator.GetCount(DiagnosticDescriptors.HtmlCssIgnored.Code));
    }
}
