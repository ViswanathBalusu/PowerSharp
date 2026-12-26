using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

// The transcript must not depend on the machine, so the sample pins the invariant culture and formats numbers with it.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine("== Units ==");
var width = Length.FromInches(13.333);
var height = Length.FromMillimeters(190.5);
var gap = Length.FromPoints(0.5);
Console.WriteLine($"width {width.Emu} EMU, height {height.Emu} EMU, gap {gap.Emu} EMU");
Console.WriteLine($"gap in points {gap.ToPoints()}");
var margin = Length.From(2.54, LengthUnit.Centimeter);
Console.WriteLine($"2.54 cm is {margin.Emu} EMU, {margin.To(LengthUnit.Inch)} in, {margin.To(LengthUnit.Pixel, 300)} px at 300 DPI");
Console.WriteLine($"one EMU in page points: {Fixed(new Length(1).ToPagePoints(), 6)}");

Console.WriteLine();
Console.WriteLine("== Colors ==");
ThemeContext theme = new ThemeContext()
    .Set(SchemeColor.Text1, ColorSpec.FromHex("000000"))
    .Set(SchemeColor.Background1, ColorSpec.FromHex("FFFFFF"))
    .Set(SchemeColor.Accent1, ColorSpec.FromHex("4472C4"));

ColorSpec darkerSpec = ColorSpec.FromScheme(SchemeColor.Accent1).Darker(Ratio.FromPercent(25));
ColorF darkAccent = ColorResolver.Resolve(darkerSpec, theme);
ColorF lighterAccent = ColorResolver.Resolve(ColorSpec.FromHex("4472C4").Lighter(Ratio.FromPercent(40)), theme);
ColorF preset = ColorResolver.Resolve(ColorSpec.FromPreset(PresetColor.CornflowerBlue), theme);
ColorF hsl = ColorResolver.Resolve(ColorSpec.FromHsl(Angle.FromDegrees(210), Ratio.FromPercent(60), Ratio.FromPercent(50)), theme);
Console.WriteLine($"declared: {darkerSpec}");
Console.WriteLine($"accent1 darker 25%: {ColorText.Format(darkAccent, ColorTextFormat.Hex6)}");
Console.WriteLine($"accent1 lighter 40%: {ColorText.Format(lighterAccent, ColorTextFormat.Hex6)}");
Console.WriteLine($"CornflowerBlue preset: {ColorText.Format(preset, ColorTextFormat.Hex6)}");
Console.WriteLine($"HSL 210 60% 50%: {ColorText.Format(hsl, ColorTextFormat.Hex6)}");

ColorResolution missing = ColorResolver.Explain(ColorSpec.FromScheme(SchemeColor.Accent2), theme);
Console.WriteLine($"accent2 missing: {ColorText.Format(missing.Color, ColorTextFormat.Hex6)} codes: {string.Join(",", missing.DiagnosticCodes)}");

Console.WriteLine();
Console.WriteLine("== Contrast ==");
var white = Quantization.ToColorF(new Rgb24(255, 255, 255));
var black = Quantization.ToColorF(new Rgb24(0, 0, 0));
ColorF text = ColorResolver.Resolve(ColorSpec.FromScheme(SchemeColor.Text1), theme);
ColorF background = ColorResolver.Resolve(ColorSpec.FromScheme(SchemeColor.Background1), theme);
Console.WriteLine($"white on black: {Fixed(ColorMetrics.ContrastRatio(white, black), 2)}");
Console.WriteLine($"text1 on background1: {Fixed(ColorMetrics.ContrastRatio(text, background), 2)}");
Console.WriteLine($"accent1 darker 25% on white: {Fixed(ColorMetrics.ContrastRatio(darkAccent, background), 2)}");
Console.WriteLine($"accent1 lighter 40% on white: {Fixed(ColorMetrics.ContrastRatio(lighterAccent, background), 2)}");
var grayText = Quantization.ToColorF(new Rgb24(0x80, 0x80, 0x80));
ColorF fixedText = ColorMetrics.AdjustForContrast(grayText, white, 4.5);
Console.WriteLine($"gray text adjusted to 4.5:1: {ColorText.Format(fixedText, ColorTextFormat.Hex6)} ratio {Fixed(ColorMetrics.ContrastRatio(fixedText, white), 2)}");

Console.WriteLine();
Console.WriteLine("== Literals ==");
Console.WriteLine($"Length.Parse 2.54cm: {Length.Parse("2.54cm", CultureInfo.InvariantCulture).Emu} EMU");
Console.WriteLine($"Length.Parse 12 PT: {Length.Parse("12 PT", CultureInfo.InvariantCulture).Emu} EMU");
Console.WriteLine($"Angle.Parse 0.5turn: {Angle.Parse("0.5turn", CultureInfo.InvariantCulture).Units} units");
Console.WriteLine($"Ratio.Parse 12.5%: {Ratio.Parse("12.5%", CultureInfo.InvariantCulture).Units} units");
foreach (string literal in new[] { "1.5", "50%", "1.5tw", "2.54cm" })
{
    bool ok = Length.TryParse(literal, null, out Length parsed);
    Console.WriteLine($"Length.TryParse {literal}: {ok} {parsed.Emu}");
}

if (ColorText.TryParse("accent1 lumMod(75%) lumOff(10%)", out ColorSpec? fromText, out _))
{
    Console.WriteLine($"ColorText.TryParse: {ColorText.Describe(fromText)} is {ColorText.Format(ColorResolver.Resolve(fromText, theme), ColorTextFormat.Hex6)}");
}

static string Fixed(double value, int decimals)
{
    return value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}

// A theme context: a dictionary of scheme slots. It implements IColorContext.
sealed class ThemeContext : IColorContext
{
    private readonly Dictionary<SchemeColor, ColorSpec> _slots = new();

    public ThemeContext Set(SchemeColor slot, ColorSpec color)
    {
        _slots[slot] = color;
        return this;
    }

    public SystemColorPolicy SystemColors { get; init; } = SystemColorPolicy.Default;

    public ColorSpec? GetSchemeColor(SchemeColor slot)
    {
        return _slots.TryGetValue(slot, out ColorSpec? spec) ? spec : null;
    }
}
