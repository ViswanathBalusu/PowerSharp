# Colors

Status: draft · Task: [T04.15.02](../../backlog/E04-core-primitives.md) · Spec: [04 §3.4, §4.7–§4.10, §6.5–§6.11](../../spec/04-core-primitives.md) · Requirement: IR-CORE-002

This article explains the color model of `PowerSharp.Primitives.Colors`. It covers declared and resolved colors, the color models, the transforms, resolution, system colors and the text forms. Every code sample compiles against `PowerSharp.Primitives` and prints the output shown.

Color literals are in section 10.

## 1. Declared and resolved colors

A color in a file is declared. It can refer to a theme slot, and it can carry transforms. A `ColorSpec` holds that declared form. It is immutable and has value equality (FR-CORE-132).

A resolved color is a concrete color for one rendering context. A `ColorF` holds it. Its components are gamma-encoded sRGB floats in [0, 1], with straight alpha (FR-CORE-142).

To resolve a spec, you pass a context. The context answers which color a theme slot has. The rules are in section 5.

C# requires type declarations to come after top-level statements. In a top-level Program.cs, put the ThemeContext class at the end of the file, below the statements that use it.

```csharp
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

// A theme context: a dictionary of scheme slots. It implements IColorContext.
sealed class ThemeContext : IColorContext
{
    private readonly Dictionary<SchemeColor, ColorSpec> _slots = new();

    public ThemeContext() { }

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
```

The statements below use the context. They go above the class in Program.cs:

```csharp
var theme = new ThemeContext()
    .Set(SchemeColor.Text1, ColorSpec.FromHex("000000"))
    .Set(SchemeColor.Background1, ColorSpec.FromHex("FFFFFF"))
    .Set(SchemeColor.Accent1, ColorSpec.FromHex("4472C4"));

ColorSpec declared = ColorSpec.FromScheme(SchemeColor.Accent1).Darker(Ratio.FromPercent(25));
Console.WriteLine($"declared: {declared}");
Console.WriteLine($"transforms: {declared.Transforms.Count} {declared.Transforms[0].ElementName} {declared.Transforms[0].RatioValue}");
ColorF resolved = ColorResolver.Resolve(declared, theme);
Console.WriteLine($"resolved: {ColorText.Format(resolved, ColorTextFormat.Hex6)}");
```

Output:

```text
declared: Scheme accent1 +1 transforms
transforms: 1 lumMod 75%
resolved: 2F5597
```

`ColorSpec.ToString()` is a debug text. Use `ColorText.Format` for the color value.

## 2. Color models

`ColorKind` lists the models. Each one has a factory on `ColorSpec` (FR-CORE-130, FR-CORE-133).

| Kind | Factory | Meaning |
|---|---|---|
| `Srgb` | `FromSrgb(r, g, b)`, `FromSrgb(Rgb24)`, `FromHex("4472C4")` | Gamma-encoded RGB bytes. `FromHex` takes six hex digits, with an optional leading `#` and either case. Anything else throws `FormatException` |
| `ScRgb` | `FromScRgb(r, g, b)` | Three `Ratio` values in linear light. 0 to 100% |
| `Hsl` | `FromHsl(hue, saturation, luminance)` | Hue as an `Angle`, saturation and luminance as `Ratio` values |
| `Scheme` | `FromScheme(SchemeColor)` | A theme slot. The context supplies the color |
| `System` | `FromSystem(SystemColor, lastColor?)` | An operating-system color name, with an optional recorded value |
| `Preset` | `FromPreset(PresetColor)` | A named color from the schema table, such as `CornflowerBlue` |
| `Unknown` | `FromUnknown(token)` | A token that no model recognizes. The token is kept for writing |

```csharp
Console.WriteLine(ColorText.Format(ColorResolver.Resolve(ColorSpec.FromPreset(PresetColor.CornflowerBlue), theme), ColorTextFormat.Hex6));
Console.WriteLine(ColorText.Format(ColorResolver.Resolve(ColorSpec.FromHsl(Angle.FromDegrees(210), Ratio.FromPercent(60), Ratio.FromPercent(50)), theme), ColorTextFormat.Hex6));
Console.WriteLine(ColorText.Format(ColorResolver.Resolve(ColorSpec.FromScRgb(Ratio.FromPercent(50), Ratio.FromPercent(50), Ratio.FromPercent(50)), theme), ColorTextFormat.Hex6));
Console.WriteLine(ColorSpec.FromHex("#4472c4").Equals(ColorSpec.FromHex("4472C4")));
```

Output:

```text
6495ED
3380CC
BCBCBC
True
```

The scRGB components are linear light. The 50% value resolves to `BC` (188) in the encoded sRGB output.

## 3. Transforms

A `ColorSpec` holds an ordered list of transforms, in document order. Repeats are allowed (FR-CORE-131). Each transform has a kind and a value. The value is a `Ratio` or an `Angle`, or none. Factory methods check the range of the value (FR-CORE-161). For example, ColorTransform.Tint(Ratio.FromPercent(200)) throws ArgumentOutOfRangeException. Each kind has one element name in the schema (FR-CORE-160, FR-CORE-162).

The engine applies the transforms in list order to a running color. It starts from the base color (FR-CORE-163). The running color stays in double precision between steps, and only the final result is clamped and converted (FR-CORE-173).

### 3.1 The 28 transform kinds

The table lists every `ColorTransformKind` in schema order. The example applies one transform to `4472C4` with the value shown. The result is `ColorTextFormat.Hex8`, so the alpha byte appears last.

| Element | Kind | Value | Space | Effect on each component | Example result |
|---|---|---|---|---|---|
| `tint` | `Tint` | ratio | linear | c' = 1 − (1 − c) × v | `tint(50%)` gives `C0C9E4FF` |
| `shade` | `Shade` | ratio | linear | c' = c × v | `shade(75%)` gives `3B64ACFF` |
| `comp` | `Complement` | none | encoded | c' = max + min − c | `comp` gives `C49644FF` |
| `inv` | `Inverse` | none | linear | c' = 1 − c | `inv` gives `F8EBB3FF` |
| `gray` | `Gray` | none | linear | Y = 0.2126 R + 0.7152 G + 0.0722 B, set on all three | `gray` gives `737373FF` |
| `alpha` | `Alpha` | ratio | alpha | A' = v | `alpha(50%)` gives `4472C480` |
| `alphaOff` | `AlphaOffset` | ratio | alpha | A' = A + v, clamped to [0, 1] | `alphaOff(-20%)` gives `4472C4CC` |
| `alphaMod` | `AlphaModulation` | ratio | alpha | A' = A × v | `alphaMod(50%)` gives `4472C480` |
| `hue` | `Hue` | angle | HSL | H' = v | `hue(180deg)` gives `44C4C4FF` |
| `hueOff` | `HueOffset` | angle | HSL | H' = H + v | `hueOff(30deg)` gives `5644C4FF` |
| `hueMod` | `HueModulation` | ratio | HSL | H' = H × v | `hueMod(50%)` gives `5BC444FF` |
| `sat` | `Saturation` | ratio | HSL | S' = v | `sat(50%)` gives `4773C1FF` |
| `satOff` | `SaturationOffset` | ratio | HSL | S' = S + v | `satOff(10%)` gives `386FD0FF` |
| `satMod` | `SaturationModulation` | ratio | HSL | S' = S × v | `satMod(50%)` gives `647BA4FF` |
| `lum` | `Luminance` | ratio | HSL | L' = v | `lum(50%)` gives `3D6DC2FF` |
| `lumOff` | `LuminanceOffset` | ratio | HSL | L' = L + v | `lumOff(10%)` gives `6B8FD0FF` |
| `lumMod` | `LuminanceModulation` | ratio | HSL | L' = L × v | `lumMod(75%)` gives `2F5597FF` |
| `red` | `Red` | ratio | linear | R' = v | `red(50%)` gives `BC72C4FF` |
| `redOff` | `RedOffset` | ratio | linear | R' = R + v | `redOff(10%)` gives `6F72C4FF` |
| `redMod` | `RedModulation` | ratio | linear | R' = R × v | `redMod(50%)` gives `2F72C4FF` |
| `green` | `Green` | ratio | linear | G' = v | `green(50%)` gives `44BCC4FF` |
| `greenOff` | `GreenOffset` | ratio | linear | G' = G + v | `greenOff(10%)` gives `448DC4FF` |
| `greenMod` | `GreenModulation` | ratio | linear | G' = G × v | `greenMod(50%)` gives `4452C4FF` |
| `blue` | `Blue` | ratio | linear | B' = v | `blue(50%)` gives `4472BCFF` |
| `blueOff` | `BlueOffset` | ratio | linear | B' = B + v | `blueOff(10%)` gives `4472D3FF` |
| `blueMod` | `BlueModulation` | ratio | linear | B' = B × v | `blueMod(50%)` gives `44728FFF` |
| `gamma` | `Gamma` | none | encode | c' = sRGB encode(c), input treated as linear | `gamma` gives `8DB2E3FF` |
| `invGamma` | `InverseGamma` | none | decode | c' = sRGB decode(c) | `invGamma` gives `0F2B8DFF` |

"Space" tells you which values a step reads:

- **linear**: each component is decoded from sRGB, changed, and encoded again (section 3.2).
- **encoded**: the step works on the gamma-encoded components as they are.
- **alpha**: only the alpha channel changes.
- **HSL**: the color is converted to hue, saturation and luminance, changed, and converted back.

The example results were computed by the code in this article. A `ratio` value is a percentage. An `angle` value is in degrees.

### 3.2 Linear light

The `tint`, `shade`, `inv`, `gray` and the red, green and blue families decode each component with the sRGB transfer function before the step. They encode it again afterwards (FR-CORE-164, FR-CORE-171). This is the default that spec §6.8 records. The vectors in section 4 do not test it, because they only use the HSL luminance transforms. Spec §6.10 and open question 2 leave the linear-light choice to a calibration that is not done yet.

### 3.3 Lighter and Darker

`Lighter` and `Darker` append the pairs that PowerPoint writes for its palette variants. Both return a new `ColorSpec`.

| Call | Appends |
|---|---|
| `Lighter(amount)` | `lumMod(1 − amount)`, then `lumOff(amount)` |
| `Darker(amount)` | `lumMod(1 − amount)` |

```csharp
ColorSpec accent = ColorSpec.FromHex("4472C4");
ColorSpec lighter = ColorSpec.FromSrgb(0x44, 0x72, 0xC4).Lighter(Ratio.FromPercent(40));
foreach (ColorTransform t in lighter.Transforms)
{
    Console.WriteLine($"lighter: {t.ElementName} {t.RatioValue}");
}
Console.WriteLine($"lighter result: {ColorText.Format(ColorResolver.Resolve(lighter, theme), ColorTextFormat.Hex6)}");
ColorSpec darker = ColorSpec.FromScheme(SchemeColor.Accent1).Darker(Ratio.FromPercent(25));
Console.WriteLine($"darker result: {ColorText.Format(ColorResolver.Resolve(darker, theme), ColorTextFormat.Hex6)}");
```

Output:

```text
lighter: lumMod 60%
lighter: lumOff 40%
lighter result: 8FAADC
darker result: 2F5597
```

`Lighter` and `Darker` take an amount from 0% to 100%. Other values throw `ArgumentOutOfRangeException`.

`WithAlpha(alpha)` replaces any existing alpha transforms with one `alpha` transform (FR-CORE-134). Its value must be from 0% to 100%.

### 3.4 Limits

A color can hold any number of transforms. The resolver applies at most 256 of them (FR-CORE-177). The rest are kept but not applied, and the resolver reports PS0407 once.

## 4. Quick calibration check

These are the spec §6.10 vectors that the resolver reproduces exactly. The check uses the `ThemeContext` from section 1.

```csharp
ColorSpec accentBase = ColorSpec.FromHex("4472C4");
Console.WriteLine($"4472C4 lumMod60 lumOff40: {ColorText.Format(ColorResolver.Resolve(accentBase.Lighter(Ratio.FromPercent(40)), theme), ColorTextFormat.Hex6)}");
Console.WriteLine($"4472C4 lumMod75: {ColorText.Format(ColorResolver.Resolve(accentBase.Darker(Ratio.FromPercent(25)), theme), ColorTextFormat.Hex6)}");
Console.WriteLine($"4472C4 lumMod50: {ColorText.Format(ColorResolver.Resolve(accentBase.Darker(Ratio.FromPercent(50)), theme), ColorTextFormat.Hex6)}");
Console.WriteLine($"000000 lumMod85 lumOff15: {ColorText.Format(ColorResolver.Resolve(ColorSpec.FromHex("000000").Lighter(Ratio.FromPercent(15)), theme), ColorTextFormat.Hex6)}");
Console.WriteLine($"FFFFFF lumMod85: {ColorText.Format(ColorResolver.Resolve(ColorSpec.FromHex("FFFFFF").Darker(Ratio.FromPercent(15)), theme), ColorTextFormat.Hex6)}");
```

Output:

```text
4472C4 lumMod60 lumOff40: 8FAADC
4472C4 lumMod75: 2F5597
4472C4 lumMod50: 203864
000000 lumMod85 lumOff15: 262626
FFFFFF lumMod85: D9D9D9
```

The five values match the expected vectors of spec §6.10 exactly. The spec asks for ±1 per channel.

## 5. Resolution

`ColorResolver.Resolve(spec, context)` returns the `ColorF`. `ColorResolver.Explain` returns a `ColorResolution` with the same color, plus the base color, each step, and the diagnostic codes (FR-CORE-190, FR-CORE-196).

The resolver works in this order (spec §6.9):

1. Take the base color for the kind of the spec.
2. For a scheme color, ask the context for the slot. Resolve the slot's spec, which applies its transforms. Then apply the transforms of the referencing spec.
3. Apply the transforms in order, up to the limit in section 3.4.
4. Clamp the result and convert it to `ColorF`.

Resolution has a depth limit of 8 and no cycles. A reference that goes deeper than 8 levels, or that loops, resolves to opaque black (FR-CORE-192). Resolution does not query the operating system or depend on the culture (FR-CORE-194, FR-CORE-197).

The context is the object you pass as `IColorContext`. Its `GetSchemeColor(slot)` returns the theme color after the color map. For `SchemeColor.PlaceholderColor` it returns the style color in scope. When it returns `null`, the slot is missing.

```csharp
ColorResolution explained = ColorResolver.Explain(ColorSpec.FromScheme(SchemeColor.Accent1).Darker(Ratio.FromPercent(25)), theme);
Console.WriteLine($"explain color: {ColorText.Format(explained.Color, ColorTextFormat.Hex6)} base: {ColorText.Format(explained.BaseColor, ColorTextFormat.Hex6)}");
foreach (ColorResolutionStep step in explained.Steps)
{
    Console.WriteLine($"step depth {step.Depth} base {step.IsBase} transform {step.Transform?.ElementName ?? "none"}");
}
Console.WriteLine($"explain diagnostics: {explained.HasDiagnostics}");
```

Output:

```text
explain color: 2F5597 base: 4472C4
step depth 1 base True transform none
step depth 0 base False transform lumMod
explain diagnostics: False
```

The steps list the base of the referenced slot first (depth 1). Then the transforms of the referencing spec follow (depth 0).

## 6. Diagnostics during resolution

The resolver raises these codes. They appear in `ColorResolution.DiagnosticCodes`. Each code is listed in [the code catalog](../../reference/codes.md). When you pass a `DiagnosticsReporter`, the resolver also reports them to it (chapter 05).

| Code | Name | Raised when | Result |
|---|---|---|---|
| PS0401 | ColorResolutionCycle | A scheme reference loops, or goes deeper than 8 levels | opaque black |
| PS0402 | UnknownColorToken | An unknown model, preset, scheme slot or system name | opaque black. The token is kept |
| PS0403 | ColorValueOutOfRange | A base value is outside its range, or a transform is outside its schema range | the resolver clamps the value it uses. The stored value is kept as read |
| PS0404 | SchemeColorUnavailable | The context returns `null` for a slot | opaque black |
| PS0405 | PlaceholderColorWithoutContext | `phClr` is used where no style supplies a color | opaque black |
| PS0407 | TooManyColorTransforms | More than 256 transforms | the extra transforms are not applied |

The examples below show each code.

```csharp
var empty = new ThemeContext();
ColorResolution missingSlot = ColorResolver.Explain(ColorSpec.FromScheme(SchemeColor.Accent2), empty);
Console.WriteLine($"missing slot: {ColorText.Format(missingSlot.Color, ColorTextFormat.Hex6)} codes: {string.Join(",", missingSlot.DiagnosticCodes)}");
ColorResolution placeholder = ColorResolver.Explain(ColorSpec.FromScheme(SchemeColor.PlaceholderColor), empty);
Console.WriteLine($"placeholder: {ColorText.Format(placeholder.Color, ColorTextFormat.Hex6)} codes: {string.Join(",", placeholder.DiagnosticCodes)}");
var cyclic = new ThemeContext().Set(SchemeColor.Accent1, ColorSpec.FromScheme(SchemeColor.Accent1));
ColorResolution cycle = ColorResolver.Explain(ColorSpec.FromScheme(SchemeColor.Accent1), cyclic);
Console.WriteLine($"cycle: {ColorText.Format(cycle.Color, ColorTextFormat.Hex6)} codes: {string.Join(",", cycle.DiagnosticCodes)}");
ColorResolution unknown = ColorResolver.Explain(ColorSpec.FromUnknown("notAColor"), empty);
Console.WriteLine($"unknown token: {ColorText.Format(unknown.Color, ColorTextFormat.Hex6)} codes: {string.Join(",", unknown.DiagnosticCodes)} kept: {ColorSpec.FromUnknown("notAColor").UnknownToken}");
ColorResolution outOfRange = ColorResolver.Explain(ColorSpec.FromScRgb(Ratio.FromPercent(150), Ratio.FromPercent(0), Ratio.FromPercent(0)), empty);
Console.WriteLine($"out of range: {ColorText.Format(outOfRange.Color, ColorTextFormat.Hex6)} codes: {string.Join(",", outOfRange.DiagnosticCodes)}");
```

Output:

```text
missing slot: 000000 codes: PS0404
placeholder: 000000 codes: PS0405
cycle: 000000 codes: PS0401
unknown token: 000000 codes: PS0402 kept: notAColor
out of range: FF0000 codes: PS0403
```

PS0406 and PS0410 to PS0430 belong to the readers, writers and value codecs (spec 04 §8). The resolver does not raise them. See the code catalog for their text.

## 7. System colors

A `System` spec names an operating-system color, such as `WindowText`. The library does not query the operating system (FR-CORE-194). The value comes from the first source that has one:

1. The `lastColor` recorded in the spec, when `SystemColorPolicy.PreferLastColor` is `true` (the default).
2. The `Overrides` of the policy.
3. The built-in table, which `SystemColorTable` holds (spec §6.11).

```csharp
ColorSpec windowText = ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(10, 20, 30));
Console.WriteLine($"system with lastClr: {ColorText.Format(ColorResolver.Resolve(windowText, empty), ColorTextFormat.Hex6)}");
Console.WriteLine($"system without lastClr: {ColorText.Format(ColorResolver.Resolve(ColorSpec.FromSystem(SystemColor.WindowText), empty), ColorTextFormat.Hex6)}");
var preferTable = new ThemeContext { SystemColors = new SystemColorPolicy(PreferLastColor: false) };
Console.WriteLine($"system table: {ColorText.Format(ColorResolver.Resolve(windowText, preferTable), ColorTextFormat.Hex6)}");
var overridden = new ThemeContext
{
    SystemColors = new SystemColorPolicy(false, new Dictionary<SystemColor, Rgb24> { [SystemColor.WindowText] = new Rgb24(1, 2, 3) }),
};
Console.WriteLine($"system override: {ColorText.Format(ColorResolver.Resolve(windowText, overridden), ColorTextFormat.Hex6)}");
```

Output:

```text
system with lastClr: 0A141E
system without lastClr: 000000
system table: 000000
system override: 010203
```

## 8. Text forms

`ColorText.Format` writes a `ColorF` as text. It quantizes each component first (section 9). The text does not depend on the culture (FR-CORE-213).

| `ColorTextFormat` | Text | Notes |
|---|---|---|
| `Hex6` | `RRGGBB`, uppercase | No alpha |
| `Hex8` | `RRGGBBAA`, uppercase | Always writes alpha |
| `CssHex` | `#rrggbb`, or `#rrggbbaa` when alpha is below 1 | Lowercase |
| `CssRgb` | `rgb(r g b / a)` | Alpha is written as a decimal from 0 to 1 |
| `Vml` | `#rrggbb` | Lowercase, no alpha |

```csharp
ColorF translucent = new ColorF(1f, 0f, 0f, 0.5f);
Console.WriteLine(ColorText.Format(translucent, ColorTextFormat.Hex6));
Console.WriteLine(ColorText.Format(translucent, ColorTextFormat.Hex8));
Console.WriteLine(ColorText.Format(translucent, ColorTextFormat.CssHex));
Console.WriteLine(ColorText.Format(translucent, ColorTextFormat.CssRgb));
Console.WriteLine(ColorText.Format(translucent, ColorTextFormat.Vml));
Console.WriteLine(ColorText.Format(new ColorF(1f, 0f, 0f, 1f), ColorTextFormat.CssHex));
Console.WriteLine(ColorText.Format(new ColorF(1f, 0f, 0f, 1f), ColorTextFormat.CssRgb));
```

Output:

```text
FF0000
FF000080
#ff000080
rgb(255 0 0 / 0.5)
#ff0000
#ff0000
rgb(255 0 0 / 1)
```

`ColorText.TryFormat` writes into a `Span<char>` and returns `false` when the span is too small.

## 9. Quantization

A backend that stores 8-bit colors needs a rule for each component. `Quantization` applies that rule. The rule clamps each component to [0, 1]. It then computes `round(c × 255)`, with ties away from zero (FR-CORE-198).

```csharp
Console.WriteLine(Quantization.ToByte(0.5));
Console.WriteLine(Quantization.ToByte(1.0 / 255.0 * 0.5));
Console.WriteLine(Quantization.ToRgb24(ColorResolver.Resolve(accent, theme)).ToHex());
Console.WriteLine(Quantization.ToRgba32(0.5, 0.25, 1.0, 2.0));
```

Output:

```text
128
1
4472C4
Rgba32 { R = 128, G = 64, B = 255, A = 255 }
```

Keep `ColorF` until the output encoder. Do not quantize earlier (RR-CORE-002). `Quantization.ToColorF` goes the other way, from bytes to floats.

## 10. Color literals

A color literal is a text form of a `ColorSpec` (spec 04 section 6.13): a base color and then transform calls.

| Base | Example |
|---|---|
| Hex (`#RGB`, `#RRGGBB`, `#RRGGBBAA`) | `#36c`, `#4472C480` |
| CSS functions | `rgb(68 114 196 / 50%)`, `hsl(210deg 50% 40%)` |
| Linear light | `scrgb(100% 0% 50%)` |
| Theme slot or alias | `accent1`, `tx1`, `background2` |
| Preset color | `cornflowerBlue` |
| System color | `sys:windowText` |

Names are matched without regard to case. Transforms follow the base, separated by spaces: `accent1 lumMod(75%) lumOff(10%)`. `lighter(40%)` and `darker(25%)` expand to the `lumMod` and `lumOff` pairs that PowerPoint writes.

`ColorText.TryParse` reads a literal and `ColorText.Describe` writes the canonical form:

```csharp
if (ColorText.TryParse("steelBlue lighter(40%)", out ColorSpec? spec, out ColorLiteralError error))
{
    Console.WriteLine(ColorText.Describe(spec)); // steelBlue lumMod(60%) lumOff(40%)
}
else
{
    Console.WriteLine($"{error.Failure} at {error.Position}");
}
```

Operations of the agent interface also accept a JSON object: `{ "scheme": "accent1", "transforms": [ { "lumMod": "75%" } ] }`. See [units.md](units.md) section 6 for length, angle and ratio literals.

## 11. Contrast and color difference

`ColorMetrics` holds the metrics that lint rules and tests use.

```csharp
ColorF white = Quantization.ToColorF(new Rgb24(255, 255, 255));
ColorF black = Quantization.ToColorF(new Rgb24(0, 0, 0));
Console.WriteLine($"contrast white/black {ColorMetrics.ContrastRatio(white, black)}");
Console.WriteLine($"contrast black/white {ColorMetrics.ContrastRatio(black, white)}");
Console.WriteLine($"luminance accent {ColorMetrics.RelativeLuminance(ColorResolver.Resolve(accent, theme))}");
ColorF accentColor = ColorResolver.Resolve(accent, theme);
Console.WriteLine($"DeltaE same {ColorMetrics.DeltaE2000(accentColor, accentColor)}");
Console.WriteLine($"DeltaE white/black {ColorMetrics.DeltaE2000(white, black)}");
```

Output:

```text
contrast white/black 21
contrast black/white 21
luminance accent 0.1724909373556742
DeltaE same 0
DeltaE white/black 100
```

- `RelativeLuminance` follows WCAG 2.2. It uses the sRGB decoding and the coefficients 0.2126, 0.7152 and 0.0722 (FR-CORE-210).
- `ContrastRatio` composites a translucent foreground over the background, then computes (L1 + 0.05) / (L2 + 0.05). The background is treated as opaque (FR-CORE-211).
- `DeltaE2000` computes CIEDE2000 with kL = kC = kH = 1 (FR-CORE-212).

Two helpers use a theme context. They search the theme or adjust a color for a contrast target.

```csharp
// Theme-aware metrics.
var metricsTheme = new ThemeContext()
    .Set(SchemeColor.Background1, ColorSpec.FromHex("FFFFFF"))
    .Set(SchemeColor.Text1, ColorSpec.FromHex("000000"))
    .Set(SchemeColor.Accent1, ColorSpec.FromHex("4472C4"));
var nearest = ColorMetrics.NearestSchemeColor(Quantization.ToColorF(new Rgb24(0x44, 0x72, 0xC5)), metricsTheme);
Console.WriteLine($"nearest: {nearest.Slot} {nearest.DeltaE}");
var noSlots = ColorMetrics.NearestSchemeColor(white, new ThemeContext());
Console.WriteLine($"nearest none: {noSlots.Slot} {noSlots.DeltaE}");
ColorF grayText = Quantization.ToColorF(new Rgb24(0x80, 0x80, 0x80));
ColorF fixedText = ColorMetrics.AdjustForContrast(grayText, white, 4.5);
Console.WriteLine($"adjusted: {ColorText.Format(fixedText, ColorTextFormat.Hex6)} ratio {ColorMetrics.ContrastRatio(fixedText, white)}");
Console.WriteLine($"already ok: {ColorText.Format(ColorMetrics.AdjustForContrast(black, white, 4.5), ColorTextFormat.Hex6)}");
Console.WriteLine($"unreachable: {ColorText.Format(ColorMetrics.AdjustForContrast(grayText, grayText, 30), ColorTextFormat.Hex6)}");
```

Output:

```text
nearest: Accent1 0.12337500734038657
nearest none: Unknown Infinity
adjusted: 777777 ratio 4.500000155650806
already ok: 000000
unreachable: 000000
```

- `NearestSchemeColor` searches the twelve theme slots (background, text, accent and hyperlink slots) by CIEDE2000. It skips slots that the context does not supply. With no usable slot it returns Unknown and positive infinity (FR-CORE-215).
- `AdjustForContrast` keeps hue and saturation and changes only the HSL lightness, by bisection. It returns the foreground unchanged when it already meets the target. When no lightness meets the target, it returns black or white, whichever has the higher ratio (FR-CORE-216).

## 12. Rules to follow

1. Keep the declared `ColorSpec` in the model. Resolve it only when you draw or export.
2. Resolve with the context of the element that is drawn: theme, color map and style in scope.
3. Use `Explain` when a user or an agent asks why a color looks the way it does.
4. Quantize once, at the output encoder.
5. Check contrast on the resolved color, not on the declared spec.

## References

- Spec 04 §3.4 (color model), §4.7–§4.10 (requirements), §6.5–§6.11 (algorithms, calibration, system and preset tables), §6.13 (literal grammar).
- Requirement IDs: FR-CORE-130 to FR-CORE-143, FR-CORE-160 to FR-CORE-177, FR-CORE-190 to FR-CORE-199, FR-CORE-210 to FR-CORE-216, FR-CORE-325.
