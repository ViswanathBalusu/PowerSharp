# Units and precision

Status: draft · Task: [T04.15.01](../../backlog/E04-core-primitives.md) · Spec: [04 §3.2, §4.1–§4.4, §6.1–§6.4, §6.13](../../spec/04-core-primitives.md) · Requirement: IR-CORE-002

This article explains how `Length`, `Angle`, `Ratio` and `Rational` store values, how they convert, and where they round. Every code sample compiles against `PowerSharp.Primitives` and prints the output shown.

## 1. Storage

- `Length` stores one `long` count of EMU (English metric units). 1 inch is 914,400 EMU.
- `Angle` stores one `int` count of 1/60,000 degree.
- `Ratio` stores one `int` count of 1/100,000. 100,000 units is 100%.
- `Rational` stores a numerator and a denominator, exactly as written. It is not a percent.

All four types are immutable value types. Equality compares the stored count.

## 2. Unit sizes

These are the constants that `Length` exposes (FR-CORE-002).

| Unit | EMU per unit | Constant |
|---|---|---|
| Inch | 914,400 | `Length.EmuPerInch` |
| Centimeter | 360,000 | `Length.EmuPerCentimeter` |
| Millimeter | 36,000 | `Length.EmuPerMillimeter` |
| Point (1/72 inch) | 12,700 | `Length.EmuPerPoint` |
| Pica (12 points) | 152,400 | `Length.EmuPerPica` |
| Twip (1/20 point) | 635 | `Length.EmuPerTwip` |
| Centipoint (1/100 point) | 127 | `Length.EmuPerCentipoint` |
| Hundredth of a millimeter | 360 | `Length.EmuPerHundredthMillimeter` |
| Pixel at 96 DPI | 9,525 | `Length.EmuPerPixelAt96Dpi` |
| PPT master unit (1/576 inch) | 1,587.5 | `Length.EmuPerMasterUnit` (a `double`) |

A pixel has no fixed size. Its size depends on the DPI that you pass.

## 3. Creating lengths

Each `From` method names the unit. A `double` argument is multiplied by the exact constant in double precision. The result is rounded once to the nearest EMU, with ties away from zero (FR-CORE-020, FR-CORE-004).

```csharp
using System.Globalization;
using PowerSharp.Primitives;

Length width = Length.FromInches(13.333);
Length height = Length.FromMillimeters(190.5);
Length gap = Length.FromPoints(0.5);
Console.WriteLine($"width {width.Emu} height {height.Emu} gap {gap.Emu}");
Console.WriteLine($"gap in points {gap.ToPoints()}");
Console.WriteLine(width);
Console.WriteLine(Length.FromPixels(96, 96).Emu);
Console.WriteLine(Length.FromPixels(1, 96).Emu);
```

Output:

```text
width 12191695 height 6858000 gap 6350
gap in points 0.5
12191695 EMU
914400
9525
```

`Length.From(value, unit, dpi)` takes any `LengthUnit` (FR-CORE-029). It gives the same result as the unit-specific method. The `dpi` argument is checked only for `LengthUnit.Pixel`.

## 4. Exact conversions

The integral units convert without rounding when the input is an integer (FR-CORE-021).

```csharp
Console.WriteLine(Length.FromTwips(20).Emu);
Console.WriteLine(Length.FromCentipoints(7200).Emu);
Console.WriteLine(Length.FromMasterUnits(576).Emu);
Console.WriteLine(Length.FromMasterUnits(1).Emu);
Console.WriteLine(Length.FromHundredthsOfMillimeter(1000).Emu);
```

Output:

```text
12700
914400
914400
1588
360000
```

`FromTwips`, `FromCentipoints` and `FromHundredthsOfMillimeter` multiply in 64-bit integer arithmetic. They throw `OverflowException` when the result does not fit. `FromMasterUnits` gives 1,587.5 EMU for one master unit. It rounds that half EMU away from zero, so one master unit is 1,588 EMU.

## 5. Reading values

`ToPoints`, `ToInches`, `ToCentimeters`, `ToMillimeters`, `ToPicas`, `ToPixels` and `To(unit, dpi)` return `emu / constant` in double precision (FR-CORE-024). They do not round. A whole number of the unit gives an exact result.

```csharp
Length a = Length.From(2.54, LengthUnit.Centimeter);
Console.WriteLine($"{a.Emu} {a.To(LengthUnit.Inch)} {a.To(LengthUnit.Pixel, 300)}");
```

Output:

```text
914400 1 300
```

The integral reads (`ToTwips`, `ToCentipoints`, `ToHundredthsOfMillimeter`, `ToMasterUnits`) return a `long`. Each takes a `RoundingMode`. The default is `NearestAwayFromZero` (FR-CORE-026).

### 5.1 Rounding modes

This sample converts 900 EMU, which is 2.5 hundredths of a millimeter. The result depends on the mode.

```csharp
Length half = new Length(900); // 2.5 hundredths of a millimeter
foreach (RoundingMode mode in Enum.GetValues<RoundingMode>())
{
    Console.WriteLine($"{mode}: {half.ToHundredthsOfMillimeter(mode)}");
}
Length negativeHalf = new Length(-900);
Console.WriteLine($"negative NearestAwayFromZero: {negativeHalf.ToHundredthsOfMillimeter()}");
Console.WriteLine($"negative Floor: {negativeHalf.ToHundredthsOfMillimeter(RoundingMode.Floor)}");
```

Output:

```text
NearestAwayFromZero: 3
NearestEven: 2
TowardZero: 2
Floor: 2
Ceiling: 3
negative NearestAwayFromZero: -3
negative Floor: -3
```

| Mode | 2.5 gives | −2.5 gives | 2.1 gives | −2.1 gives |
|---|---|---|---|---|
| `NearestAwayFromZero` (default) | 3 | −3 | 2 | −2 |
| `NearestEven` | 2 | −2 | 2 | −2 |
| `TowardZero` | 2 | −2 | 2 | −2 |
| `Floor` | 2 | −3 | 2 | −3 |
| `Ceiling` | 3 | −2 | 3 | −2 |

Use the default unless a format requires another rule. The directed modes differ on the other side: Ceiling turns 2.1 into 3, and Floor turns -2.1 into -3.

### 5.2 Page points

`ToPagePoints` is the only path from EMU to `float` page space. It computes `emu / 12,700.0` in double precision and converts to `float` once (FR-CORE-025).

```csharp
Console.WriteLine(new Length(12_700).ToPagePoints());
Console.WriteLine(new Length(1).ToPagePoints());
```

Output:

```text
1
7.874016E-05
```

Compute positions in EMU first. Convert to page points at the end. Do not add `float` values in page space and then convert again.

## 6. Parsing literals

`Length.Parse`, `Angle.Parse` and `Ratio.Parse` read a literal. `TryParse` returns `false` instead of throwing. The parsers use exact decimal arithmetic and do not depend on the culture. Units are matched in ASCII, case-insensitively.

| Type | Accepted forms | Bare number means | Rejected |
|---|---|---|---|
| `Length` | integer, or a number with `emu`, `pt`, `in`, `cm`, `mm`, `pc` or `px` | integer EMU | `%`, a bare decimal, other units such as `tw` |
| `Angle` | number, or a number with `deg`, `turn` or `rad` | degrees | other units |
| `Ratio` | number, or a number with `%` | fraction (0.75 is 75%) | a space before `%`, other units |

A `Length` with a unit may have a space before the unit. A plus sign needs a unit. Leading and trailing white space is ignored. A literal is limited to 256 characters after trimming. `rad` is the only unit that goes through a `double`.

```csharp
Console.WriteLine(Length.Parse("2.54cm").Emu);
Console.WriteLine(Length.Parse("914400").Emu);
Console.WriteLine(Length.Parse("12 PT").Emu);
Console.WriteLine(Length.Parse("0.5pt").Emu);
Console.WriteLine(Length.TryParse("1.5", null, out Length bareDecimal) + " " + bareDecimal.Emu);
Console.WriteLine(Length.TryParse("50%", null, out Length percent) + " " + percent.Emu);
Console.WriteLine(Length.TryParse("1.5tw", null, out Length twip) + " " + twip.Emu);
```

Output:

```text
914400
914400
152400
6350
False 0
False 0
False 0
```

`TryParse` has a `string` overload and a `ReadOnlySpan<char>` overload. The provider argument is ignored, so `null` is valid. A `%` length needs a reference dimension, and the parser does not have one, so it fails.

## 7. Angles

An `Angle` stores units of 1/60,000 degree (FR-CORE-040). A full turn is 21,600,000 units.

```csharp
Angle quarter = Angle.FromDegrees(90);
Console.WriteLine($"{quarter.Units} {quarter.Degrees} {quarter.Radians}");
Console.WriteLine(Angle.FromDegrees(45.5));
Console.WriteLine(Angle.Parse("0.5turn").Units);
Console.WriteLine(Angle.Parse("45").Units);
Console.WriteLine(Angle.Parse("1rad").Units);
Console.WriteLine(new Angle(21_600_000 + 5_400_000).Normalize().Units);
Console.WriteLine(new Angle(21_600_000 + 5_400_000).NormalizeSigned().Units);
Console.WriteLine(new Angle(21_600_000 + 5_400_000).Units);
(double sin, double cos) = Angle.FromDegrees(90).SinCos();
Console.WriteLine($"{sin} {cos}");
```

Output:

```text
5400000 90 1.5707963267948966
45.5deg
10800000
2700000
3437747
5400000
5400000
27000000
1 0
```

- `FromDegrees` and `FromRadians` round to the nearest unit, with ties away from zero (FR-CORE-041).
- `Normalize` maps a value to [0, 360°). `NormalizeSigned` maps it to (−180°, 180°] (FR-CORE-042).
- The constructor and the operators do not normalize. A value of 27,000,000 stays 27,000,000 until you call `Normalize` (FR-CORE-046).
- `SinCos` returns exact values for multiples of 90°. Other angles use `DeterministicMath` (FR-CORE-044).

## 8. Ratios

A `Ratio` is the ECMA-376 percentage type (`ST_Percentage`). 100,000 units is 100%.

```csharp
Ratio threeQuarters = Ratio.FromPercent(75);
Console.WriteLine($"{threeQuarters.Units} {threeQuarters} {threeQuarters.ToFraction()}");
Console.WriteLine(Ratio.FromFraction(0.125));
Console.WriteLine(Ratio.Parse("0.75").Units);
Console.WriteLine(Ratio.Parse("12.5%").Units);
Console.WriteLine(Ratio.TryParse("12.5 %", null, out Ratio spaced) + " " + spaced.Units);
Console.WriteLine(Ratio.FromPercent(50).Of(Length.FromInches(2)).Emu);
Console.WriteLine(Ratio.FromPercent(33.333).Of(new Length(1000)).Emu);
```

Output:

```text
75000 75% 0.75
12.5%
75000
12500
False 0
914400
333
```

- `FromPercent` and `FromFraction` round to the nearest unit (FR-CORE-061).
- `Of(Length)` computes `emu × units / 100,000` with a 128-bit intermediate. It rounds the result once, with ties away from zero (FR-CORE-062). The example gives 333 for 33.333% of 1,000 EMU, because 333.33 rounds to 333.
- `ToString` gives up to three decimals with no trailing zeros, for example `12.5%`.

## 9. Rational

`Rational` is the ECMA-376 type `CT_Ratio`. It holds a numerator and a denominator, such as a view scale. It is not a percentage. Use `Ratio` for `ST_Percentage` values.

```csharp
Rational scale = new Rational(100, 100);
Rational one = new Rational(1, 1);
Console.WriteLine($"{scale == one} {scale.ValueEquals(one)} {scale.Reduce()} {scale.ToDouble()}");
Console.WriteLine(new Rational(2, -4).Reduce());
Console.WriteLine(new Rational(0, 0).ValueEquals(new Rational(0, 0)));
try
{
    _ = new Rational(3, 0).ToDouble();
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"InvalidOperationException: {ex.Message}");
}
```

Output:

```text
False True Rational { Numerator = 1, Denominator = 1 } 1
Rational { Numerator = -1, Denominator = 2 }
True
InvalidOperationException: A rational number with a zero denominator has no value.
```

- `==` compares the pair as written. `100/100` and `1/1` are different values to `==`.
- `ValueEquals` compares the numbers. Use it to ask whether two pairs have the same value.
- `Reduce` gives the lowest terms, with the sign on the numerator.
- `ToDouble` throws when the denominator is zero. The spec says a reader keeps such a pair, reports PS0430 and treats the pair as 1/1 (FR-CORE-066). This type does not report anything.

## 10. Formatting

`ToString()` gives the invariant form. For a length this is the EMU count and the word `EMU`. The formats below use an optional decimal count from 0 to 9.

```csharp
Console.WriteLine(Length.FromPoints(18).ToString("pt", CultureInfo.InvariantCulture));
Console.WriteLine(Length.FromPoints(18).ToString("pt2", CultureInfo.InvariantCulture));
Console.WriteLine(Length.FromInches(1).ToString("in", CultureInfo.InvariantCulture));
Console.WriteLine(Length.FromInches(1).ToString("E", CultureInfo.InvariantCulture));
Console.WriteLine(Angle.FromDegrees(45.5).ToString());
Console.WriteLine(Ratio.FromPercent(12.5).ToString());
```

Output:

```text
18pt
18pt
1in
914400
45.5deg
12.5%
```

| Type | Format | Result |
|---|---|---|
| `Length` | none, `G` | `914400 EMU` |
| `Length` | `E` | `914400` (EMU integer) |
| `Length` | `pt`, `in`, `cm`, `mm`, `pc`, `px`, with optional count such as `pt2` | number and unit, trailing zeros removed. Default is six decimals |
| `Angle` | none, `G` or `deg`, with optional count | `45.5deg`. Default is five decimals |
| `Ratio` | none, `G` or `%`, with optional count | `12.5%`. Default is three decimals |

`Length.ToString(format, provider)` takes both arguments, so pass `null` or `CultureInfo.InvariantCulture`. The provider is ignored, and the text never depends on the culture.

## 11. Errors

| Call | Result |
|---|---|
| `From*` with a NaN or an infinite value | `ArgumentOutOfRangeException` |
| `FromPixels` or `ToPixels` with a DPI that is not finite and above zero | `ArgumentOutOfRangeException` |
| `FromTwips` with a result outside 64 bits | `OverflowException` |
| `Angle.FromDegrees` outside the 32-bit range | `ArgumentOutOfRangeException` |
| `*` or `/` by a `double` that is NaN or infinite (and `/` by zero) | `ArgumentOutOfRangeException` |
| `Parse` with a bad literal | `FormatException` |

```csharp
void Try(string label, Action action)
{
    try
    {
        action();
        Console.WriteLine($"{label}: no exception");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{label}: {ex.GetType().Name}");
    }
}
Try("FromPoints(NaN)", () => _ = Length.FromPoints(double.NaN));
Try("FromPixels(1, 0)", () => _ = Length.FromPixels(1, 0));
Try("FromTwips(long.MaxValue)", () => _ = Length.FromTwips(long.MaxValue));
Try("Angle.FromDegrees(1e12)", () => _ = Angle.FromDegrees(1e12));
Try("Ratio.FromPercent(double.PositiveInfinity)", () => _ = Ratio.FromPercent(double.PositiveInfinity));
Try("Length.Parse(\"bad\")", () => _ = Length.Parse("bad"));
Try("Length.Parse(\"12 pt\")", () => _ = Length.Parse("12 pt"));
Console.WriteLine(Length.TryParse("bad", null, out Length none) + " " + none.Emu);
Try("Length * NaN", () => _ = Length.FromInches(1) * double.NaN);
Try("Length / 0", () => _ = Length.FromInches(1) / 0.0);
Console.WriteLine(Length.FromInches(1) * 0.5);
Console.WriteLine(Length.FromPoints(12) / 2.0);
```

Output:

```text
FromPoints(NaN): ArgumentOutOfRangeException
FromPixels(1, 0): ArgumentOutOfRangeException
FromTwips(long.MaxValue): OverflowException
Angle.FromDegrees(1e12): ArgumentOutOfRangeException
Ratio.FromPercent(double.PositiveInfinity): ArgumentOutOfRangeException
Length.Parse("bad"): FormatException
Length.Parse("12 pt"): no exception
False 0
Length * NaN: ArgumentOutOfRangeException
Length / 0: ArgumentOutOfRangeException
457200 EMU
76200 EMU
```

## 12. Rules to follow

1. Keep values in their unit type. Do not pass a bare `double` for a length.
2. Use `RoundingMode.NearestAwayFromZero` unless a file format needs another rule.
3. Compute geometry in EMU or in `double`. Convert to page points once, with `ToPagePoints`.
4. Read a `CT_Ratio` pair as a `Rational`. Do not turn it into a `Ratio`.
5. Use `TryParse` for input you do not control. Use `Parse` when a bad value is a programming error.

## References

- Spec 04 §3.2 (types), §4.1–§4.4 (requirements), §6.1–§6.4 (rounding and normalization), §6.13 (literal grammar).
- Requirement IDs: FR-CORE-001 to FR-CORE-029, FR-CORE-040 to FR-CORE-046, FR-CORE-060 to FR-CORE-066, FR-CORE-010, FR-CORE-007.
