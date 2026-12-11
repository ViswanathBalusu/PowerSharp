// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The M0 core steps (FR-PLT-060): <c>create</c> makes and disposes a presentation, and <c>units</c> exercises the unit types of
/// PowerSharp.Primitives, whose invariant text forms, parsers and conversions must work in a NativeAOT image with trimming and
/// with <c>InvariantGlobalization</c> (T02.04.02). Both steps verify what they produce and fail with a reason that names the value.
/// </summary>
internal static class CoreSteps
{
    private const long EmuPerInch = 914_400;

    /// <summary>Creates the core steps in run order: <c>create</c>, then <c>units</c>.</summary>
    /// <returns>The steps.</returns>
    internal static SmokeStep[] CreateAll()
    {
        return [new SmokeStep("create", RunCreate), new SmokeStep("units", RunUnits)];
    }

    private static void RunCreate(ISmokeHost host)
    {
        var presentation = Presentation.Create();
        try
        {
            long version = presentation.Version;
            SmokeFailureException.ThrowUnless(version >= 0, $"A new presentation has Version {Invariant(version)}, expected a non-negative counter.");
            SmokeFailureException.ThrowUnless(presentation.Version == version, "Reading Version twice without an edit returned two different values.");

            // A second, independent presentation proves that Create keeps no shared mutable state between calls.
            using var second = Presentation.Create();
            SmokeFailureException.ThrowUnless(second.Version == version, $"A second new presentation has Version {Invariant(second.Version)}, expected {Invariant(version)}.");
        }
        finally
        {
            presentation.Dispose();
        }

        // Disposal is idempotent and a disposed presentation refuses to save (spec 01 section 6.5).
        presentation.Dispose();
        using MemoryStream target = new();
        try
        {
            presentation.Save(target, DocumentFormat.Pptx);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        throw new SmokeFailureException("Saving a disposed presentation did not throw ObjectDisposedException.");
    }

    private static void RunUnits(ISmokeHost host)
    {
        CheckLength();
        CheckAngle();
        CheckRatio();

        // The text forms and parsers never depend on the current culture: run the same checks under a culture whose decimal
        // separator and negative sign differ from the invariant ones.
        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.NumberFormat.NumberDecimalSeparator = ",";
        hostile.NumberFormat.NegativeSign = "~";
        hostile.NumberFormat.PercentSymbol = "pct";
        CultureInfo saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = hostile;
        try
        {
            CheckLength();
            CheckAngle();
            CheckRatio();
            ExpectText(Length.FromPoints(12.5).ToString("pt", hostile), "12.5pt", "Length.ToString(\"pt\", provider) under a foreign culture");
            ExpectText(Angle.FromDegrees(-45.5).ToString(), "-45.5deg", "Angle.ToString() under a foreign culture");
            ExpectText(Ratio.FromPercent(-12.5).ToString(), "-12.5%", "Ratio.ToString() under a foreign culture");
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static void CheckLength()
    {
        var twelvePoints = Length.FromPoints(12);
        SmokeFailureException.ThrowUnless(twelvePoints.Emu == 152_400, $"Length.FromPoints(12).Emu is {Invariant(twelvePoints.Emu)}, expected 152400.");
        SmokeFailureException.ThrowUnless(Length.FromInches(1).Emu == EmuPerInch, "Length.FromInches(1).Emu is not 914400.");
        SmokeFailureException.ThrowUnless(Length.FromCentimeters(2.54).Emu == EmuPerInch, "Length.FromCentimeters(2.54).Emu is not 914400.");
        SmokeFailureException.ThrowUnless(Length.FromMillimeters(25.4).Emu == EmuPerInch, "Length.FromMillimeters(25.4).Emu is not 914400.");
        SmokeFailureException.ThrowUnless(Length.FromPixels(96).Emu == EmuPerInch, "Length.FromPixels(96).Emu is not 914400.");

        var inch = new Length(EmuPerInch);
        ExpectText(inch.ToString(), "914400 EMU", "Length.ToString()");
        ExpectText(inch.ToString("E", CultureInfo.InvariantCulture), "914400", "Length.ToString(\"E\")");
        ExpectText(inch.ToString("pt", CultureInfo.InvariantCulture), "72pt", "Length.ToString(\"pt\")");
        ExpectText(inch.ToString("in", CultureInfo.InvariantCulture), "1in", "Length.ToString(\"in\")");
        ExpectText(inch.ToString("cm2", CultureInfo.InvariantCulture), "2.54cm", "Length.ToString(\"cm2\")");
        ExpectText(Length.FromPoints(12.5).ToString("pt", CultureInfo.InvariantCulture), "12.5pt", "Length.ToString(\"pt\") of 12.5pt");
        ExpectText(Length.FromPoints(-12.5).ToString(null, CultureInfo.InvariantCulture), "-158750 EMU", "Length.ToString() of -12.5pt");

        Span<char> chars = stackalloc char[32];
        SmokeFailureException.ThrowUnless(twelvePoints.TryFormat(chars, out int written, "pt", CultureInfo.InvariantCulture), "Length.TryFormat(chars) failed with a large enough buffer.");
        ExpectText(chars.Slice(0, written).ToString(), "12pt", "Length.TryFormat(chars)");
        Span<byte> utf8 = stackalloc byte[32];
        SmokeFailureException.ThrowUnless(twelvePoints.TryFormat(utf8, out int bytesWritten, "pt", CultureInfo.InvariantCulture), "Length.TryFormat(utf8) failed with a large enough buffer.");
        ExpectText(System.Text.Encoding.UTF8.GetString(utf8.Slice(0, bytesWritten)), "12pt", "Length.TryFormat(utf8)");

        long[] samples = [0, 1, -1, 152_400, 158_750, EmuPerInch, -EmuPerInch, 12_192_000, 6_858_000, 123_456_789_012];
        string[] formats = ["G", "E", "pt", "in", "cm", "mm", "pc", "px"];
        foreach (long emu in samples)
        {
            var original = new Length(emu);
            foreach (string format in formats)
            {
                string text = original.ToString(format, CultureInfo.InvariantCulture);
                var parsed = Length.Parse(text, CultureInfo.InvariantCulture);
                SmokeFailureException.ThrowUnless(parsed == original, $"Length {Invariant(emu)} EMU formatted as '{text}' (format {format}) parsed back as {Invariant(parsed.Emu)} EMU.");
                SmokeFailureException.ThrowUnless(Length.TryParse(text, CultureInfo.InvariantCulture, out Length tried) && tried == original, $"Length.TryParse('{text}') did not return {Invariant(emu)} EMU.");
            }
        }

        SmokeFailureException.ThrowUnless(Length.Parse("2.54 cm", CultureInfo.InvariantCulture).Emu == EmuPerInch, "Length.Parse('2.54 cm') is not 914400 EMU.");
        SmokeFailureException.ThrowUnless(!Length.TryParse("12,5pt", CultureInfo.InvariantCulture, out _), "Length.TryParse accepted a comma as the decimal separator.");
        SmokeFailureException.ThrowUnless(!Length.TryParse("pt", CultureInfo.InvariantCulture, out _), "Length.TryParse accepted a unit without a number.");
        SmokeFailureException.ThrowUnless(!Length.TryParse(null, CultureInfo.InvariantCulture, out _), "Length.TryParse accepted null.");
    }

    private static void CheckAngle()
    {
        var angle = Angle.FromDegrees(45.5);
        SmokeFailureException.ThrowUnless(angle.Units == 2_730_000, $"Angle.FromDegrees(45.5).Units is {Invariant(angle.Units)}, expected 2730000.");
        SmokeFailureException.ThrowUnless(Angle.Quarter.Degrees == 90.0, "Angle.Quarter.Degrees is not 90.");
        SmokeFailureException.ThrowUnless(Angle.Half.Units == 10_800_000, "Angle.Half.Units is not 10800000.");
        SmokeFailureException.ThrowUnless((Angle.Quarter + Angle.Quarter) == Angle.Half, "Angle.Quarter + Angle.Quarter is not Angle.Half.");

        ExpectText(angle.ToString(), "45.5deg", "Angle.ToString()");
        ExpectText(Angle.Quarter.ToString(), "90deg", "Angle.Quarter.ToString()");
        ExpectText(angle.ToString("deg1", CultureInfo.InvariantCulture), "45.5deg", "Angle.ToString(\"deg1\")");

        int[] samples = [0, 1, -1, 2_730_000, 5_400_000, -5_400_000, 21_600_000, 1_234_567];
        foreach (int units in samples)
        {
            var original = new Angle(units);
            string text = original.ToString(null, CultureInfo.InvariantCulture);
            var parsed = Angle.Parse(text, CultureInfo.InvariantCulture);
            SmokeFailureException.ThrowUnless(parsed == original, $"Angle {Invariant(units)} units formatted as '{text}' parsed back as {Invariant(parsed.Units)} units.");
            SmokeFailureException.ThrowUnless(Angle.TryParse(text, CultureInfo.InvariantCulture, out Angle tried) && tried == original, $"Angle.TryParse('{text}') did not return {Invariant(units)} units.");
        }
    }

    private static void CheckRatio()
    {
        var ratio = Ratio.FromPercent(12.5);
        SmokeFailureException.ThrowUnless(ratio.Units == 12_500, $"Ratio.FromPercent(12.5).Units is {Invariant(ratio.Units)}, expected 12500.");
        SmokeFailureException.ThrowUnless(Ratio.FromFraction(1.0) == Ratio.One, "Ratio.FromFraction(1) is not Ratio.One.");
        SmokeFailureException.ThrowUnless(Ratio.One.Percent == 100.0, "Ratio.One.Percent is not 100.");

        ExpectText(ratio.ToString(), "12.5%", "Ratio.ToString()");
        ExpectText(Ratio.One.ToString(), "100%", "Ratio.One.ToString()");
        ExpectText(ratio.ToString("%0", CultureInfo.InvariantCulture), "13%", "Ratio.ToString(\"%0\")");

        int[] samples = [0, 1, -1, 12_500, 100_000, -3_333, 250_000, 33_333];
        foreach (int units in samples)
        {
            var original = new Ratio(units);
            string text = original.ToString(null, CultureInfo.InvariantCulture);
            var parsed = Ratio.Parse(text, CultureInfo.InvariantCulture);
            SmokeFailureException.ThrowUnless(parsed == original, $"Ratio {Invariant(units)} units formatted as '{text}' parsed back as {Invariant(parsed.Units)} units.");
            SmokeFailureException.ThrowUnless(Ratio.TryParse(text, CultureInfo.InvariantCulture, out Ratio tried) && tried == original, $"Ratio.TryParse('{text}') did not return {Invariant(units)} units.");
        }
    }

    private static void ExpectText(string actual, string expected, string what)
    {
        SmokeFailureException.ThrowUnless(string.Equals(actual, expected, StringComparison.Ordinal), $"{what} is '{actual}', expected '{expected}'.");
    }

    private static string Invariant(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
