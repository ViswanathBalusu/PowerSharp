# 04. Core primitives: units, geometry, color

Status: Draft 0.1 · Area code: CORE · Epic: [E04](../backlog/E04-core-primitives.md) · Depends on: [00](00-overview.md), [01](01-architecture.md)

## 1. Scope

The value types and pure algorithms in `PowerSharp.Primitives` that every other chapter builds on.

In scope:

- **Units:** `Length` (EMU), `Angle` (1/60,000 degree), `Ratio` (1/100,000), `Rational` (numerator/denominator, `CT_Ratio`), unit conversions (points, inches, centimeters, millimeters, picas, twips, centipoints, hundredths of a millimeter, PPT master units, pixels at a DPI) and rounding.
- **Geometry primitives:** EMU points, sizes, rectangles and insets; relative rectangles (`CT_RelativeRect`); float page-space points, sizes and rectangles used by the display list ([03](03-display-list.md)); affine-transform helpers on `System.Numerics.Matrix3x2`; deterministic math; tolerances; ellipse angle helpers.
- **Color model:** unresolved color specifications (`ColorSpec`) for the six DrawingML color models, the 28 color transforms, resolution to concrete colors through a context supplied by themes ([08](08-themes-styles.md)), color spaces, the preset and system color tables, color metrics (WCAG 2.2 contrast, CIEDE2000) and color text forms.
- **Value codecs:** parsing and formatting of XML Schema and OOXML simple types: `xsd:boolean`, `ST_OnOff`, VML booleans, integers, decimals, doubles, coordinates with their ECMA-376 ranges, universal measures, angles, percentages (Transitional integers and Strict percent strings), hex colors, GUIDs, W3CDTF date-times, base64 and hex binary, escaped strings (`ST_Xstring`); ODF and CSS length strings; the attribute codecs of `CT_Point2D`, `CT_PositiveSize2D`, `CT_RelativeRect` and `CT_Ratio`.
- **Invariant formatting** rules used by every reader and writer.
- **DrawingML color mapping:** the read and write mapping of the color choice and color transform elements, shared by every chapter that stores colors.
- **AI surface:** the literal grammar for lengths, angles, ratios and colors used in agent operations, and how these values appear in `DeckView` ([38](38-ai-agent-interface.md)).

Out of scope:

- Theme color schemes, color maps and the slot lookup behind `schemeClr` ([08](08-themes-styles.md)); this chapter defines the contract themes implement (`IColorContext`).
- Fills, gradients and gradient stops ([10](10-fill-line-effects-3d.md)); path geometry ([03](03-display-list.md)); preset geometry formulas and guide evaluation ([09](09-shapes-geometry.md)).
- Text-specific units (font sizes in hundredths of a point, spacing points, bullet percentages) ([11](11-text-model.md)).
- ICC profile color management and image color conversion ([14](14-pictures-imaging.md)); raster compositing ([25](25-raster-backend.md)).
- Diagnostics infrastructure ([05](05-diagnostics-limits-resources.md)); XML readers, writers and Strict/Transitional namespace mapping ([06](06-packaging.md)).
- PPT binary color records (`OfficeArtCOLORREF`, [MS-ODRAW]) and ODF color attributes, which [22](22-ppt-binary-io.md) and [23](23-odp-io.md) map onto the types defined here.

## 2. Normative references

The newest published edition is normative ([ADR-0008](adr/0008-latest-standards-policy.md)); older editions are supported for reading.

| Reference | Used for |
|---|---|
| ECMA-376-1:2016 (5th edition; ISO/IEC 29500-1:2016), §20.1.2.3.1–§20.1.2.3.34 | Color elements `a:alpha` through `a:tint`: the six color models (`hslClr` §20.1.2.3.13, `prstClr` §20.1.2.3.22, `schemeClr` §20.1.2.3.29, `scrgbClr` §20.1.2.3.30, `srgbClr` §20.1.2.3.32, `sysClr` §20.1.2.3.33) and the 28 transforms |
| ECMA-376-1:2016, §20.1.10 (DrawingML simple types) | `ST_Coordinate`, `ST_CoordinateUnqualified`, `ST_Coordinate32`, `ST_Coordinate32Unqualified`, `ST_PositiveCoordinate`, `ST_PositiveCoordinate32`, `ST_Angle`, `ST_FixedAngle`, `ST_PositiveFixedAngle`, `ST_FOVAngle`, `ST_LineWidth`, `ST_PresetColorVal`, `ST_SchemeColorVal`, `ST_SystemColorVal`, and the Transitional decimal percentage types |
| ECMA-376-1:2016, §22.9.2 (shared simple types) | `ST_OnOff`, `ST_Percentage`, `ST_PositivePercentage`, `ST_FixedPercentage`, `ST_PositiveFixedPercentage`, `ST_UniversalMeasure`, `ST_PositiveUniversalMeasure`, `ST_HexColorRGB`, `ST_Guid`, `ST_Lang`, `ST_Xstring` |
| ECMA-376-1:2016, complex types `CT_Point2D`, `CT_PositiveSize2D`, `CT_RelativeRect`, `CT_Ratio` | Attribute codecs for points, sizes, relative rectangles and ratios |
| ECMA-376-4:2016, VML simple types `ST_TrueFalse`, `ST_TrueFalseBlank` | Booleans in legacy VML content |
| ECMA-376-1:2006 (1st edition) | Read support: integer-only percentages and the 1st-edition preset color tokens |
| [MS-OI29500] (latest revision) | Office deviations for color elements and simple types, cited per element in §5.4 |
| W3C XML Schema Definition Language (XSD) 1.1 Part 2: Datatypes (2012), §3.3 and §4.3.6 | Lexical spaces of `boolean`, `decimal`, `float`, `double`, `dateTime`, `hexBinary`, `base64Binary`; the `whiteSpace` facet. The ECMA-376 schemas use XSD 1.0, whose lexical spaces for these types are the same except that XSD 1.1 adds `+INF` |
| W3C Date and Time Formats (W3CDTF, 1997) | `dcterms:W3CDTF` date-times |
| W3C Extensible Markup Language (XML) 1.0 Fifth Edition (2008), §2.2 | Characters allowed in XML, for `ST_Xstring` escaping |
| IEC 61966-2-1:1999 with Amd 1:2003 (sRGB) | Transfer function between gamma-encoded and linear sRGB; sRGB primaries and D65 white |
| ICC.1:2022 (ICC profile format 4.4) | Profile connection space reference for color metrics (informative; color management is in [14](14-pictures-imaging.md)) |
| CIE 15:2018; ISO/CIE 11664-4:2019 (CIELAB); ISO/CIE 11664-6:2022 (CIEDE2000) | Color difference |
| W3C WCAG 2.2 (2023), definitions of relative luminance and contrast ratio | Contrast metric used by lint rule PSL3823 ([38](38-ai-agent-interface.md)) |
| W3C CSS Color Module Level 4 | Hex, `rgb()`, `hsl()` and named-color forms in agent literals |
| OASIS ODF 1.3 Part 3 (2021), datatype `length` | ODF and CSS length strings |
| IEEE 754-2019 | Binary floating-point semantics and rounding |
| RFC 9562 (2024) | UUID text form behind `ST_Guid` |
| RFC 4648 | Base64 |
| BCP 47 (RFC 5646) | Syntactic check of `ST_Lang` |

## 3. Concepts and model

### 3.1 Placement and invariants

All types live in `PowerSharp.Primitives` (layer L0, BCL only; [01](01-architecture.md#3-module-map)). Namespaces, fixed by the namespace table ([docs/api/namespaces.md](../api/namespaces.md), decision D-006): `PowerSharp.Primitives` (units), `PowerSharp.Primitives.Geometry` (including `RelativeRect` and `DeterministicMath`, each declared only here), `PowerSharp.Primitives.Colors`, and `PowerSharp.Primitives.Values` (value codecs and invariant formatting, marked `[EditorBrowsable(Advanced)]`). The same assembly also holds types declared by other chapters because the document core needs them: `PowerSharp.Primitives.Diagnostics`, `.Limits`, `.Progress`, `.Resources` and `.Blobs` ([05](05-diagnostics-limits-resources.md)), `.Unicode` (the core subset of [12](12-fonts-text-layout.md)), `.Fonts` (font-source contracts: `FontOptions`, `FontSources` and the substitution and fallback rules, [12](12-fonts-text-layout.md) §3.3) and `.Imaging` (image header sniffing, [14](14-pictures-imaging.md) §3.4).

Invariants for every type in this chapter:

- Immutable: `readonly record struct`, or a sealed class with value equality where a list is held (`ColorSpec`). All types are safe for concurrent use.
- Exact model precision: 1 EMU, 1/60,000 degree, 1/100,000. Values read from files are stored exactly as read, including out-of-range values, so that files round-trip; clamping happens when a value is used or written.
- No dependence on the host culture, time zone or platform math library (constraints C7 and C8 in [00](00-overview.md#6-constraints)).
- Codecs that read document content never throw on malformed input; they return a status that callers turn into diagnostics ([05](05-diagnostics-limits-resources.md)). Public `Parse` methods meant for API callers throw `FormatException`, and each has a non-throwing `TryParse`.

### 3.2 Units

```csharp
namespace PowerSharp.Primitives;

public readonly record struct Length : IComparable<Length>, ISpanFormattable, IUtf8SpanFormattable, ISpanParsable<Length>,
    IAdditionOperators<Length, Length, Length>, ISubtractionOperators<Length, Length, Length>,
    IMultiplyOperators<Length, double, Length>, IDivisionOperators<Length, double, Length>,
    IUnaryNegationOperators<Length, Length>, IComparisonOperators<Length, Length, bool>
{
    public const long EmuPerInch = 914_400, EmuPerCentimeter = 360_000, EmuPerMillimeter = 36_000,
        EmuPerPoint = 12_700, EmuPerPica = 152_400, EmuPerTwip = 635, EmuPerCentipoint = 127,
        EmuPerHundredthMillimeter = 360, EmuPerPixelAt96Dpi = 9_525;
    public const double EmuPerMasterUnit = 1_587.5;          // 576 master units per inch ([MS-PPT])
    public static readonly Length Zero;
    public static readonly Length MinCoordinate;             // -27,273,042,329,600 EMU (ST_CoordinateUnqualified)
    public static readonly Length MaxCoordinate;             //  27,273,042,316,900 EMU
    public Length(long emu);
    public long Emu { get; }

    public static Length FromPoints(double points);          // every From*(double) rounds to the nearest EMU, ties away from zero
    public static Length FromInches(double inches);
    public static Length FromCentimeters(double centimeters);
    public static Length FromMillimeters(double millimeters);
    public static Length FromPicas(double picas);
    public static Length FromPixels(double pixels, double dpi = 96);
    public static Length FromTwips(long twips);              // exact
    public static Length FromCentipoints(long centipoints);  // exact
    public static Length FromHundredthsOfMillimeter(long value);
    public static Length FromMasterUnits(long masterUnits);
    public static Length From(double value, LengthUnit unit, double dpi = 96);

    public double ToPoints(); public double ToInches(); public double ToCentimeters(); public double ToMillimeters();
    public double ToPicas(); public double ToPixels(double dpi = 96); public double To(LengthUnit unit, double dpi = 96);
    public float ToPagePoints();                             // the single EMU → float conversion used by scene construction (03 §3)
    public long ToTwips(RoundingMode mode = RoundingMode.NearestAwayFromZero);
    public long ToCentipoints(RoundingMode mode = RoundingMode.NearestAwayFromZero);
    public long ToHundredthsOfMillimeter(RoundingMode mode = RoundingMode.NearestAwayFromZero);
    public long ToMasterUnits(RoundingMode mode = RoundingMode.NearestAwayFromZero);

    public bool IsCoordinate { get; }                        // within ST_Coordinate range
    public bool IsCoordinate32 { get; }                      // within ST_Coordinate32 (Int32) range
    public Length Abs(); public Length Clamp(Length min, Length max);
    public static Length Min(Length a, Length b); public static Length Max(Length a, Length b);
    public static Length Parse(string s, IFormatProvider? provider = null);          // length literal grammar (§6.13)
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out Length result);
    public override string ToString();                       // "914400 EMU"
}

public enum LengthUnit { Emu, Point, Inch, Centimeter, Millimeter, Pica, Twip, Centipoint, HundredthMillimeter, MasterUnit, Pixel }
public enum RoundingMode { NearestAwayFromZero, NearestEven, TowardZero, Floor, Ceiling }

public readonly record struct Angle : IComparable<Angle>, ISpanFormattable, ISpanParsable<Angle> /* + operator interfaces */
{
    public const int UnitsPerDegree = 60_000;                // ST_Angle
    public const int FullCircleUnits = 21_600_000;
    public static readonly Angle Zero, Quarter, Half;        // 0°, 90°, 180°
    public Angle(int units);
    public int Units { get; }
    public static Angle FromDegrees(double degrees);         // nearest unit, ties away from zero
    public static Angle FromRadians(double radians);
    public double Degrees { get; }
    public double Radians { get; }
    public Angle Normalize();                                // [0°, 360°)
    public Angle NormalizeSigned();                          // (-180°, 180°]
    public bool IsMultipleOfQuarter { get; }
    public (double Sin, double Cos) SinCos();                // exact for multiples of 90°, DeterministicMath otherwise
}

public readonly record struct Ratio : IComparable<Ratio>, ISpanFormattable, ISpanParsable<Ratio> /* + operator interfaces */
{
    public const int UnitsPerWhole = 100_000;                // ST_Percentage: 100,000 = 100%
    public static readonly Ratio Zero, One;
    public Ratio(int units);
    public int Units { get; }
    public static Ratio FromPercent(double percent);         // 12.5 → 12,500 units
    public static Ratio FromFraction(double fraction);       // 0.125 → 12,500 units
    public double Percent { get; }
    public double ToFraction();
    public Length Of(Length length);                         // exact: emu × units / 100,000, ties away from zero
    public Ratio Clamp(Ratio min, Ratio max);
    public override string ToString();                       // "12.5%"
}

public readonly record struct Rational(long Numerator, long Denominator)   // CT_Ratio (n, d), kept exactly as written
{
    public double ToDouble();                                // throws InvalidOperationException when Denominator == 0
    public Rational Reduce();
    public bool ValueEquals(Rational other);                 // 100/100 value-equals 1/1
}
```

`Ratio` is the ECMA-376 percentage (`ST_Percentage` family). The ECMA-376 complex type named `CT_Ratio` (a numerator and denominator pair, used for view scales) maps to `Rational`, not to `Ratio`.

### 3.3 Geometry

```csharp
namespace PowerSharp.Primitives.Geometry;

public readonly record struct Point2D(Length X, Length Y);                  // CT_Point2D
public readonly record struct Size2D(Length Width, Length Height);          // CT_PositiveSize2D when both are ≥ 0
public readonly record struct Rect2D(Length X, Length Y, Length Width, Length Height)
{
    public Length Left { get; } public Length Top { get; } public Length Right { get; } public Length Bottom { get; }
    public Point2D Location { get; } public Size2D Size { get; } public Point2D Center { get; }
    public bool IsEmpty { get; }                                            // Width ≤ 0 or Height ≤ 0
    public Rect2D Normalize();                                              // negative extents made positive
    public bool Contains(Point2D point); public bool Contains(Rect2D other); public bool IntersectsWith(Rect2D other);
    public static Rect2D? Intersect(Rect2D a, Rect2D b); public static Rect2D Union(Rect2D a, Rect2D b);
    public Rect2D Offset(Length dx, Length dy); public Rect2D Inflate(Insets insets); public Rect2D Deflate(Insets insets);
    public RectangleF ToPageRect();                                         // points, float
}
public readonly record struct Insets(Length Left, Length Top, Length Right, Length Bottom);
public readonly record struct RelativeRect(Ratio Left, Ratio Top, Ratio Right, Ratio Bottom)   // CT_RelativeRect
{
    public static readonly RelativeRect None;
    public Rect2D ApplyTo(Rect2D bounds);                                   // positive values move edges inward
}

public readonly record struct PointF(float X, float Y);                     // page space in points (03 §3)
public readonly record struct SizeF(float Width, float Height);
public readonly record struct RectangleF(float X, float Y, float Width, float Height);

public static class Affine                                                  // System.Numerics.Matrix3x2, row vectors, p' = p × M
{
    public static Matrix3x2 Rotation(Angle angle, PointF center);           // clockwise in y-down page space
    public static Matrix3x2 Flip(bool horizontal, bool vertical, PointF center);
    public static Matrix3x2 RectToRect(RectangleF source, RectangleF destination);
    public static RectangleF TransformBounds(RectangleF rect, Matrix3x2 m);
    public static AffineDecomposition Decompose(Matrix3x2 m);               // translation, scale X/Y, rotation, skew
    public static bool TryInvert(Matrix3x2 m, out Matrix3x2 inverse);       // false when |det| < 1e-12
}
public static class DeterministicMath
{
    public static (double Sin, double Cos) SinCos(double radians);
    public static double Atan2(double y, double x);
    public static double Pow(double x, double y);
    public static double Exp(double x);
    public static double Log(double x);
    public static double Sin(double radians);
    public static double Cos(double radians);
    public static double Tan(double radians);
    public static double Asin(double value);
    public static double Atan(double x);
    public static (double Sin, double Cos) SinCosDegrees(double degrees);
    public static double Log10(double x);
    public static double Cbrt(double x);
    public static double Hypot(double x, double y);
}
public static class EllipseMath
{
    public static PointF PointAt(float radiusX, float radiusY, double parametricAngle);
    public static double ParametricFromPolar(double radiusX, double radiusY, double polarAngle);
    public static double PolarFromParametric(double radiusX, double radiusY, double parametricAngle);
}
public static class Tolerance
{
    public const float PagePoints = 1f / 4096f;                             // debug-serializer resolution (03 §9)
    public static bool NearlyEqual(float a, float b, float epsilon = PagePoints);
    public static bool WithinUlps(double a, double b, int ulps);
}
```

### 3.4 Color model

A color in the model is a `ColorSpec`: what the file declares, unresolved. It becomes a concrete color only when resolved against a context that knows the theme, the color map and the style in scope ([08](08-themes-styles.md)). Resolution produces `ColorF`, the display-list color of [03](03-display-list.md#3-coordinate-system-and-numeric-types).

```csharp
namespace PowerSharp.Primitives.Colors;

public enum ColorKind { Srgb, ScRgb, Hsl, Scheme, System, Preset, Unknown }

public sealed class ColorSpec : IEquatable<ColorSpec>      // immutable; value equality over every member below
{
    public ColorKind Kind { get; }
    public Rgb24 Srgb { get; }                               // Kind == Srgb (srgbClr@val)
    public ScRgbValue ScRgb { get; }                         // Kind == ScRgb: Ratio R, G, B (linear light)
    public HslValue Hsl { get; }                             // Kind == Hsl: Angle Hue, Ratio Saturation, Ratio Luminance
    public SchemeColor Scheme { get; }                       // Kind == Scheme
    public SystemColor System { get; }                       // Kind == System
    public Rgb24? LastColor { get; }                         // sysClr@lastClr
    public PresetColor Preset { get; }                       // Kind == Preset
    public string? UnknownToken { get; }                     // raw token of an unknown model or enumeration value
    public IReadOnlyList<ColorTransform> Transforms { get; } // document order, repeats allowed
    public IReadOnlyList<OpaqueChild> OpaqueChildren { get; }        // unknown child elements with their index among transforms
    public IReadOnlyList<OpaqueAttribute> OpaqueAttributes { get; }  // unknown attributes on the color or a transform element

    public static ColorSpec FromSrgb(byte r, byte g, byte b);
    public static ColorSpec FromHex(string hex);             // "4472C4" or "#4472c4"
    public static ColorSpec FromScRgb(Ratio r, Ratio g, Ratio b);
    public static ColorSpec FromHsl(Angle hue, Ratio saturation, Ratio luminance);
    public static ColorSpec FromScheme(SchemeColor slot);
    public static ColorSpec FromSystem(SystemColor color, Rgb24? lastColor = null);
    public static ColorSpec FromPreset(PresetColor color);
    public ColorSpec WithTransforms(IEnumerable<ColorTransform> transforms);
    public ColorSpec AddTransform(ColorTransform transform);
    public ColorSpec Lighter(Ratio amount);                  // appends lumMod(1 − amount), lumOff(amount)
    public ColorSpec Darker(Ratio amount);                   // appends lumMod(1 − amount)
    public ColorSpec WithAlpha(Ratio alpha);                 // replaces alpha, alphaOff and alphaMod with one alpha
}

public enum ColorTransformKind
{
    Tint, Shade, Complement, Inverse, Gray, Alpha, AlphaOffset, AlphaModulation, Hue, HueOffset, HueModulation,
    Saturation, SaturationOffset, SaturationModulation, Luminance, LuminanceOffset, LuminanceModulation,
    Red, RedOffset, RedModulation, Green, GreenOffset, GreenModulation, Blue, BlueOffset, BlueModulation, Gamma, InverseGamma,
}

public readonly record struct ColorTransform(ColorTransformKind Kind, int Value)   // Value: Ratio units, Angle units, or 0
{
    public Ratio RatioValue { get; }
    public Angle AngleValue { get; }
    public bool HasValue { get; }                            // false for comp, inv, gray, gamma, invGamma
    public bool IsInSchemaRange { get; }                     // value within the element's simple type (§5.2)
    public string ElementName { get; }                       // "tint", "shade", …, "invGamma"
    public static ColorTransform Tint(Ratio value);          // named factories validate the range; one per kind
    public static ColorTransform LuminanceModulation(Ratio value);
    public static ColorTransform HueOffset(Angle value);
    public static ColorTransform Complement();
    /* … */
}

public enum SchemeColor { Background1, Text1, Background2, Text2, Accent1, Accent2, Accent3, Accent4, Accent5, Accent6,
    Hyperlink, FollowedHyperlink, PlaceholderColor, Dark1, Light1, Dark2, Light2, Unknown }
public enum SystemColor { ScrollBar, Background, ActiveCaption, InactiveCaption, Menu, Window, WindowFrame, MenuText,
    WindowText, CaptionText, ActiveBorder, InactiveBorder, AppWorkspace, Highlight, HighlightText, ButtonFace, ButtonShadow,
    GrayText, ButtonText, InactiveCaptionText, ButtonHighlight, ThreeDDarkShadow, ThreeDLight, InfoText, InfoBackground,
    HotLight, GradientActiveCaption, GradientInactiveCaption, MenuHighlight, MenuBar, Unknown }
public enum PresetColor { AliceBlue, AntiqueWhite, Aqua, /* one member per ST_PresetColorVal token, aliases included */ YellowGreen, Unknown }
public static class PresetColors
{
    public static Rgb24 GetRgb(PresetColor color);
    public static PresetColor GetCanonical(PresetColor color);              // DkBlue → DarkBlue, Grey → Gray
    public static string GetToken(PresetColor color);                       // exact schema token
    public static bool IsFirstEditionToken(PresetColor color);
}

public readonly record struct Rgb24(byte R, byte G, byte B);
public readonly record struct Rgba32(byte R, byte G, byte B, byte A);
public readonly record struct ColorF(float R, float G, float B, float A);    // gamma-encoded sRGB, straight alpha, each in [0, 1]

public interface IColorContext                               // implemented by the theme resolver (08) and by tests
{
    ColorSpec? GetSchemeColor(SchemeColor slot);             // after the color map; PlaceholderColor = style color in scope
    SystemColorPolicy SystemColors { get; }
}
public sealed record SystemColorPolicy(bool PreferLastColor = true, IReadOnlyDictionary<SystemColor, Rgb24>? Overrides = null);

public static class ColorResolver
{
    public static ColorF Resolve(ColorSpec spec, IColorContext context);
    public static ColorResolution Explain(ColorSpec spec, IColorContext context);  // base, each step, result, diagnostic codes
}
public static class ColorMetrics
{
    public static double RelativeLuminance(ColorF color);                         // WCAG 2.2
    public static double ContrastRatio(ColorF foreground, ColorF background);
    public static double DeltaE2000(ColorF a, ColorF b);
    public static (SchemeColor Slot, double DeltaE) NearestSchemeColor(ColorF color, IColorContext context);
    public static ColorF AdjustForContrast(ColorF foreground, ColorF background, double targetRatio);
}
public enum ColorTextFormat { Hex6, Hex8, CssHex, CssRgb, Vml }
public static class ColorText
{
    public static string Format(ColorF color, ColorTextFormat format);
    public static string Describe(ColorSpec spec);                                // canonical literal: "accent1 lumMod(75%)"
    public static bool TryParse(ReadOnlySpan<char> literal, out ColorSpec? spec, out ColorLiteralError error);
}
```

### 3.5 Value codecs and invariant formatting

```csharp
namespace PowerSharp.Primitives.Values;

public enum OoxmlValueSyntax { Transitional, Strict }       // chosen by readers and writers from the package conformance (06, 21)
public enum ValueParseStatus { Ok, NonCanonical, Clamped, Rounded, Invalid, Empty }
public readonly record struct ValueParseResult<T>(T Value, ValueParseStatus Status, string? DiagnosticCode);
public enum ParseStrictness { Lenient, Strict }              // Lenient for reading documents, Strict for conformance checks

[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class OoxmlValues
{
    public static ValueParseResult<bool> ParseBoolean(ReadOnlySpan<char> s);                       // xsd:boolean
    public static ValueParseResult<bool> ParseOnOff(ReadOnlySpan<char> s, OoxmlValueSyntax syntax); // ST_OnOff
    public static ValueParseResult<bool?> ParseVmlTrueFalse(ReadOnlySpan<char> s, bool allowBlank);
    public static ValueParseResult<long> ParseInteger(ReadOnlySpan<char> s, long min, long max, ParseStrictness strictness);
    public static ValueParseResult<double> ParseDouble(ReadOnlySpan<char> s);                      // xsd:double
    public static ValueParseResult<decimal> ParseDecimal(ReadOnlySpan<char> s);                    // xsd:decimal
    public static ValueParseResult<Length> ParseCoordinate(ReadOnlySpan<char> s, CoordinateType type, ParseStrictness strictness);
    public static ValueParseResult<Length> ParseUniversalMeasure(ReadOnlySpan<char> s, bool positiveOnly);
    public static ValueParseResult<Angle> ParseAngle(ReadOnlySpan<char> s, AngleType type);
    public static ValueParseResult<Ratio> ParsePercentage(ReadOnlySpan<char> s, PercentageType type, OoxmlValueSyntax syntax);
    public static ValueParseResult<Rgb24> ParseHexColorRgb(ReadOnlySpan<char> s);
    public static ValueParseResult<Guid> ParseGuid(ReadOnlySpan<char> s);
    public static ValueParseResult<W3cDateTime> ParseW3cDateTime(ReadOnlySpan<char> s);
    public static ValueParseResult<string> DecodeXstring(ReadOnlySpan<char> s);                   // _xHHHH_ escapes
    public static string EncodeXstring(ReadOnlySpan<char> s);
    // One TryFormat per type, writing to Span<char> and to Span<byte> (UTF-8), for example:
    public static bool TryFormatPercentage(Ratio value, PercentageType type, OoxmlValueSyntax syntax, Span<char> destination, out int written);
}
public enum CoordinateType { Coordinate, CoordinateUnqualified, Coordinate32, Coordinate32Unqualified, PositiveCoordinate, PositiveCoordinate32, LineWidth }
public enum AngleType { Angle, FixedAngle, PositiveFixedAngle, FovAngle }
public enum PercentageType { Percentage, PositivePercentage, FixedPercentage, PositiveFixedPercentage }
public readonly record struct W3cDateTime(DateTimeOffset Value, W3cPrecision Precision, bool HasOffset);
public enum W3cPrecision { Year, YearMonth, Date, Minutes, Seconds, FractionalSeconds }

[EditorBrowsable(EditorBrowsableState.Advanced)]
public static class InvariantFormat                          // the only number formatting used by readers and writers
{
    public static bool TryFormat(long value, Span<char> destination, out int written);
    public static bool TryFormat(double value, DoubleField field, Span<char> destination, out int written);
    public static bool TryFormat(decimal value, Span<char> destination, out int written);
    public static bool TryFormatLength(Length value, LengthUnit unit, int maxDecimals, Span<char> destination, out int written); // ODF/CSS
}
public enum DoubleField { XsdDouble, XsdFloat, XsdDecimal }
```

### 3.6 Terms

| Term | Meaning |
|---|---|
| Declared color | The `ColorSpec` as written in the file: base color plus ordered transforms |
| Resolved color | The `ColorF` after base lookup and transforms, for one rendering context |
| Model precision | 1 EMU for lengths, 1/60,000 degree for angles, 1/100,000 for ratios |
| Running color | The intermediate color while transforms are applied: gamma-encoded sRGB components and alpha in double precision |
| Linear light | sRGB components after the IEC 61966-2-1 decoding function (the scRGB model of `scrgbClr`) |
| Literal | The text form of a value accepted from API callers and agents (§6.13) |
| Lenient / strict parsing | Lenient accepts PowerPoint-tolerated deviations with `NonCanonical` status; strict reports them as `Invalid` |

## 4. Functional requirements

### 4.1 Length

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-001 | `Length` MUST store a signed 64-bit EMU count exposed as `Emu`, with a default value of zero. | P0 | M0 | U |
| FR-CORE-002 | `Length` MUST expose the exact constants 914,400 EMU per inch, 360,000 per centimeter, 36,000 per millimeter, 12,700 per point, 152,400 per pica, 635 per twip, 127 per centipoint, 360 per hundredth of a millimeter and 9,525 per pixel at 96 DPI. | P0 | M0 | U |
| FR-CORE-003 | `Length` addition, subtraction, negation and multiplication by an integer MUST use checked 64-bit arithmetic and throw `OverflowException` on overflow. | P0 | M0 | U |
| FR-CORE-004 | Multiplying or dividing a `Length` by a `double` MUST compute in double precision, round to the nearest EMU with ties away from zero, and throw `ArgumentOutOfRangeException` when the factor is NaN or infinite or the result is outside the Int64 range. | P0 | M0 | U |
| FR-CORE-005 | `Length` MUST implement equality, ordering and hashing on the EMU value, and MUST provide `Abs`, `Min`, `Max` and `Clamp`. | P0 | M0 | U |
| FR-CORE-006 | `Length` MUST expose `MinCoordinate` (−27,273,042,329,600 EMU) and `MaxCoordinate` (27,273,042,316,900 EMU) and the predicates `IsCoordinate` and `IsCoordinate32` for the `ST_Coordinate` and `ST_Coordinate32` ranges. | P0 | M0 | U |
| FR-CORE-007 | `Length.ToString()` MUST return the invariant form "914400 EMU"; `ToString(format, provider)` MUST support the formats "E" (EMU integer), "pt", "in", "cm", "mm", "pc" and "px", each with an optional decimal-count suffix such as "pt2", independent of the provider's culture. | P1 | M0 | U |
| FR-CORE-008 | `Length` MUST implement `ISpanFormattable` and `IUtf8SpanFormattable` without allocating. | P1 | M0 | B |
| FR-CORE-009 | `Length` MUST implement the generic-math operator interfaces listed in §3.2. | P2 | M0 | U |
| FR-CORE-010 | `Length.Parse` and `TryParse` MUST accept the length literal grammar of §6.13 and return the value rounded to the nearest EMU with ties away from zero. | P0 | M0 | U |

### 4.2 Unit conversions and rounding

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-020 | `FromPoints`, `FromInches`, `FromCentimeters`, `FromMillimeters`, `FromPicas` and `FromPixels` MUST multiply by the exact EMU constant in double precision and round to the nearest EMU with ties away from zero. | P0 | M0 | U |
| FR-CORE-021 | Conversions from integral twips, centipoints and hundredths of a millimeter MUST be exact checked integer multiplications. | P0 | M0 | U |
| FR-CORE-022 | `FromMasterUnits` MUST compute `masterUnits × 1587.5` and round ties away from zero; `ToMasterUnits` MUST round with the caller's `RoundingMode`, defaulting to nearest with ties away from zero. | P1 | M0 | U |
| FR-CORE-023 | `FromPixels` and `ToPixels` MUST take the DPI as a parameter (default 96) and throw `ArgumentOutOfRangeException` for a DPI that is not finite and positive. | P0 | M0 | U |
| FR-CORE-024 | `ToPoints`, `ToInches`, `ToCentimeters`, `ToMillimeters`, `ToPicas` and `ToPixels` MUST return `emu / constant` computed in double precision. | P0 | M0 | U |
| FR-CORE-025 | `ToPagePoints` MUST compute `emu / 12700.0` in double precision and convert to `float` exactly once with IEEE round-to-nearest-even, as spec 03 §3 requires. | P0 | M0 | U |
| FR-CORE-026 | Conversions to integral units (`ToTwips`, `ToCentipoints`, `ToHundredthsOfMillimeter`, `ToMasterUnits`) MUST support every `RoundingMode` member and MUST be exact for values that are integral multiples of the target unit. | P0 | M0 | U |
| FR-CORE-027 | Converting any integral number of points, twips, centipoints, millimeters, centimeters, inches or picas to `Length` and back MUST return the original value exactly. | P0 | M0 | U |
| FR-CORE-028 | Converting any whole pixel count at 72, 96, 120, 144, 150, 200, 300, 600 or 1200 DPI to `Length` and back MUST return the original pixel count exactly (these DPI values divide 914,400). | P1 | M0 | U |
| FR-CORE-029 | `Length.From(value, unit, dpi)` and `To(unit, dpi)` MUST support every `LengthUnit` member with the same results as the unit-specific methods. | P1 | M0 | U |

### 4.3 Angle

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-040 | `Angle` MUST store a signed 32-bit count of 1/60,000 degree (`ST_Angle`) exposed as `Units`, with a default value of zero. | P0 | M0 | U |
| FR-CORE-041 | `FromDegrees` and `FromRadians` MUST round to the nearest unit with ties away from zero and throw `ArgumentOutOfRangeException` for NaN, infinities or results outside the Int32 range. | P0 | M0 | U |
| FR-CORE-042 | `Angle` addition, subtraction and negation MUST use checked arithmetic; `Normalize` MUST map any value into [0, 21,600,000) and `NormalizeSigned` into (−10,800,000, 10,800,000]. | P0 | M0 | U |
| FR-CORE-043 | `Degrees` MUST be computed as `units / 60000.0` and `Radians` as `units × π / 10,800,000` in double precision. | P0 | M0 | U |
| FR-CORE-044 | `SinCos` MUST return exactly 0, 1 or −1 for every multiple of 90° and MUST use `DeterministicMath` for other angles. | P0 | M0 | U |
| FR-CORE-045 | `Angle` MUST implement equality, ordering, `ISpanFormattable` (default form "45.5deg", up to five decimals, no trailing zeros) and parsing of the angle literal grammar of §6.13. | P1 | M0 | U |
| FR-CORE-046 | `Angle` MUST NOT normalize implicitly: a value such as 21,600,000 or −5,400,000 MUST be kept as created so that files round-trip unchanged. | P0 | M0 | R |

### 4.4 Ratio and Rational

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-060 | `Ratio` MUST store a signed 32-bit count of 1/100,000 (100,000 = 100%) exposed as `Units`, with a default value of zero. | P0 | M0 | U |
| FR-CORE-061 | `FromPercent` and `FromFraction` MUST round to the nearest unit with ties away from zero and reject NaN, infinities and results outside the Int32 range with `ArgumentOutOfRangeException`. | P0 | M0 | U |
| FR-CORE-062 | `Ratio.Of(Length)` MUST compute `emu × units / 100,000` with a 128-bit intermediate and round ties away from zero, so that the result is exact for all inputs whose result is in range. | P0 | M0 | U |
| FR-CORE-063 | `Ratio` MUST format as a percent string with up to three decimals and no trailing zeros ("12.5%", "100%", "-3.333%") and MUST parse the ratio literal grammar of §6.13. | P1 | M0 | U |
| FR-CORE-064 | `Ratio` MUST implement equality, ordering, `Clamp`, addition, subtraction and negation, with checked arithmetic. | P0 | M0 | U |
| FR-CORE-065 | `Rational` MUST keep numerator and denominator exactly as read so that `CT_Ratio` values are written back unchanged, provide `Reduce` and `ValueEquals`, and throw `InvalidOperationException` from `ToDouble` when the denominator is zero. | P1 | M0 | U |
| FR-CORE-066 | A `Rational` read with a zero denominator MUST be kept for round-trip and reported once per part with PS0430; consumers that need its value MUST treat it as 1/1. | P1 | M1 | U |

### 4.5 Geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-080 | `Point2D`, `Size2D`, `Rect2D` and `Insets` MUST use `Length` components and provide value equality. | P0 | M0 | U |
| FR-CORE-081 | `Rect2D` MUST compute `Right` and `Bottom` with checked arithmetic and `Center` as `X + Width / 2` and `Y + Height / 2`, each rounded to the nearest EMU with ties away from zero. | P0 | M0 | U |
| FR-CORE-082 | `Rect2D.Contains(Point2D)` MUST treat the left and top edges as inside and the right and bottom edges as outside; `IsEmpty` MUST be true when the width or height is zero or negative. | P0 | M0 | U |
| FR-CORE-083 | `Rect2D.Intersect` MUST return null when the intersection is empty, and `Union` MUST ignore empty operands and return the other operand unchanged. | P0 | M0 | U |
| FR-CORE-084 | `Rect2D.Normalize` MUST turn negative widths and heights into positive ones by moving the origin, and MUST leave normalized rectangles unchanged. | P1 | M0 | U |
| FR-CORE-085 | `Inflate` and `Deflate` MUST add or subtract each inset on its own edge and MAY produce negative extents, which callers check with `IsEmpty`. | P1 | M0 | U |
| FR-CORE-086 | `RelativeRect.ApplyTo` MUST implement `CT_RelativeRect` semantics: the left and right edges move inward by their ratio of the bounds' width, the top and bottom edges by their ratio of the height, and negative ratios move an edge outward. | P0 | M0 | U |
| FR-CORE-087 | `PointF`, `SizeF` and `RectangleF` MUST be the page-space types used by spec 03, MUST convert to and from `System.Numerics.Vector2` where applicable, and MUST NOT depend on `System.Drawing`. | P0 | M0 | U |
| FR-CORE-088 | `Rect2D.ToPageRect` and the `Point2D` to `PointF` conversion MUST apply `ToPagePoints` to each component. | P0 | M0 | U |
| FR-CORE-089 | `Affine.Rotation` MUST build the row-vector matrix for a clockwise rotation in y-down page space about the given center, matching the DrawingML `rot` direction, with exact matrix entries for multiples of 90°. | P0 | M0 | U |
| FR-CORE-090 | `Affine.Flip` MUST mirror about the vertical line through the center for a horizontal flip and about the horizontal line through the center for a vertical flip. | P0 | M0 | U |
| FR-CORE-091 | `Affine.RectToRect` MUST map the corners of the source rectangle onto the corners of the destination and throw `ArgumentException` for a source with zero width or height. | P0 | M0 | U |
| FR-CORE-092 | `Affine.TransformBounds` MUST return the axis-aligned bounding box of the four transformed corners. | P0 | M0 | U |
| FR-CORE-093 | `Affine.Decompose` MUST return translation, scale X and Y, rotation and skew such that recomposition reproduces the input within 1e-6 per matrix entry, and MUST express a reflection as a negative scale X. | P1 | M2 | U |
| FR-CORE-094 | `Affine.TryInvert` MUST return false when the absolute determinant is below 1e-12 instead of producing infinities or NaN. | P0 | M0 | U |
| FR-CORE-095 | `EllipseMath` MUST convert between parametric and polar angles of an axis-aligned ellipse and evaluate points on it; chapter 09 states which form each geometry command uses. | P1 | M2 | U |
| FR-CORE-096 | `Tolerance` MUST compare floats and doubles by absolute epsilon and by ULP distance; the page-space default epsilon MUST be 1/4096 pt, the resolution of the display-list debug serializer (spec 03 §9). | P1 | M0 | U |

### 4.6 Deterministic math

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-110 | `DeterministicMath` MUST provide sine, cosine, tangent, arcsine, arctangent, two-argument arctangent, sine and cosine of degrees, power, exponential, natural and decimal logarithm, cube root and hypotenuse whose results are bit-identical on every supported RID and runtime, without calling platform `libm` functions. | P0 | M0 | U |
| FR-CORE-111 | `DeterministicMath` functions MUST be accurate to within 1 ULP over their documented domains; square roots MAY use `Math.Sqrt`, which IEEE 754 requires to be correctly rounded. | P0 | M0 | U |
| FR-CORE-112 | Unit conversions, color transforms and geometry helpers whose results can reach saved or exported output MUST use `DeterministicMath` instead of the transcendental functions of `Math` and `MathF`. `eng/BannedSymbols.Math.txt` enforces it in every library (RS0030). | P0 | M0 | U |
| FR-CORE-113 | Code in this chapter MUST NOT depend on fused multiply-add or on SIMD paths whose rounding differs from scalar IEEE arithmetic. | P0 | M0 | A |

### 4.7 Color specifications

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-130 | `ColorSpec` MUST represent the six DrawingML color models (sRGB hex, scRGB percentages, HSL, scheme, system and preset) and an `Unknown` kind that keeps the raw token or element. | P0 | M0 | U |
| FR-CORE-131 | `ColorSpec` MUST keep its transforms as an ordered list in document order, including repeated transforms of the same kind. | P0 | M0 | U |
| FR-CORE-132 | `ColorSpec` MUST be immutable, with value equality and hashing over kind, value fields, last color, unknown token, transforms, opaque children and opaque attributes. | P0 | M0 | U |
| FR-CORE-133 | `FromSrgb`, `FromHex`, `FromScRgb`, `FromHsl`, `FromScheme`, `FromSystem` and `FromPreset` MUST create specs of the matching kind without transforms; `FromHex` MUST accept six hex digits in either case with an optional leading '#', and throw `FormatException` otherwise. | P0 | M0 | U |
| FR-CORE-134 | `WithTransforms`, `AddTransform` and `WithAlpha` MUST return new instances; `WithAlpha` MUST remove existing `Alpha`, `AlphaOffset` and `AlphaModulation` transforms and append one `Alpha`. | P0 | M0 | U |
| FR-CORE-135 | `Lighter(amount)` MUST append `LuminanceModulation(1 − amount)` and `LuminanceOffset(amount)`, and `Darker(amount)` MUST append `LuminanceModulation(1 − amount)`, the transform pairs PowerPoint writes for the lighter and darker variants of its color palette. | P1 | M0 | U |
| FR-CORE-136 | `ColorSpec` MUST keep unrecognized child elements of a color element as raw XML with their index among the transforms, and unrecognized attributes with the element they belong to, so that writers re-emit them in place. | P1 | M1 | R |
| FR-CORE-137 | `SchemeColor` MUST have one member per `ST_SchemeColorVal` token (bg1, tx1, bg2, tx2, accent1 to accent6, hlink, folHlink, phClr, dk1, lt1, dk2, lt2) plus `Unknown`. | P0 | M0 | U |
| FR-CORE-138 | `SystemColor` MUST have one member per `ST_SystemColorVal` token (the 30 tokens from scrollBar to menuBar, including 3dDkShadow and 3dLight) plus `Unknown`. | P0 | M0 | U |
| FR-CORE-139 | `PresetColor` MUST have one member per `ST_PresetColorVal` token of ECMA-376-1:2016, including the abbreviated 1st-edition tokens (dkBlue, ltGray, medPurple and the others) and the "grey" spellings, plus `Unknown`; `PresetColors.GetCanonical` MUST map each alias member to its full-name member. | P0 | M0 | U |
| FR-CORE-140 | Token tables MUST map every enumeration member to its exact, case-sensitive schema token and back; an unknown token MUST yield the `Unknown` member with the raw token kept in `UnknownToken`. | P0 | M0 | U |
| FR-CORE-141 | `PresetColors.GetRgb` MUST return the RGB value ECMA-376-1:2016 assigns to each `ST_PresetColorVal` token; the table MUST be generated from the standard's text and cross-checked against the CSS Color 4 named colors, and any difference MUST be recorded in §6.11. | P0 | M0 | U |
| FR-CORE-142 | `Rgb24`, `Rgba32` and `ColorF` MUST be value types, and `ColorF` components MUST be gamma-encoded sRGB with straight alpha in [0, 1], as spec 03 §3 defines. | P0 | M0 | U |
| FR-CORE-143 | `PresetColors.IsFirstEditionToken` MUST report whether a token exists in the ECMA-376-1:2006 enumeration, so that writers in 1st-edition compatibility mode can substitute an equivalent token (SR-CORE-071). | P2 | M1 | U |

### 4.8 Color transforms

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-160 | `ColorTransformKind` MUST have exactly the 28 members of the ECMA-376 `EG_ColorTransform` group in schema order: tint, shade, comp, inv, gray, alpha, alphaOff, alphaMod, hue, hueOff, hueMod, sat, satOff, satMod, lum, lumOff, lumMod, red, redOff, redMod, green, greenOff, greenMod, blue, blueOff, blueMod, gamma, invGamma. | P0 | M0 | U |
| FR-CORE-161 | Each named `ColorTransform` factory MUST validate its argument against the simple type of its element (§5.2) and throw `ArgumentOutOfRangeException` outside it; the record constructor MUST accept any value so that readers can store values exactly as read, and `IsInSchemaRange` MUST report validity. | P0 | M0 | U |
| FR-CORE-162 | `ColorTransform.ElementName` MUST return the DrawingML local name of the transform, and a static lookup MUST map local names (as UTF-16 or UTF-8 spans) back to kinds. | P0 | M0 | U |
| FR-CORE-163 | The transform engine MUST apply transforms strictly in list order to the running color, each in the color space given in §6.8, starting from the base color of the spec. | P0 | M0 | U |
| FR-CORE-164 | `tint` MUST compute `c' = 1 − (1 − c) × t` and `shade` MUST compute `c' = c × s` on each component, where t and s are the transform values as fractions, in the space of §6.8 (linear light, confirmed by the calibration in §6.10). | P0 | M0 | U |
| FR-CORE-165 | `comp` MUST replace each gamma-encoded component c with `max + min − c`, where max and min are the largest and smallest components, which equals a 180° hue rotation at unchanged saturation and luminance. | P0 | M0 | U |
| FR-CORE-166 | `inv` MUST replace each component c with `1 − c` in the space of §6.8. | P0 | M0 | U |
| FR-CORE-167 | `gray` MUST replace each component with the luminance Y = 0.2126 R + 0.7152 G + 0.0722 B computed on the gamma-encoded components, as PowerPoint does (§6.10). | P0 | M0 | U |
| FR-CORE-168 | `alpha` MUST set alpha to the value, `alphaMod` MUST multiply alpha by the value and `alphaOff` MUST add the value to alpha, each result clamped to [0, 1]. | P0 | M0 | U |
| FR-CORE-169 | `hue` MUST set the HSL hue, `hueOff` MUST add its angle and `hueMod` MUST multiply the hue by its value, with the result normalized to [0°, 360°). | P0 | M0 | U |
| FR-CORE-170 | `sat`, `satOff` and `satMod` MUST set, add to and multiply the HSL saturation, and `lum`, `lumOff` and `lumMod` the HSL luminance, as §6.8 gives it: the luminance is clamped to [0, 1], the saturation is not, and the RGB components that result are. | P0 | M0 | U |
| FR-CORE-171 | `red`, `green` and `blue` MUST set one component, `redOff`, `greenOff` and `blueOff` MUST add to it, and `redMod`, `greenMod` and `blueMod` MUST multiply it, in the space of §6.8, each result clamped to [0, 1]. | P0 | M0 | U |
| FR-CORE-172 | `gamma` MUST apply the sRGB encoding function to each component, treating the input as linear light, and `invGamma` MUST apply the sRGB decoding function (IEC 61966-2-1). | P0 | M0 | U |
| FR-CORE-173 | Intermediate results MUST stay RGB components in double precision without quantization between steps, and every RGB and HSL conversion MUST follow §6.7 exactly. | P0 | M0 | U |
| FR-CORE-174 | Converting an achromatic color to HSL MUST yield hue 0 and saturation 0, and setting or offsetting the hue of an achromatic color MUST leave it achromatic; giving it a saturation MUST follow §6.8. | P0 | M0 | U |
| FR-CORE-175 | The engine MUST reproduce PowerPoint's theme palette variants within ±1 per 8-bit channel for the vectors in §6.10. | P0 | M0 | U |
| FR-CORE-176 | The color space used by `tint`, `shade`, `inv`, `gray` and the red, green and blue families MUST be selectable per transform kind inside the engine, so that the calibration in §6.10 can change it without API changes; §6.8 records the decided space. | P1 | M2 | V |
| FR-CORE-177 | At most 256 transforms per spec MUST be applied during resolution; further transforms MUST be kept for round-trip and reported once with PS0407. | P0 | M0 | U |

### 4.9 Color resolution

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-190 | `ColorResolver.Resolve` MUST compute the base color of the spec (§6.9), apply its transforms and return a `ColorF`. | P0 | M0 | U |
| FR-CORE-191 | For a scheme color, the resolver MUST obtain the slot's spec from `IColorContext.GetSchemeColor`, resolve that spec recursively including its own transforms, and then apply the transforms of the referencing spec. | P0 | M0 | U |
| FR-CORE-192 | Scheme or placeholder-color recursion deeper than 8 levels, or a cycle, MUST stop with opaque black and report PS0401. | P0 | M0 | U |
| FR-CORE-193 | A scheme slot for which the context returns null MUST resolve to opaque black with PS0404; a `phClr` outside a style reference MUST resolve to opaque black with PS0405. | P0 | M0 | U |
| FR-CORE-194 | A system color MUST resolve to `lastClr` when present and `PreferLastColor` is true, and otherwise to the policy override or the built-in table of §6.11; library code MUST NOT query the operating system. | P0 | M0 | U |
| FR-CORE-195 | A preset color MUST resolve through the `ST_PresetColorVal` table; an unknown token of any kind MUST resolve to opaque black with PS0402 while the token is kept for writing. | P0 | M0 | U |
| FR-CORE-196 | `ColorResolver.Explain` MUST return the base color, each applied step with its intermediate value, the final `ColorF` and the diagnostic codes raised, for use by `DeckView`, tests and the CLI. | P1 | M1 | U |
| FR-CORE-197 | Resolution MUST be pure: the same spec and the same context state MUST give bit-identical results on every RID. | P0 | M0 | U |
| FR-CORE-198 | Quantizing a `ColorF` to `Rgba32` MUST clamp each component to [0, 1] and compute `round(c × 255)` with ties away from zero, unless the calibration in §6.10 decides a different tie rule. | P0 | M0 | U |
| FR-CORE-199 | Base scRGB and HSL values outside [0%, 100%] MUST be clamped for resolution with PS0403 and kept unchanged in the spec. | P1 | M0 | U |

### 4.10 Color metrics and text forms

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-210 | `ColorMetrics.RelativeLuminance` MUST implement the WCAG 2.2 definition: sRGB decoding with the 0.04045 threshold and the coefficients 0.2126, 0.7152 and 0.0722. | P0 | M1 | U |
| FR-CORE-211 | `ColorMetrics.ContrastRatio` MUST composite a translucent foreground over the background with source-over before computing (L1 + 0.05) / (L2 + 0.05), and MUST treat the background as opaque. | P0 | M1 | U |
| FR-CORE-212 | `ColorMetrics.DeltaE2000` MUST convert sRGB to CIELAB with the D65 reference white and compute CIEDE2000 per ISO/CIE 11664-6:2022 with kL = kC = kH = 1. | P1 | M1 | U |
| FR-CORE-213 | `ColorText.Format` MUST produce "RRGGBB" (Hex6), "RRGGBBAA" (Hex8), "#rrggbb" or "#rrggbbaa" when alpha is below 1 (CssHex), "rgb(r g b / a)" (CssRgb) and VML color strings (Vml), independent of culture. | P1 | M1 | U |
| FR-CORE-214 | `ColorText.Describe` MUST render a spec in the canonical color literal form of §6.13, such that `TryParse(Describe(spec))` yields an equal spec for every spec without opaque content. | P0 | M1 | U |
| FR-CORE-215 | Enhancement: `ColorMetrics.NearestSchemeColor` MUST return the theme slot closest to a color by CIEDE2000 and the distance, for off-brand lint (PSL3829) and agent hints. | P1 | M2 | U |
| FR-CORE-216 | Enhancement: `ColorMetrics.AdjustForContrast` MUST return the foreground with the smallest HSL luminance change (hue and saturation kept) that meets a target contrast ratio against the background, or the best achievable color when none does, for suggested fixes of contrast lint (PSL3823). | P1 | M2 | U |

### 4.11 Value codecs: general, booleans and numbers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-230 | Every codec MUST apply its type's XSD `whiteSpace` facet before parsing: for booleans, numbers, coordinates, angles, percentages, hex values and GUIDs, leading and trailing XML whitespace (U+0020, U+0009, U+000D, U+000A) is removed and inner whitespace is invalid. | P0 | M0 | U |
| FR-CORE-231 | Codecs MUST return a `ValueParseResult` with status `Ok`, `NonCanonical`, `Clamped`, `Rounded`, `Invalid` or `Empty` and the diagnostic code to report, and MUST NOT throw on malformed input. | P0 | M0 | U |
| FR-CORE-232 | `ParseBoolean` MUST accept exactly "true", "false", "1" and "0" (case-sensitive, `xsd:boolean`); any other value MUST be `Invalid` with PS0414. | P0 | M0 | U |
| FR-CORE-233 | `ParseOnOff` MUST accept the `xsd:boolean` values and, with Transitional syntax, "on" and "off"; with Strict syntax, "on" and "off" MUST be accepted as `NonCanonical` with PS0412. | P0 | M0 | U |
| FR-CORE-234 | `ParseVmlTrueFalse` MUST accept "t", "f", "true" and "false", and the empty string as null when blank is allowed; the capitalized forms "True" and "False" MUST be accepted as `NonCanonical`. | P2 | M1 | U |
| FR-CORE-235 | Integer parsing MUST accept an optional leading '+' or '-' followed by ASCII digits only, MUST reject other Unicode digits, group separators, hex digits and exponents, and MUST report out-of-range values as `Clamped` to the type's bounds with PS0411. | P0 | M0 | U |
| FR-CORE-236 | In lenient mode, an integer-typed value written with a fractional part (for example "12.0" or "12.5") MUST be accepted as `Rounded` (nearest, ties away from zero) with PS0412; strict mode MUST report it as `Invalid`. | P1 | M0 | U |
| FR-CORE-237 | `ParseDouble` MUST accept the `xsd:double` lexical space, including exponents, "INF", "+INF", "-INF" and "NaN", and MUST return the correctly rounded IEEE 754 double. | P0 | M0 | U |
| FR-CORE-238 | `ParseDecimal` MUST accept the `xsd:decimal` lexical space (no exponent) and report inputs with more than 28 significant digits as `Rounded`. | P1 | M0 | U |
| FR-CORE-239 | A numeric value longer than 256 characters MUST be reported as `Invalid` without scanning beyond the limit. | P0 | M0 | F |
| FR-CORE-240 | Empty values MUST be reported as `Empty` so that callers apply the attribute's default and report PS0410 when the attribute is required. | P0 | M0 | U |

### 4.12 Value codecs: coordinates, angles and percentages

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-250 | `ParseCoordinate` MUST accept an integer EMU value within the range of the selected `CoordinateType` (§5.3) and, for the types whose schema includes `ST_UniversalMeasure`, a universal measure. | P0 | M0 | U |
| FR-CORE-251 | `ParseUniversalMeasure` MUST accept an optionally negative decimal number followed by one of the suffixes mm, cm, in, pt, pc or pi (pc and pi both mean pica), convert it with exact decimal arithmetic and round to the nearest EMU with ties away from zero; the positive variant MUST reject a minus sign. | P0 | M0 | U |
| FR-CORE-252 | Coordinates outside their type's range MUST be clamped to the nearest bound with status `Clamped` and PS0411 when read; writers MUST clamp out-of-range model values and report PS0420. | P0 | M0 | U |
| FR-CORE-253 | A universal measure in a type that allows only unqualified integers (`ST_CoordinateUnqualified`, `ST_Coordinate32Unqualified`, `ST_PositiveCoordinate`, `ST_PositiveCoordinate32`, `ST_LineWidth`) MUST be accepted as `NonCanonical` in lenient mode and reported `Invalid` in strict mode. | P1 | M0 | U |
| FR-CORE-254 | Writers MUST format coordinates as unqualified integers and MUST NOT emit universal measures. | P0 | M0 | U |
| FR-CORE-260 | `ParseAngle` MUST accept an integer count of 1/60,000 degree and enforce the range of the selected `AngleType`: `ST_Angle` (Int32), `ST_FixedAngle` (−5,400,000 to 5,400,000, both exclusive), `ST_PositiveFixedAngle` [0, 21,600,000) and `ST_FOVAngle` [0, 10,800,000]. | P0 | M0 | U |
| FR-CORE-261 | An `ST_PositiveFixedAngle` value outside its range MUST be normalized modulo 21,600,000 when read (status `Clamped`, PS0411); values of the other angle types outside their ranges MUST be clamped to the nearest bound. | P1 | M0 | U |
| FR-CORE-270 | `ParsePercentage` with Transitional syntax MUST accept both the integer form (1/100,000 units) and the percent-string form ("75%", "-12.5%"), because the Transitional percentage types are unions of both. | P0 | M0 | U |
| FR-CORE-271 | `ParsePercentage` with Strict syntax MUST accept the percent-string form and MUST accept the integer form as `NonCanonical` with PS0412, for producers that write Transitional values into Strict packages. | P0 | M0 | U |
| FR-CORE-272 | Percent strings MUST be converted with 1% = 1,000 units using exact decimal arithmetic, rounding to the nearest unit with ties away from zero; inputs with more than three decimals MUST be reported `Rounded` with PS0413 when rounding changed the value. | P0 | M0 | U |
| FR-CORE-273 | The four percentage types MUST enforce their ranges: `ST_Percentage` (Int32 units), `ST_PositivePercentage` (at least 0), `ST_FixedPercentage` [−100%, 100%] and `ST_PositiveFixedPercentage` [0%, 100%], clamping on read with PS0411 and on write with PS0420. | P0 | M0 | U |
| FR-CORE-274 | Writers MUST format percentages as integers for Transitional syntax and as percent strings without trailing zeros for Strict syntax, with the decimals that the Strict type allows: up to three for `ST_Percentage` and `ST_PositivePercentage`, two for `ST_FixedPercentage` and `ST_PositiveFixedPercentage`, none for `ST_TextBulletSizePercent`, rounding ties away from zero. | P0 | M0 | U |
| FR-CORE-275 | Writers in ECMA-376 1st-edition (2006) compatibility mode MUST use the integer form for every percentage. | P1 | M1 | U |

### 4.13 Value codecs: other simple types

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-280 | `ParseHexColorRgb` MUST accept exactly six hex digits in either case (`xsd:hexBinary` of length 3), and writers MUST emit uppercase digits as PowerPoint does. | P0 | M0 | U |
| FR-CORE-281 | `ParseGuid` MUST accept the `ST_Guid` form "{XXXXXXXX-XXXX-XXXX-XXXX-XXXXXXXXXXXX}" with hex digits in either case and MUST accept the form without braces as `NonCanonical`; writers MUST emit uppercase digits with braces. | P0 | M0 | U |
| FR-CORE-282 | `ParseW3cDateTime` MUST accept the six W3CDTF precisions (year; year and month; date; date with hours and minutes; with seconds; with fractional seconds) with "Z" or a ±hh:mm offset, and MUST keep the precision and whether an offset was present, so that writers emit values in the form they were read. | P0 | M1 | U |
| FR-CORE-283 | New date-time values MUST be written as "YYYY-MM-DDThh:mm:ssZ" in UTC, the form PowerPoint writes for `dcterms:created` and `dcterms:modified`. | P0 | M1 | U |
| FR-CORE-284 | Base64 and hexBinary decoders MUST skip XML whitespace inside base64 content, report invalid characters as `Invalid`, and support streaming decoding into caller buffers without materializing a string. | P0 | M1 | U |
| FR-CORE-285 | `DecodeXstring` MUST turn each `_xHHHH_` sequence (four hex digits) into its UTF-16 code unit, and `EncodeXstring` MUST escape characters that XML 1.0 does not allow and MUST write an underscore that starts an escape-like sequence as `_x005F_`. | P0 | M1 | U |
| FR-CORE-286 | `ST_Lang` values MUST be checked against the BCP 47 syntax (not the registry); values that fail MUST be kept verbatim with status `NonCanonical`. | P2 | M1 | U |
| FR-CORE-287 | The codecs MUST parse and format `CT_Point2D` (x and y as `ST_Coordinate`), `CT_PositiveSize2D` (cx and cy as `ST_PositiveCoordinate`), `CT_RelativeRect` (l, t, r and b as `ST_Percentage`, each defaulting to 0) and `CT_Ratio` (n and d as `xsd:long`). | P0 | M0 | U |
| FR-CORE-288 | ODF and CSS length strings (a decimal number followed by cm, mm, in, pt, pc or px, where px is 1/96 inch) MUST parse to `Length` and format in a caller-selected unit with up to four decimals and no trailing zeros. | P1 | M1 | U |

### 4.14 Invariant formatting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-300 | Readers and writers in every PowerSharp assembly MUST parse and format numbers only through `InvariantFormat` or `OoxmlValues`, never through culture-sensitive overloads; an analyzer rule MUST flag culture-sensitive `ToString`, `Parse` and numeric string interpolation in library code. | P0 | M0 | C |
| FR-CORE-301 | Integers MUST be formatted with ASCII digits, U+002D for negative values, no plus sign, no leading zeros and no group separators. | P0 | M0 | U |
| FR-CORE-302 | Doubles MUST be formatted with the shortest digit string that round-trips; fixed notation MUST be used when the decimal exponent is between −7 and 20 inclusive, and exponent notation without zero padding ("1.5E-8", "1E21") otherwise, the latter only for fields of type `xsd:double` or `xsd:float`. | P0 | M0 | U |
| FR-CORE-303 | Values written to `xsd:decimal` or integer fields MUST NOT use exponent notation, and negative zero MUST be written as "0". | P0 | M0 | U |
| FR-CORE-304 | NaN and infinities MUST be written only to `xsd:double` or `xsd:float` fields, as "NaN", "INF" and "-INF"; any other field MUST receive its type's default value and PS0421. | P0 | M0 | U |
| FR-CORE-305 | Formatting MUST be allocation-free through `TryFormat` overloads on `Span<char>` and on UTF-8 `Span<byte>`. | P0 | M0 | B |
| FR-CORE-306 | Parsing and formatting MUST give identical results with `InvariantGlobalization` on and off and under every `CultureInfo.CurrentCulture`. | P0 | M0 | U |

### 4.15 AI surface

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-320 | The literal grammars of §6.13 MUST be published as JSON Schema `$defs` named `length`, `angle`, `ratio`, `color` and `colorTransform` in a primitives schema shipped with the operation schemas (spec 38 §11). | P0 | M1 | C |
| FR-CORE-321 | Every operation parameter in any chapter that takes a length, angle, ratio or color MUST have the grammars of these `$defs` and MUST be parsed by the shared literal parsers, so that all operations accept the same forms. | P0 | M1 | A |
| FR-CORE-322 | Length literals MUST accept JSON integers (EMU) and strings with the units emu, pt, in, cm, mm, pc and px (96 DPI), and a percent form only for parameters whose operation declares a reference dimension. | P0 | M1 | U |
| FR-CORE-323 | Angle literals MUST accept JSON numbers (degrees) and strings with the units deg, rad and turn. | P0 | M1 | U |
| FR-CORE-324 | Ratio literals MUST accept strings ending in '%' and JSON numbers interpreted as fractions (0.75 = 75%); a number above 1 for a parameter limited to [0, 1] MUST be rejected with PSA0403 and a hint suggesting the percent form. | P0 | M1 | U |
| FR-CORE-325 | Color literals MUST accept CSS hex forms (#rgb, #rrggbb, #rrggbbaa), CSS `rgb()` and `hsl()`, scheme slot names and their friendly aliases, ECMA preset names, `sys:` system color names, a sequence of transform calls including the `lighter(n%)` and `darker(n%)` shorthands, and the equivalent JSON object form. | P0 | M1 | U |
| FR-CORE-326 | Literal errors MUST be reported with the codes PSA0401 to PSA0410 (§12.3), a JSON Pointer to the offending value, the expected grammar in `expected`, and for unknown color names up to three nearest valid names in `hint`. | P0 | M1 | U |
| FR-CORE-327 | `DeckView` MUST render lengths, angles, ratios and colors in the forms of §12.1, and `ToPromptText()` MUST use the compact forms (points, degrees, percent, hex with theme slot). | P0 | M1 | U |
| FR-CORE-328 | Values echoed to agents in results, diffs and errors MUST use the canonical literal forms (`ColorText.Describe` and the unit formatters) so that an agent can paste them into later operations unchanged. | P0 | M1 | U |
| FR-CORE-329 | Enhancement: when a result reports a resolved color that lies within CIEDE2000 2.0 of a theme slot while not referencing it, it MUST also report that slot, so that agents can switch to theme-linked colors. | P2 | M2 | U |

### 4.16 Interface rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-CORE-001 | Unit, geometry and resolved-color value types MUST be `readonly record struct` types in `PowerSharp.Primitives` without public mutable state, and `ColorSpec` MUST be a sealed immutable class. | P0 | M0 | A |
| IR-CORE-002 | Public APIs in every chapter MUST use `Length`, `Angle`, `Ratio`, `Point2D`, `Size2D`, `Rect2D`, `Insets`, `RelativeRect` and `ColorSpec` for lengths, angles, percentages, geometry and colors instead of bare numbers (rule API5). | P0 | M0 | A |
| IR-CORE-003 | No public type in this chapter MAY reference `System.Drawing`; interop with `System.Drawing.Color` MAY ship only in a separate optional package (rule API12). | P0 | M0 | A |
| IR-CORE-004 | The value codecs and `InvariantFormat` MUST carry `[EditorBrowsable(EditorBrowsableState.Advanced)]`. | P1 | M0 | A |
| IR-CORE-005 | Every value type MUST have a source-generation-compatible `System.Text.Json` converter that reads the literal grammar of §6.13 and writes the canonical form, without reflection. | P0 | M1 | U |
| IR-CORE-006 | Every public `Parse` method MUST have a `TryParse` counterpart that does not throw. | P0 | M0 | A |

## 5. Serialization mapping

The color codec (`DrawingColorCodec`, in the PPTX layer of the `PowerSharp` assembly because it reads and writes XML) is shared by every chapter whose model holds colors: themes, fills, lines, effects, text, tables, charts and SmartArt. It works on local names after the namespace normalization of [06](06-packaging.md), so the same code reads Transitional, Strict and 1st-edition packages. Value codecs (§3.5) live in `PowerSharp.Primitives` and know nothing about XML readers.

### 5.1 Color choice elements (`EG_ColorChoice`)

| Element | Attributes (type, use) | Model |
|---|---|---|
| `a:srgbClr` | `val` (`ST_HexColorRGB`, required) | `ColorKind.Srgb`, `Srgb` |
| `a:scrgbClr` | `r`, `g`, `b` (`ST_Percentage`, required) | `ColorKind.ScRgb`, `ScRgb` |
| `a:hslClr` | `hue` (`ST_PositiveFixedAngle`), `sat`, `lum` (`ST_Percentage`), all required | `ColorKind.Hsl`, `Hsl` |
| `a:sysClr` | `val` (`ST_SystemColorVal`, required), `lastClr` (`ST_HexColorRGB`, optional) | `ColorKind.System`, `System`, `LastColor` |
| `a:schemeClr` | `val` (`ST_SchemeColorVal`, required) | `ColorKind.Scheme`, `Scheme` |
| `a:prstClr` | `val` (`ST_PresetColorVal`) | `ColorKind.Preset`, `Preset` |

Each element contains zero or more transform elements (`EG_ColorTransform`, §5.2) in any order and number.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CORE-001 | `a:srgbClr@val` MUST map to `ColorSpec.Srgb`; a missing or invalid value MUST be read as an `Unknown` spec keeping the raw text, with PS0417, and writers MUST emit six uppercase hex digits. | P0 | M1 | R |
| SR-CORE-002 | `a:scrgbClr@r`, `@g` and `@b` MUST map to `ColorSpec.ScRgb` through the percentage codec for the package syntax; a missing attribute MUST read as 0% with PS0410. | P0 | M1 | R |
| SR-CORE-003 | `a:hslClr@hue`, `@sat` and `@lum` MUST map to `ColorSpec.Hsl`; a missing attribute MUST read as 0 with PS0410. | P0 | M1 | R |
| SR-CORE-004 | `a:sysClr@val` MUST map to `ColorSpec.System` and `@lastClr` to `LastColor`; writers MUST emit `lastClr` when the model has one, and for system colors created through the API MUST emit `lastClr` from the table of §6.11. | P0 | M1 | R |
| SR-CORE-005 | `a:schemeClr@val` MUST map to `ColorSpec.Scheme`. | P0 | M1 | R |
| SR-CORE-006 | `a:prstClr@val` MUST map to `ColorSpec.Preset`, and writers MUST emit the token of the stored member, so that alias spellings read from a file are written back unchanged. | P0 | M1 | R |
| SR-CORE-007 | An element in an understood DrawingML namespace that is not one of the six color models, found where a color choice is expected, MUST be kept as an `Unknown` spec holding the whole element as raw XML and re-emitted verbatim. | P1 | M1 | R |
| SR-CORE-008 | Where a parent allows exactly one color choice and several are present, readers MUST use the first, keep the others as preserved content of the parent model node (spec 01 §6.4) and report PS0406. | P1 | M1 | R |
| SR-CORE-009 | Readers MUST read transform children in document order into `ColorSpec.Transforms`, and writers MUST emit them in the same order. | P0 | M1 | R |
| SR-CORE-010 | Unknown child elements of a color element MUST be kept in `OpaqueChildren` with their index and re-emitted at that index; unknown attributes on the color element or on a transform element MUST be kept in `OpaqueAttributes` and re-emitted on the same element; content in ignorable namespaces is first handled by the markup-compatibility rules of chapter 06. | P1 | M1 | R |
| SR-CORE-011 | Writers MUST write color elements in the DrawingML namespace of the target conformance (Transitional or Strict) using the prefix declared at the parent, and MUST NOT declare namespaces on each color element. | P0 | M1 | R |
| SR-CORE-012 | Attributes of color and transform elements MUST be written in schema order (`val` before `lastClr`; `r`, `g`, `b`; `hue`, `sat`, `lum`). | P1 | M1 | R |

### 5.2 Transform elements (`EG_ColorTransform`)

| Element | Kind | `val` type | Range | Space (§6.8) |
|---|---|---|---|---|
| `a:tint` | Tint | `ST_PositiveFixedPercentage` | 0%–100% | linear |
| `a:shade` | Shade | `ST_PositiveFixedPercentage` | 0%–100% | linear |
| `a:comp` | Complement | none | — | encoded |
| `a:inv` | Inverse | none | — | linear |
| `a:gray` | Gray | none | — | linear |
| `a:alpha` | Alpha | `ST_PositiveFixedPercentage` | 0%–100% | alpha |
| `a:alphaOff` | AlphaOffset | `ST_FixedPercentage` | −100%–100% | alpha |
| `a:alphaMod` | AlphaModulation | `ST_PositivePercentage` | ≥ 0% | alpha |
| `a:hue` | Hue | `ST_PositiveFixedAngle` | [0°, 360°) | HSL |
| `a:hueOff` | HueOffset | `ST_Angle` | Int32 | HSL |
| `a:hueMod` | HueModulation | `ST_PositivePercentage` | ≥ 0% | HSL |
| `a:sat`, `a:satOff`, `a:satMod` | Saturation, SaturationOffset, SaturationModulation | `ST_Percentage` | Int32 | HSL |
| `a:lum`, `a:lumOff`, `a:lumMod` | Luminance, LuminanceOffset, LuminanceModulation | `ST_Percentage` | Int32 | HSL |
| `a:red`, `a:redOff`, `a:redMod` | Red, RedOffset, RedModulation | `ST_Percentage` | Int32 | linear |
| `a:green`, `a:greenOff`, `a:greenMod` | Green, GreenOffset, GreenModulation | `ST_Percentage` | Int32 | linear |
| `a:blue`, `a:blueOff`, `a:blueMod` | Blue, BlueOffset, BlueModulation | `ST_Percentage` | Int32 | linear |
| `a:gamma` | Gamma | none | — | linear to encoded |
| `a:invGamma` | InverseGamma | none | — | encoded to linear |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CORE-020 | `a:tint@val` and `a:shade@val` MUST be read as `ST_PositiveFixedPercentage` into `Tint` and `Shade`. | P0 | M1 | R |
| SR-CORE-021 | `a:comp`, `a:inv`, `a:gray`, `a:gamma` and `a:invGamma` MUST be read as transforms without a value; any attributes on them MUST be kept as opaque attributes. | P0 | M1 | R |
| SR-CORE-022 | `a:alpha@val` (`ST_PositiveFixedPercentage`), `a:alphaOff@val` (`ST_FixedPercentage`) and `a:alphaMod@val` (`ST_PositivePercentage`) MUST map to `Alpha`, `AlphaOffset` and `AlphaModulation`. | P0 | M1 | R |
| SR-CORE-023 | `a:hue@val` (`ST_PositiveFixedAngle`), `a:hueOff@val` (`ST_Angle`) and `a:hueMod@val` (`ST_PositivePercentage`) MUST map to `Hue`, `HueOffset` and `HueModulation`. | P0 | M1 | R |
| SR-CORE-024 | The `@val` of the sat, lum, red, green and blue families (`ST_Percentage`) MUST map to the matching kinds. | P0 | M1 | R |
| SR-CORE-025 | A transform element whose required `val` is missing or invalid MUST be kept with its raw text as an opaque child at its position, MUST NOT take part in resolution, and MUST be reported with PS0410. | P1 | M1 | R |
| SR-CORE-026 | Out-of-range transform values MUST be stored as read and clamped only for resolution (PS0403); writers MUST clamp values outside the schema range and report PS0420, so that output always validates. | P0 | M1 | R |

### 5.3 Simple types

| Type | Lexical form (Transitional) | Strict difference | Range | PowerSharp |
|---|---|---|---|---|
| `ST_CoordinateUnqualified` | `xsd:long` | none | −27,273,042,329,600 to 27,273,042,316,900 | `Length` |
| `ST_Coordinate` | union of `ST_CoordinateUnqualified` and `ST_UniversalMeasure` | none | as above | `Length` |
| `ST_Coordinate32Unqualified` | `xsd:int` | none | Int32 | `Length` |
| `ST_Coordinate32` | union of `ST_Coordinate32Unqualified` and `ST_UniversalMeasure` | none | Int32 | `Length` |
| `ST_PositiveCoordinate` | `xsd:long` | none | 0 to 27,273,042,316,900 | `Length` |
| `ST_PositiveCoordinate32` | `xsd:int` | none | 0 to Int32.MaxValue | `Length` |
| `ST_LineWidth` | `xsd:int` | none | 0 to 20,116,800 | `Length` |
| `ST_UniversalMeasure` | decimal with suffix mm, cm, in, pt, pc or pi | none | — | `Length` |
| `ST_Angle` | `xsd:int` | none | Int32 | `Angle` |
| `ST_FixedAngle` | `xsd:int` | none | (−5,400,000, 5,400,000) | `Angle` |
| `ST_PositiveFixedAngle` | `xsd:int` | none | [0, 21,600,000) | `Angle` |
| `ST_FOVAngle` | `xsd:int` | none | [0, 10,800,000] | `Angle` |
| `ST_Percentage` | union of `xsd:int` and percent string | percent string only | Int32 units | `Ratio` |
| `ST_PositivePercentage` | union of non-negative `xsd:int` and percent string | percent string only | ≥ 0 | `Ratio` |
| `ST_FixedPercentage` | union of `xsd:int` and percent string | percent string only | −100,000 to 100,000 units | `Ratio` |
| `ST_PositiveFixedPercentage` | union of `xsd:int` and percent string | percent string only | 0 to 100,000 units | `Ratio` |
| `ST_OnOff` | `xsd:boolean` plus "on" and "off" | `xsd:boolean` only | — | `bool` |
| `ST_HexColorRGB` | `xsd:hexBinary`, length 3 | none | — | `Rgb24` |
| `ST_Guid` | "{8-4-4-4-12}" hex pattern | none | — | `Guid` |
| `ST_Xstring` | string with `_xHHHH_` escapes | none | — | `string` |
| `xsd:boolean` | true, false, 1, 0 | none | — | `bool` |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CORE-040 | Each simple type in the table MUST map to its PowerSharp type with the stated range, using the codec of §4.11 to §4.13 selected by `CoordinateType`, `AngleType` or `PercentageType`. | P0 | M0 | U |
| SR-CORE-041 | The reader of each part MUST pass the package's `OoxmlValueSyntax` (from chapter 06's conformance detection) to every percentage and on/off codec it calls. | P0 | M1 | R |
| SR-CORE-042 | Writers MUST emit `xsd:boolean` attributes as "1" and "0", the form PowerPoint writes, unless the owning chapter specifies "true" and "false" for a field. | P0 | M1 | R |
| SR-CORE-043 | Writers MUST omit `CT_RelativeRect` attributes whose value is 0, the schema default. | P1 | M1 | R |
| SR-CORE-044 | `CT_Ratio` (`n`, `d`) MUST be written exactly as stored in `Rational`, including non-reduced fractions. | P1 | M1 | R |
| SR-CORE-045 | `CT_PositiveSize2D` values below zero MUST be clamped to zero when read (PS0411), and `CT_Point2D` values MUST accept the full `ST_Coordinate` range. | P0 | M1 | R |
| SR-CORE-046 | `ST_Xstring` values MUST be decoded on read and encoded on write by the owning chapter's reader and writer through `DecodeXstring` and `EncodeXstring`, so that the model holds plain text. | P0 | M1 | R |
| SR-CORE-047 | `dcterms:W3CDTF` values MUST keep their precision and offset presence through `W3cDateTime` so that unchanged values are written back character for character. | P0 | M1 | R |

### 5.4 Editions and Office behaviour

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-CORE-070 | Readers MUST accept ECMA-376 1st-edition (2006) content, whose percentages are always integers and whose preset color tokens are a subset of the 2016 enumeration, with the same codecs. | P0 | M1 | R |
| SR-CORE-071 | Writers in 1st-edition compatibility mode MUST write only `ST_PresetColorVal` tokens present in the 1st-edition enumeration, replacing later tokens with the 1st-edition token of the same RGB value. | P2 | M1 | R |
| SR-CORE-072 | Readers MUST accept every value form that [MS-OI29500] documents PowerPoint as writing or tolerating for the elements and simple types of this chapter, and the E04 standards-review task MUST list each applicable note in this section with its note identifier. | P1 | M1 | M |
| SR-CORE-073 | Chapters 22 and 23 MUST map [MS-ODRAW] `OfficeArtCOLORREF` values and ODF color attributes onto `ColorSpec` (sRGB, scheme or system kinds) and MUST NOT define separate color types. | P1 | M5 | A |

#### 5.4.1 Review of [MS-OI29500]

The review of T04.07.05 covers [MS-OI29500] revision 25.0 (2026-08-18), read on Microsoft Learn (`https://learn.microsoft.com/en-us/openspecs/office_standards/ms-oi29500/`, page names below are the GUIDs of that site). It checked every entry of the document for the six color models (§5.1), the 28 transforms (§5.2) and the simple types of §5.3. A note is identified as `2.1.N(x)`: section 2.1.N of [MS-OI29500] and the letter of the note in it, as chapter 07 cites. The document has no entry for `srgbClr`, `scrgbClr`, `schemeClr`, `comp`, `inv`, `gray`, `gamma` and `invGamma` (§5.1, §5.2), and none for `ST_Angle`, `ST_FixedAngle`, `ST_PositiveFixedAngle`, `ST_FOVAngle`, `ST_Coordinate32Unqualified`, `ST_PositiveCoordinate32`, `ST_UniversalMeasure`, `ST_HexColorRGB`, `ST_SchemeColorVal`, `ST_SystemColorVal` and `ST_Guid`. For those, the standard is the only source.

**Percentages: both lexical forms (D1).** Every note below says the same: the standard writes a percentage with a trailing percent sign, while Office reads that form or an integer count of 1/1,000 percent (`75000`), and writes only the integer. The reader takes both forms in every package (SR-CORE-041, §4.13), so no further rule is needed; the integer form in a Strict package is accepted with PS0412.

| Note | Element or type | What the note says (paraphrase) | Page |
|---|---|---|---|
| 2.1.1218(b) | `a:alpha` | Percentage read with or without the sign (the note says floating point with a sign, or integer); written as integer. | `8d11d273-22a6-48b8-a212-2b60910659bd` |
| 2.1.1219(a) | `a:alphaMod` | Same percentage rule. | `82fa840c-591d-48d5-b930-0146192f4142` |
| 2.1.1220(a) | `a:alphaOff` | Same percentage rule. | `7ed8e6ff-d691-4d92-ad9b-73ec0a519eef` |
| 2.1.1221(b) | `a:blue` | Same percentage rule. | `609636d5-4130-4679-b9b8-eebaa8424ae7` |
| 2.1.1222(a) | `a:blueMod` | Same percentage rule. | `fd5b54b2-e28a-4e60-9198-6cffa60a0e77` |
| 2.1.1223(a) | `a:blueOff` | Same percentage rule. | `c5764e71-7052-43ca-8d5c-d69caac0e480` |
| 2.1.1224(a) | `a:green` | Same percentage rule. | `918cbe28-c050-4ca2-ab4a-9fdf9e656a6f` |
| 2.1.1225(a) | `a:greenMod` | Same percentage rule. | `e372eb22-2ed3-4f6b-bdc4-55f4c3379d83` |
| 2.1.1226(a) | `a:greenOff` | Same percentage rule. | `6608a2d4-e5c7-4de2-8aa6-4977e614c1c5` |
| 2.1.1227(a) | `a:hslClr` | Same percentage rule, for the `sat` and `lum` attributes. | `3b541eef-c2ea-4134-9e73-932962cedf9f` |
| 2.1.1229(a) | `a:hueMod` | Same percentage rule. | `bb6242e7-b6c5-458c-97a4-6e01f8544fbc` |
| 2.1.1231(b) | `a:lum` | Same percentage rule. | `a71c29ec-88db-4dcc-8e5a-c4d216d68ea3` |
| 2.1.1232(a) | `a:lumMod` | Same percentage rule. | `bbae8916-01d7-48ac-ae07-ff5d30130967` |
| 2.1.1233(b) | `a:lumOff` | Same percentage rule. | `fa8c6409-ddd0-46bd-b995-0b00342d9aeb` |
| 2.1.1235(a) | `a:red` | Same percentage rule. | `b7378f27-0ccb-4534-905a-6b72f3629e84` |
| 2.1.1236(a) | `a:redMod` | Same percentage rule. | `3bbe53b4-cdef-4500-a740-b6d7db05ff8d` |
| 2.1.1237(a) | `a:redOff` | Same percentage rule. | `7324b5d8-d9cb-4b22-b0a1-bb247e1b9244` |
| 2.1.1238(b) | `a:sat` | Same percentage rule. | `6e285ca3-61b9-4a40-93be-af70277dcd71` |
| 2.1.1239(a) | `a:satMod` | Same percentage rule. | `157e5791-9c51-4251-ae90-7dd58ae69778` |
| 2.1.1240(b) | `a:satOff` | Same percentage rule. | `4739545e-c381-406d-9f09-2fcbe7d8e3af` |
| 2.1.1241(a) | `a:shade` | Same percentage rule. | `948409b0-90f7-4b6a-85ee-2e3eefa3d0fd` |
| 2.1.1243(a) | `a:tint` | Same percentage rule. | `376a9585-53ee-4ab6-9a86-b58cafd200ba` |
| 2.1.1322(a) | `ST_FixedPercentage` | Same percentage rule, stated for the type. | `caf86f68-14a2-4da3-9587-8b7c9b671ba7` |
| 2.1.1329(a) | `ST_Percentage` | Same percentage rule, stated for the type. | `ff18a37e-9bd7-4338-9c37-1e285b5a5dd2` |
| 2.1.1331(a) | `ST_PositiveFixedPercentage` | Same percentage rule, stated for the type. | `1c25f0ef-b879-47f0-af0c-b1b0d40f7d05` |
| 2.1.1332(a) | `ST_PositivePercentage` | Same percentage rule, stated for the type. | `c1f1feac-e34c-48d5-b2e2-f67bb67113e7` |

**Other notes on the color elements.**

| Note | Element | What the note says (paraphrase) | Disposition | Page |
|---|---|---|---|---|
| 2.1.1218(a) | `a:alpha` | `val` is used as a percentage by several elements. | Information; no deviation. The same sentence is 2.1.1221(a) for `a:blue`. | `8d11d273-22a6-48b8-a212-2b60910659bd` |
| 2.1.1228(a) | `a:hue` | Repeats the percentage rule (D1) for an element that holds an angle. | Not adopted (D2). | `6b2abb5b-132d-435c-88e8-4f9c0294885f` |
| 2.1.1230(a) | `a:hueOff` | Repeats the percentage rule (D1) for an element that holds an angle. | Not adopted (D2). | `2c21486a-21e4-4672-8ef2-c1a741771549` |
| 2.1.1233(a) | `a:lumOff` | Office does not support the element and may show an unexpected color. | Accepted (D3). | `fa8c6409-ddd0-46bd-b995-0b00342d9aeb` |
| 2.1.1240(a) | `a:satOff` | Office does not support the element and may show an unexpected color. | Accepted (D3). | `4739545e-c381-406d-9f09-2fcbe7d8e3af` |
| 2.1.1231(a) | `a:lum` | A child `lum` overrides the luminance given as an attribute of the parent. | Accepted (D4). | `a71c29ec-88db-4dcc-8e5a-c4d216d68ea3` |
| 2.1.1238(a) | `a:sat` | A child `sat` overrides the saturation given as an attribute of the parent. | Accepted (D4). | `6e285ca3-61b9-4a40-93be-af70277dcd71` |
| 2.1.1234(a) | `a:prstClr` | Office requires `val`, which the schema leaves optional. | Accepted (D5). | `848c9693-a348-4120-b597-e50b34988b5a` |
| 2.1.1242(a) | `a:sysClr` | `lastClr` is optional and holds the RGB value of the last system color used. | Accepted (D6). | `cfb7a112-dc19-44ab-9def-be5e19198aca` |

**Notes on the simple types.**

| Note | Type | What the note says (paraphrase) | Disposition | Page |
|---|---|---|---|---|
| 2.1.1333(a) | `ST_PresetColorVal` | Office also knows the value `transparent`, reads it as RGB 255,255,255 and persists it. | Accepted (D7). | `cc8be648-0286-48f8-8f8e-66b878d23432` |
| 2.1.1319(b) | `ST_Coordinate` | Office reads a length with a unit or an EMU count, and writes EMU counts. | Accepted (D8). | `c35b4461-26a2-4788-a41b-0c99a6c691d8` |
| 2.1.1320(a) | `ST_Coordinate32` | Same as 2.1.1319(b). | Accepted (D8). | `d79b2e50-4715-4cb0-9e8c-bfe7d87d113d` |
| 2.1.1319(a) | `ST_Coordinate` | Word and PowerPoint restrict the type to the Int32 range, not the 64-bit range of the standard. | Accepted (D9). | `c35b4461-26a2-4788-a41b-0c99a6c691d8` |
| 2.1.1330(a) | `ST_PositiveCoordinate` | Word and PowerPoint restrict the type to at most 2,147,483,647. | Accepted (D9). | `518012eb-e873-4507-8119-2c51bf1081ed` |
| unnumbered | `ST_CoordinateUnqualified` | The description page of the type (not a numbered note) repeats the Int32 limit of Word and PowerPoint 2007; the 64-bit range applies to Excel 2007 only. | Accepted (D9). | `afb7e140-b259-4901-8af4-d4a514f50db9` |
| 2.1.1326(a) | `ST_LineWidth` | A line of width 0 is drawn as the thinnest line that the device can draw. | Accepted (D10); a rendering rule. | `5550378c-b28d-4a11-ab1e-6c6a64630186` |
| 2.1.1747(a) | `ST_Xstring` | Office does not allow an escaped line feed or tab in the content of the type. | Accepted (D11). | `d34ae755-c53f-4a44-a363-c6dd3ee018a4` |
| 2.1.1747(b) | `ST_Xstring` | A carriage return is always escaped; a line feed and a tab only inside an attribute; an underscore only when it opens something that looks like `_xHHHH_`. | Accepted (D11); a writing rule. | `d34ae755-c53f-4a44-a363-c6dd3ee018a4` |
| 2.1.1747(c) | `ST_Xstring` | Excel accepts `_x005f_` only to escape the first underscore of a string of the form `_xHHHH_`. | Not applicable to PowerPoint; the encoder's rule already matches. | `d34ae755-c53f-4a44-a363-c6dd3ee018a4` |
| 2.1.1744(a) | `ST_OnOff` | Word uses the default value that the element gives. | Not applicable: WordprocessingML. | `aacf0e0f-e339-40ed-8532-ff57a2e6f8a6` |
| 2.1.1893(a)–(l) | `ST_ColorType` (Part 4, VML) | The color grammar of legacy VML: palette names, `rgb(r,g,b)`, three-digit hex, `wincolor(n)`, shape property names and recoloring instructions. | Not applicable: VML is not a DrawingML color; no chapter in this specification reads `ST_ColorType`. | `57afc635-3ade-4d41-a731-3702bf735c42` |

**Accepted deviations.** Each has one reader test in `tests/PowerSharp.Tests/Formats/Pptx/Drawing/OfficeDeviationTests.cs`.

| Id | Deviation | Reader behaviour | Test |
|---|---|---|---|
| D1 | Percentages in both forms, any type, any package class | Every percentage attribute (transform values, `a:scrgbClr`, `a:hslClr`, the four percentage types) is decoded as `75000` and as `75%`, with decimals (`12.5%` is 12,500 units), to the same `Ratio`. In a Strict package the integer form is read and noted with PS0412. | `Transform_ReadsTheIntegerFormAndThePercentSignFormAsOneValue`, `Transform_InAStrictPackage_StillReadsTheIntegerFormThatOfficeWrites`, `HslAndScRgbAttributes_ReadTheIntegerFormAndThePercentSignForm`, `PercentageTypes_ReadTheIntegerFormAndThePercentSignFormAsOneValue` |
| D2 | A percent sign on `a:hue` and `a:hueOff` | Not adopted. The two notes repeat the percentage sentence, but both elements hold an angle (`ST_PositiveFixedAngle`, `ST_Angle`), and no note says what percentage an angle maps to. A value with a percent sign is not a transform: it is kept as an opaque child at its position, with PS0410 (SR-CORE-025). Revisit when Microsoft states the mapping (open question 9, tracked as D-157). | `HueAndHueOffset_WithAPercentSign_AreNotATransformAndAreKeptOpaque`, `HueAndHueOffset_AsIntegersOf1Per60000Degree_AreRead` |
| D3 | `a:lumOff` and `a:satOff` are unsupported by Office | The reader reads and keeps them in document order like every transform, so that no value is lost and files round-trip. Whether to apply them is the resolver's choice (chapter 05); the specified behaviour of the standard is the default. | `LuminanceOffsetAndSaturationOffset_AreReadAndKeptInDocumentOrder` |
| D4 | A child `a:sat` or `a:lum` wins over the attribute of the parent | The reader does not merge them: the attribute stays in `ColorSpec.Hsl`, and the child stays a transform after it. Applying transforms after the base color then gives Office's result. | `SaturationAndLuminanceChildren_AreKeptAsTransformsNextToTheAttributesOfTheParent` |
| D5 | `a:prstClr@val` is required | A missing `val` gives a preset spec with an empty token and PS0410; an empty `val` gives the same spec without a reader diagnostic, like an empty scheme or system color. The element is written back as it was, and the resolver treats both as a color that failed to resolve (PS0402). | `PresetColorWithoutAValue_IsAPresetWithAnEmptyTokenAndPs0410`, `PresetColorWithAnEmptyValue_IsAPresetWithAnEmptyTokenAndNoReaderDiagnostic` |
| D6 | `a:sysClr@lastClr` is optional and records the last RGB value | The reader keeps `lastClr` as `LastColor` when it is there and has none when it is not, without a diagnostic. | `SystemColor_KeepsTheLastColorWhenThereIsOneAndNoneWhenThereIsNot` |
| D7 | `ST_PresetColorVal` also has `transparent` (RGB 255,255,255) | The reader keeps the token as the raw token of a preset spec without a diagnostic, and the writer gives it back unchanged. The resolver MUST read the token `transparent` as RGB 255,255,255 and MUST NOT report PS0402 for it; this is open until the color resolver of chapter 05 exists. | `PresetColorTransparent_IsKeptAsTheRawTokenOfAPresetSpecWithoutADiagnostic` |
| D8 | Lengths with a unit where `ST_Coordinate` or `ST_Coordinate32` is used | An EMU count and every universal measure (`1in`, `72pt`, `25.4mm`, `2.54cm`, `6pc`, `6pi`) give the same `Length`, in both conformance classes. | `Coordinate_ReadsAnEmuCountAndEveryUniversalMeasureAsOneLength`, `Coordinate_ReadsANegativeMeasure` |
| D9 | Word and PowerPoint limit `ST_Coordinate`, `ST_CoordinateUnqualified` and `ST_PositiveCoordinate` to Int32 | The reader keeps the range of §5.3, which contains Office's, so a value that only another producer writes is read as it is. A writer whose target is PowerPoint (chapter 21) keeps these types to the Int32 range. | `Coordinate_BeyondInt32ButInsideTheStandardRange_IsReadWithoutADiagnostic` |
| D10 | A line of width 0 is drawn as the thinnest line | The reader keeps the 0 and the writer writes it back. The rendering of a zero width belongs to the line rendering of chapters 10 and 24. | `LineWidth_Zero_IsKeptAsZero` |
| D11 | `ST_Xstring` escapes of line feed, tab and carriage return | The reader decodes every well-formed `_xHHHH_` escape, whatever character it names, and never decodes its own output (`_x005F_x0041_` is the text `_x0041_`). The note on what Office writes (2.1.1747(b)) is met by XML writing: the XML writer escapes carriage return, line feed and tab in attributes as character references. | `Xstring_DecodesEveryWellFormedEscape` |

Open points of this review, for the owner: D2 (the percent form of an angle), D7 (resolving `transparent`), D9 (the Int32 limit on the writer side) and D11 (whether `EncodeXstring` should itself escape a carriage return; it does not today, because the XML writers do) are not decided by [MS-OI29500]. Each default above keeps all data and loses nothing; none changes a requirement row.

## 6. Behaviour and algorithms

### 6.1 Rounding

- "Round" without qualification means round to nearest with ties away from zero (`MidpointRounding.AwayFromZero`), applied once, at the end of a computation.
- Conversions from `double` (`FromPoints`, `FromInches`, …) compute `value × constant` in double precision and round. Because the EMU constants are exact integers, any input that is an exact multiple of the unit's EMU resolution converts exactly.
- Conversions from decimal text (universal measures, percent strings, length literals) never go through binary floating point: §6.2.
- `ToPagePoints` is the only path from EMU to `float` page space: `(float)(emu / 12700.0)`. Derived page quantities (centers, offsets, transforms) are computed in EMU or `double` first and converted once (RR-CORE-003).

### 6.2 Exact decimal conversion

Universal measures (`2.54cm`), percent strings (`33.333%`) and agent literals are converted exactly:

1. Split the text into sign, integer digits, fraction digits and suffix. Reject anything else (no exponent, no inner whitespace, no Unicode digits).
2. Reject more than 256 characters (FR-CORE-239). Leading zeros are allowed.
3. Form the integer mantissa `m` from integer and fraction digits and the scale `k` (number of fraction digits). If `k` exceeds 30, keep the first 30 fraction digits and remember whether any discarded digit is non-zero (sticky bit for rounding).
4. Compute `value = m × unitNumerator / (unitDenominator × 10^k)` with `Int128` arithmetic. Unit factors: mm = 36,000, cm = 360,000, in = 914,400, pt = 12,700, pc and pi = 152,400 EMU; percent = 1,000 units per 1%.
5. Round the quotient with ties away from zero, using the remainder and sticky bit. Report `Rounded` when the remainder or sticky bit was non-zero for types whose precision is part of the contract (percentages, PS0413).
6. Apply the type's range (§6.3).

### 6.3 Range enforcement

1. Parse (whitespace collapse, lexical check). Failure gives `Invalid`, or `Empty` for an empty value.
2. Lenient acceptance of non-canonical forms (FR-CORE-233, FR-CORE-236, FR-CORE-253, FR-CORE-271) gives `NonCanonical` or `Rounded`.
3. Range check of the target type. Out-of-range values are clamped (or, for `ST_PositiveFixedAngle`, normalized modulo 21,600,000) and give `Clamped`.
4. When several statuses apply, the result carries the most severe in the order `Invalid` > `Clamped` > `Rounded` > `NonCanonical` > `Ok`.

Readers store clamped values in the model only for attributes whose consumers need a valid value at load (for example `CT_PositiveSize2D`). For color transforms and other values that round-trip, readers store the value as read and clamp when it is used (SR-CORE-026). Writers always clamp to the schema range and report PS0420.

### 6.4 Angle normalization

`Normalize(u) = ((u mod 21,600,000) + 21,600,000) mod 21,600,000` computed in `long`. `NormalizeSigned` maps the normalized value v to `v − 21,600,000` when `v > 10,800,000`. Neither is applied implicitly (FR-CORE-046).

### 6.5 sRGB transfer functions

Per IEC 61966-2-1, for a component c in [0, 1]:

```
decode(c) = c / 12.92                          if c ≤ 0.04045
          = ((c + 0.055) / 1.055) ^ 2.4        otherwise
encode(l) = 12.92 × l                          if l ≤ 0.0031308
          = 1.055 × l ^ (1 / 2.4) − 0.055      otherwise
```

Both use `DeterministicMath.Pow`. Values are clamped to [0, 1] before decoding and after encoding.

### 6.6 Deterministic math

`DeterministicMath` gives bit-identical results everywhere by fixing the algorithm, not by trusting the platform:

- Range reduction with exact multi-part constants, then fixed polynomial evaluation with a fixed operation order. No `Math.FusedMultiplyAdd`, no platform intrinsics for transcendental functions, no reliance on the JIT's contraction choices.
- `SinCos` returns exact values for multiples of π/2 when the input is produced by `Angle.Radians` of a multiple of 90° (the `Angle` overload checks the integer units first).
- The polynomials and constants are derived by the PowerSharp team from published methods, or ported from permissively licensed reference algorithms with the notice required by [ADR-0009](adr/0009-mit-license.md) (open question 8).
- Accuracy is checked against a high-precision reference in the tests (TR-CORE-007).

### 6.7 RGB and HSL conversion

The running color is gamma-encoded sRGB (R, G, B in [0, 1]) plus alpha. HSL uses the hexcone model on gamma-encoded components, which is what PowerPoint's luminance-based palette variants follow (§6.10).

RGB to HSL:

```
max = max(R, G, B); min = min(R, G, B); L = (max + min) / 2
if max == min: H = 0; S = 0
else:
  d = max − min
  S = d / (max + min)          if L ≤ 0.5
    = d / (2 − max − min)      otherwise
  H = 60 × ((G − B) / d)       if max == R   (then add 360 if negative)
    = 60 × ((B − R) / d + 2)   else if max == G
    = 60 × ((R − G) / d + 4)   otherwise
```

HSL to RGB:

```
if S == 0: R = G = B = L
else:
  q = L × (1 + S)              if L < 0.5
    = L + S − L × S            otherwise
  p = 2 × L − q; h = H / 360
  R = f(h + 1/3); G = f(h); B = f(h − 1/3)
  f(t): t = t − floor(t)
        p + (q − p) × 6 × t          if t < 1/6
        q                            else if t < 1/2
        p + (q − p) × (2/3 − t) × 6  else if t < 2/3
        p                            otherwise
```

Ties in `max` are resolved in the order R, G, B. Every step of a transform list ends in RGB components in double precision, clamped to [0, 1], and an HSL step starts from them again. A hue or saturation is therefore lost where a step ends in white, black or a gray.

### 6.8 Transform semantics

Values: v is the transform value as a fraction (`Ratio.Units / 100,000`) or, for angles, in degrees. "linear" means the component is decoded with §6.5 before the step and encoded after it; "encoded" means the step works on gamma-encoded components; "HSL" means §6.7.

| Transform | Space | Step |
|---|---|---|
| tint | linear | c' = 1 − (1 − c) × v for R, G, B |
| shade | linear | c' = c × v for R, G, B |
| comp | encoded | c' = max + min − c for R, G, B |
| inv | linear | c' = 1 − c for R, G, B |
| gray | encoded | Y = 0.2126 R + 0.7152 G + 0.0722 B; R = G = B = Y |
| alpha | alpha | A' = v |
| alphaOff | alpha | A' = A + v |
| alphaMod | alpha | A' = A × v |
| hue | HSL | H' = v (degrees) |
| hueOff | HSL | H' = H + v (degrees) |
| hueMod | HSL | H' = H × v |
| sat, satOff, satMod | HSL | S' = v; S + v; S × v |
| lum, lumOff, lumMod | HSL | L' = v; L + v; L × v |
| red, redOff, redMod | linear | R' = v; R + v; R × v |
| green, greenOff, greenMod | linear | G' = v; G + v; G × v |
| blue, blueOff, blueMod | linear | B' = v; B + v; B × v |
| gamma | encode | c' = encode(c) for R, G, B (input treated as linear) |
| invGamma | decode | c' = decode(c) for R, G, B |

After each step: alpha, L and the RGB components are clamped to [0, 1]; H is normalized to [0, 360). S is not clamped: `satMod` above 100% on a saturated color such as `FFC000` moves its middle component (`satMod` 200% gives `FFFF00`), and a negative S turns the color to its complement. A step on an achromatic color that changes only H leaves the color unchanged (FR-CORE-174). An achromatic color that receives a saturation takes R and G as for hue 0, and B = 3 × p − 2 × q instead of p, clamped (`C0C0C0` with `sat` 75% gives `EF9100`): PowerPoint does not bring the hue −120° of the blue component back into the circle there. A chromatic color of hue 0 has no such exception.

The spaces and the clamping in this table are those of PowerPoint, measured as §6.10 describes. The standard's text gives the same spaces, except for `gray`: `scrgbClr` defines component percentages as linear light, `tint` and `shade` are defined as mixing with white and black, and the luminance family is defined in HSL. They stay selectable inside the engine (FR-CORE-176).

### 6.9 Resolution algorithm

`Resolve(spec, context)` with a depth counter starting at 0:

1. If depth exceeds 8 or the spec is already on the resolution stack: report PS0401 and return opaque black.
2. Base color by kind:
   - `Srgb`: (R, G, B) / 255, alpha 1.
   - `ScRgb`: each component `Units / 100,000` clamped to [0, 1] (PS0403 if clamped), encoded with §6.5, alpha 1.
   - `Hsl`: hue normalized to [0°, 360°), saturation and luminance clamped to [0, 1], converted with §6.7, alpha 1.
   - `Scheme`: `context.GetSchemeColor(slot)`; null gives opaque black with PS0404 (PS0405 for `PlaceholderColor`); otherwise resolve the returned spec recursively at depth + 1, which applies the returned spec's own transforms and may produce alpha below 1.
   - `System`: `LastColor` when present and `PreferLastColor`; else the policy override; else the table of §6.11.
   - `Preset`: the `ST_PresetColorVal` table.
   - `Unknown`, or a member equal to `Unknown`: opaque black with PS0402.
3. Apply the spec's transforms in order with §6.8, skipping transforms beyond the 256th (PS0407 once).
4. Clamp and convert the running color to `ColorF` (each component cast from double to float with round-to-nearest-even).

`Explain` runs the same algorithm and records the base color, each step's kind, value and result, and the diagnostic codes.

### 6.10 Calibration vectors

PowerPoint's theme palette shows "lighter" and "darker" variants of each theme color, written as `lumMod`/`lumOff` pairs. With the Office theme's Accent 1 (`4472C4`) and Text 1 (`000000`) and Background 1 (`FFFFFF`), the engine must produce the following within ±1 per channel (FR-CORE-175):

| Base | Transforms | Expected |
|---|---|---|
| 4472C4 | lumMod 20%, lumOff 80% | DAE3F3 |
| 4472C4 | lumMod 40%, lumOff 60% | B4C7E7 |
| 4472C4 | lumMod 60%, lumOff 40% | 8FAADC |
| 4472C4 | lumMod 75% | 2F5597 |
| 4472C4 | lumMod 50% | 203864 |
| 000000 | lumMod 95%, lumOff 5% | 0D0D0D |
| 000000 | lumMod 85%, lumOff 15% | 262626 |
| 000000 | lumMod 75%, lumOff 25% | 404040 |
| 000000 | lumMod 50%, lumOff 50% | 7F7F7F or 808080 |
| FFFFFF | lumMod 95% | F2F2F2 |
| FFFFFF | lumMod 85% | D9D9D9 |
| FFFFFF | lumMod 75% | BFBFBF |
| FFFFFF | lumMod 65% | A6A6A6 |
| FFFFFF | lumMod 50% | 7F7F7F or 808080 |

Exact halves (127.5) decide the tie rule of FR-CORE-198 (open question 3). PowerPoint 16.0 rounded them down in 416 of 487 measured cases and up in the others.

**Measured spaces and clamping.** `corpus/visual/colors/New-ColorTransformDeck.ps1` makes a deck in PowerPoint 16.0 (build 20625) with 2,196 swatches of one transform each, over 18 base colors (primaries, secondaries, grays, the Office accents), and 3,600 swatches with lists of two to five transforms. `ColorTransformVisualTests` compares the centers of the swatches in PowerPoint's picture with ours:

| Swatches | Within ±1 per channel |
|---|---|
| One transform | 2,196 of 2,196 |
| Lists of transforms | 3,598 of 3,600 |

The two others end a step within a rounding error of white, and the last bit decides whether the next step still finds a hue: of 60 colors whose luminance `lumOff` raises to exactly 1, PowerPoint kept the hue of 23; it kept all 60 one step of 255 below and none one step above. `hueMod` is left out of the lists: after another step the hue of a red is 0° or 359.999° by rounding alone, and `hueMod` makes different colors of the two (5 of 3,500 in a first deck). Base colors given as `hslClr` or `scrgbClr` were not measured. The rule for exact halves stays open (open question 3).

### 6.11 Preset and system color tables

Preset colors: `PresetColors.GetRgb` uses the RGB values listed for each token in ECMA-376-1:2016 `ST_PresetColorVal`. The 1st-edition abbreviations (for example `dkSlateGray`, `ltSkyBlue`, `medSeaGreen`) and the "grey" spellings have the same values as their full-name counterparts. The table is generated from the standard's text by a build-time tool and checked against the CSS Color 4 named colors; differences found by that check are listed here (none are expected).

System colors: there is no standard table, so PowerSharp defines one, using the default Windows 10 values that PowerPoint typically records in `lastClr`. Callers can override entries with `SystemColorPolicy.Overrides`.

| Token | RGB | Token | RGB | Token | RGB |
|---|---|---|---|---|---|
| scrollBar | C8C8C8 | background | 000000 | activeCaption | 99B4D1 |
| inactiveCaption | BFCDDB | menu | F0F0F0 | window | FFFFFF |
| windowFrame | 646464 | menuText | 000000 | windowText | 000000 |
| captionText | 000000 | activeBorder | B4B4B4 | inactiveBorder | F4F7FC |
| appWorkspace | ABABAB | highlight | 0078D7 | highlightText | FFFFFF |
| btnFace | F0F0F0 | btnShadow | A0A0A0 | grayText | 6D6D6D |
| btnText | 000000 | inactiveCaptionText | 000000 | btnHighlight | FFFFFF |
| 3dDkShadow | 696969 | 3dLight | E3E3E3 | infoText | 000000 |
| infoBk | FFFFE1 | hotLight | 0066CC | gradientActiveCaption | B9D1EA |
| gradientInactiveCaption | D7E4F2 | menuHighlight | 3399FF | menuBar | F0F0F0 |

### 6.12 Invariant number formatting

Integers: digits only, '-' for negatives. Doubles (`DoubleField.XsdDouble` and `XsdFloat`):

1. NaN and infinities: "NaN", "INF", "-INF" (FR-CORE-304).
2. Zero and negative zero: "0".
3. Otherwise compute the shortest decimal digit string d1…dn and exponent e (value = 0.d1…dn × 10^e) that round-trips to the same binary value (for `XsdFloat`, the same `float`).
4. If −7 < e ≤ 21, write fixed notation without trailing zeros or a trailing point ("0.000001", "123.5", "100000000000000000000").
5. Otherwise write "d1.d2…dnEx" with x = e − 1, no '+' sign and no zero padding ("1.5E-8", "1E21").

`DoubleField.XsdDecimal` always uses fixed notation (step 4 without the exponent limit). Digit generation is PowerSharp's own implementation of a published shortest-round-trip algorithm, so the output does not depend on the runtime's `"R"` formatting rules.

### 6.13 Literal grammars

Agents and API callers write values as literals. Names are case-insensitive on input; output is canonical (schema tokens, lowercase units).

```
length-literal  = json-integer                      ; EMU
                / number *SP length-unit
                / number "%"                        ; only with a declared reference dimension
length-unit     = "emu" / "pt" / "in" / "cm" / "mm" / "pc" / "px"     ; px = 1/96 in
angle-literal   = json-number                       ; degrees
                / number *SP ( "deg" / "rad" / "turn" )
ratio-literal   = json-number                       ; fraction, 0.75 = 75%
                / number "%"
number          = [ "-" / "+" ] ( 1*DIGIT [ "." *DIGIT ] / "." 1*DIGIT )

color-literal   = color-base *( 1*SP transform-call )
color-base      = hex-color / css-rgb / css-hsl / scrgb / scheme-name / preset-name / system-name
hex-color       = "#" ( 3HEXDIG / 6HEXDIG / 8HEXDIG )
scrgb           = "scrgb(" number "%" 2( sep number "%" ) ")"   ; linear-light components (scrgbClr)
css-rgb         = ( "rgb(" / "rgba(" ) channel 2( sep channel ) [ alpha-sep alpha ] ")"
css-hsl         = ( "hsl(" / "hsla(" ) number [ "deg" ] 2( sep number "%" ) [ alpha-sep alpha ] ")"
channel         = number [ "%" ]                    ; 0-255 or 0%-100%
alpha           = number [ "%" ]                    ; 0-1 or 0%-100%
sep             = *SP "," *SP / 1*SP
alpha-sep       = *SP ( "," / "/" ) *SP
scheme-name     = "accent1" / "accent2" / "accent3" / "accent4" / "accent5" / "accent6"
                / "dk1" / "lt1" / "dk2" / "lt2" / "tx1" / "tx2" / "bg1" / "bg2"
                / "hlink" / "folHlink" / "phClr"
                / "text1" / "text2" / "background1" / "background2" / "dark1" / "light1"
                / "dark2" / "light2" / "hyperlink" / "followedHyperlink"      ; aliases
preset-name     = <any ST_PresetColorVal token>
system-name     = "sys:" <any ST_SystemColorVal token>
transform-call  = transform-name "(" [ *SP ( ratio-literal / angle-literal ) *SP ] ")"
transform-name  = <the 28 element local names of §5.2> / "lighter" / "darker"
```

Rules:

- `#rgb` expands each digit (`#36c` = `#3366CC`). `#rrggbbaa` and CSS alpha become an `alpha` transform appended first.
- CSS `rgb()` and `hsl()` produce `Srgb` and `Hsl` specs (rounded to the model precision).
- `lighter(40%)` expands to `lumMod(60%) lumOff(40%)`; `darker(25%)` to `lumMod(75%)` (FR-CORE-135).
- Transform arguments use the type of §5.2: ratio literals for percentage types, angle literals for `hue` and `hueOff`; transforms without a value take empty parentheses.
- A bare name that is both a preset token and an alias is not possible: the scheme names and aliases above are not `ST_PresetColorVal` tokens.
- JSON object form, equivalent to the string form:

```json
{ "scheme": "accent1", "transforms": [ { "lumMod": "75%" }, { "lumOff": "10%" } ] }
{ "hex": "#4472C4" }
{ "preset": "cornflowerBlue", "transforms": [ { "alpha": 0.5 } ] }
{ "system": "windowText", "lastColor": "#000000" }
```

- Canonical output (`ColorText.Describe`): `#RRGGBB` for sRGB, the schema token for scheme and preset colors, `sys:` plus the schema token for system colors, `hsl(Hdeg S% L%)` and `scrgb(R% G% B%)`, then the transforms with canonical ratio and angle literals, all separated by single spaces: `accent1 lumMod(75%) lumOff(10%)`. A system color's `lastClr` is not part of the string form; the JSON object form carries it.

## 7. Rendering rules

This chapter does not draw. These rules govern how scene construction ([24](24-scene-construction.md)) and backends use its values.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-CORE-001 | Scene construction MUST convert every model color to `ColorF` through `ColorResolver` with the color context of the element being rendered (theme, color map and style in scope) before emitting display-list paints. | P0 | M2 | V |
| RR-CORE-002 | Colors MUST NOT be quantized to 8 bits before they reach a backend; quantization happens only in raster output encoders and in output formats that store 8-bit colors. | P0 | M2 | V |
| RR-CORE-003 | Each EMU value MUST be converted to page points with `ToPagePoints` exactly once; derived quantities (centers, offsets, rotation pivots) MUST be computed in EMU or double before that conversion. | P0 | M2 | U |
| RR-CORE-004 | Gradient stop colors MUST be resolved individually, including per-stop alpha transforms, before the display list interpolates them in the space spec 03 §4.3 defines. | P0 | M2 | V |
| RR-CORE-005 | Shape rotation and flip matrices MUST be built with `Affine.Rotation` and `Affine.Flip`, so that rotations by multiples of 90° produce exactly axis-aligned output. | P0 | M2 | V |
| RR-CORE-006 | Backends that store 8-bit colors (SVG and HTML hex colors, XPS sRGB colors, EMF color references, raster encoders) MUST quantize with the rule of FR-CORE-198. | P0 | M3 | U |
| RR-CORE-007 | Backends that store floating-point colors (PDF) MUST write the `ColorF` components with the invariant formatting of §6.12 rounded to at most five decimals, so that output is deterministic. | P1 | M3 | U |

## 8. Errors, limits and security

Document input never causes exceptions in this chapter's codecs; problems become statuses and diagnostics. API callers get exceptions for invalid arguments (`ArgumentOutOfRangeException`, `FormatException`, `OverflowException`).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-CORE-340 | Codecs and literal parsers MUST run in time linear in the input length and MUST NOT use regular expressions or backtracking. | P0 | M0 | F |
| FR-CORE-341 | Agent literals longer than 1,024 characters MUST be rejected with PSA0410 before parsing. | P0 | M1 | U |
| FR-CORE-342 | Color resolution MUST be bounded by the recursion limit of FR-CORE-192 and the transform limit of FR-CORE-177, so that resolving any spec costs at most 9 × 256 transform steps (the color and the 8 levels below it). | P0 | M0 | F |
| FR-CORE-343 | Every diagnostic code in the table below MUST be registered in the code registry of chapter 05 with its severity, category and remediation text. | P0 | M0 | C |
| FR-CORE-344 | Diagnostics raised while reading MUST be reported at most once per (code, part, attribute name) through the diagnostics reporter of chapter 05, which applies flood control. | P1 | M1 | U |

Diagnostic codes owned by this chapter:

| Code | Name | Severity | Meaning |
|---|---|---|---|
| PS0401 | ColorResolutionCycle | warning | Scheme or placeholder color recursion exceeded 8 levels or looped; black used |
| PS0402 | UnknownColorToken | warning | Unknown color model, preset, scheme or system token; black used, token kept |
| PS0403 | ColorValueOutOfRange | info | Base or transform value outside its range; clamped for resolution, kept as read |
| PS0404 | SchemeColorUnavailable | warning | No theme color for the slot in this context; black used |
| PS0405 | PlaceholderColorWithoutContext | warning | `phClr` used outside a style reference; black used |
| PS0406 | ExtraColorElement | info | More than one color choice where one is allowed; the first is used, the others preserved |
| PS0407 | TooManyColorTransforms | warning | More than 256 transforms; the rest are kept but not applied |
| PS0410 | InvalidValue | warning | A value could not be parsed for its type, or a required value is missing; the default is used |
| PS0411 | ValueClamped | info | A value outside its simple-type range was clamped or normalized on read |
| PS0412 | NonCanonicalValue | info | A value was accepted leniently (Transitional form in Strict, decimal in an integer field, on/off, unbraced GUID) |
| PS0413 | PrecisionReduced | info | A value was rounded to model precision |
| PS0414 | InvalidBoolean | warning | Not an `xsd:boolean` or `ST_OnOff` value |
| PS0415 | InvalidGuid | warning | Not an `ST_Guid` value |
| PS0416 | InvalidDateTime | warning | Not a W3CDTF date-time |
| PS0417 | InvalidHexColor | warning | Not six hex digits |
| PS0418 | InvalidUniversalMeasure | warning | Not a universal measure |
| PS0420 | ValueClampedOnWrite | warning | A writer clamped a model value to its schema range |
| PS0421 | NonFiniteValueOnWrite | warning | NaN or infinity could not be written to the target field; the default was written |
| PS0430 | ZeroDenominator | warning | A `CT_Ratio` has a zero denominator; treated as 1/1 |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-CORE-001 | Parsing an integer, coordinate, angle or percentage value MUST take under 20 ns and allocate nothing on the reference runner defined in chapter 35. | P1 | M0 | B |
| NFR-CORE-002 | Formatting any value type through `TryFormat` MUST allocate nothing. | P0 | M0 | B |
| NFR-CORE-003 | Resolving a scheme color with four transforms through a context with cached slot specs MUST take under 300 ns and allocate nothing. | P1 | M2 | B |
| NFR-CORE-004 | `DeterministicMath` sine, cosine and power MUST run within 2× the time of the corresponding `Math` functions on x64 and arm64. | P2 | M2 | B |
| NFR-CORE-005 | All types MUST be NativeAOT- and trim-compatible with zero warnings (no reflection, source-generated JSON). | P0 | M0 | C |
| NFR-CORE-006 | All public types MUST be safe for concurrent use without locks. | P0 | M0 | U |
| NFR-CORE-007 | Token tables (preset, scheme and system colors, transform names) MUST be static read-only data with allocation-free lookup from UTF-16 and UTF-8 spans. | P1 | M0 | B |
| NFR-CORE-008 | Every function in this chapter MUST produce bit-identical results on all Tier 1 and Tier 2 RIDs (constraint C8). | P0 | M0 | U |
| NFR-CORE-009 | Looking up an `ST_PresetColorVal` token from UTF-8 bytes MUST take under 30 ns. | P2 | M0 | B |
| NFR-CORE-010 | The code of this chapter MUST add at most 400 KB to the `PowerSharp.Primitives` assembly. | P2 | M7 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-CORE-001 | Unit tests MUST cover every requirement in §4 with positive, negative and boundary cases, including both ends of every range and one unit beyond each end. | P0 | M0 | U |
| TR-CORE-002 | Property-based tests MUST check, for random inputs, that format followed by parse returns the original value for every value type and both syntaxes. | P0 | M0 | U |
| TR-CORE-003 | Conversion tests MUST cover every `LengthUnit` at the `ST_Coordinate` bounds and decimal inputs whose exact rounding differs from naive binary rounding (for example "0.0000125in"). | P0 | M0 | U |
| TR-CORE-004 | Golden tests MUST contain at least 10 vectors per transform kind, plus the palette vectors of §6.10, with expected values computed by an independent arbitrary-precision reference implementation in the test project. | P0 | M0 | U |
| TR-CORE-005 | The calibration deck of §6.10 MUST be rendered by PowerPoint on the reference-render runner (D-010) and compared with resolver output within ±1 per channel; residual errors MUST be recorded in §6.10. | P1 | M2 | V |
| TR-CORE-006 | A corpus scan MUST parse every color element and every simple-type attribute in the round-trip corpus (chapter 36) and report counts per status; every `Invalid` result MUST be explained by a file tagged as malformed in the corpus manifest. | P0 | M1 | C |
| TR-CORE-007 | Cross-RID determinism tests MUST compute a fixed set of 100,000 conversions, transforms and `DeterministicMath` results on every Tier 1 and Tier 2 RID and compare the hash of the results with a golden hash. | P0 | M0 | U |
| TR-CORE-008 | Fuzz targets for every codec and literal parser MUST run in the fuzzing harness of chapter 36 with the oracle: no exception, a status always set, time linear in input length. | P0 | M1 | F |
| TR-CORE-009 | The codec suite MUST run under the tr-TR, ar-SA, fa-IR, de-DE, hi-IN and invariant cultures, and with `InvariantGlobalization` both true and false. | P0 | M0 | U |
| TR-CORE-010 | Round-trip tests MUST show that color elements with every transform kind, alias tokens, unknown tokens, opaque children and attributes, and Strict syntax are written back without semantic XML differences. | P0 | M1 | R |
| TR-CORE-011 | Schema validation tests MUST show that every value the writers emit validates against the ECMA-376-1:2016 Transitional and Strict schemas. | P0 | M1 | C |
| TR-CORE-012 | Contrast tests MUST reproduce known ratios within 0.01: black on white 21:1, #767676 on white 4.54:1, and a 50%-alpha black on white. | P0 | M1 | U |
| TR-CORE-013 | CIEDE2000 tests MUST reproduce the 34 reference pairs published by Sharma, Wu and Dalal (2005) within 1e-4. | P1 | M1 | U |
| TR-CORE-014 | Literal tests MUST cover every grammar branch of §6.13, every error code PSA0401 to PSA0410, and the canonical echo round-trip of FR-CORE-328. | P0 | M1 | U |
| TR-CORE-015 | Benchmarks MUST cover NFR-CORE-001 to NFR-CORE-009 and run in the performance suite of chapter 35 with a regression alert at +10%. | P1 | M2 | B |
| TR-CORE-016 | The analyzer rule of FR-CORE-300 MUST have positive and negative test cases and MUST run on every library project in CI. | P0 | M0 | C |

Exit criteria for E04:

1. Every P0 requirement of this chapter is implemented and tested at ≥ 95% line coverage of `PowerSharp.Primitives` units, geometry, colors and values.
2. The cross-RID determinism hash (TR-CORE-007) matches on all Tier 1 and Tier 2 RIDs.
3. The palette vectors of §6.10 pass, and the calibration results (TR-CORE-005) are recorded.
4. The color codec round-trips the M1 corpus with zero semantic differences in color elements.
5. The primitives JSON schema `$defs` are published and used by at least one operation of chapter 38.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| ColorFormat, IColorFormat | `ColorSpec` (declared color) and `ColorResolver.Resolve` (effective `ColorF`) | FR-CORE-130..143, FR-CORE-190..199, SR-CORE-001..012 | P0 | Kind-specific value members replace the RGB, float and HSL setters; immutable, so no `CopyFrom` |
| ColorOperation, IColorOperation | `ColorTransform` | FR-CORE-160..162 | P0 | Typed value (`Ratio` or `Angle`) instead of a float parameter |
| ColorOperationCollection, IColorOperationCollection | `ColorSpec.Transforms` with `WithTransforms` and `AddTransform` | FR-CORE-131, FR-CORE-134 | P0 | Immutable list; editing returns a new spec |
| ColorTransformOperation | `ColorTransformKind` | FR-CORE-160 | P0 | The same 28 kinds in schema order |
| ColorType | `ColorKind` | FR-CORE-130 | P0 | "Not defined" is a null `ColorSpec?` meaning inherit (01 §6.2) |
| ColorStringFormat | `ColorTextFormat` with `ColorText.Format` | FR-CORE-213 | P2 | `Vml` plus hex and CSS forms |
| PresetColor | `PresetColor` and `PresetColors` | FR-CORE-139..141, SR-CORE-006 | P0 | One member per ECMA-376 token including aliases |
| SchemeColor | `SchemeColor` | FR-CORE-137, SR-CORE-005 | P0 | Slot lookup through `IColorContext` implemented by chapter 08 |
| SystemColor | `SystemColor` and `SystemColorPolicy` | FR-CORE-138, FR-CORE-194, SR-CORE-004 | P0 | Built-in table, no operating-system lookup |
| NullableBool | `bool?` where null means inherit | FR-CORE-232, FR-CORE-233 | P0 | Nullability rule of 01 §6.2 |
| DomObject`1 | `ModelNode` (01 §6.1) | IR-ARC-010 | P0 | No generic parent-typed base class |
| PVIObject | `ModelNode` with declared values and the effective-value resolver (01 §6.3) | FR-ARC-030 | P0 | Property-value inheritance is the resolver, not a base class |
| IAccessiblePVIObject`1 | `GetEffective()` methods returning `EffectiveValue<T>` snapshots (01 §6.3) | FR-ARC-030 | P0 | |
| IGenericCloneable`1 | Typed `Clone()` methods on model nodes; `with` expressions on records | IR-CORE-001 | P1 | No `ICloneable` |
| IGenericCollection`1 | `IReadOnlyList<T>` plus explicit mutation methods (rule API4) | IR-ARC-003 | P0 | |

## 12. AI surface

Primitives have no document state, so this chapter adds no operations, no `ElementRef` steps and no lint rules. It defines how every other chapter's operations accept and return values, and the metrics two generic lint rules use.

### 12.1 Values in `DeckView`

| Value | JSON (`ToJson`) | Prompt text (`ToPromptText`) | Detail levels |
|---|---|---|---|
| Length | integer EMU; 38 adds percent of slide for bounds | points with up to 2 decimals: `72pt` | Outline (slide size), Layout, Style |
| Angle | number in degrees, up to 3 decimals | `45deg` | Layout (rotation), Style |
| Ratio | canonical ratio literal string: `"75%"` | `75%` | Style, Full |
| Color | object: `{ "theme": "accent1", "spec": "accent1 lumMod(75%)", "hex": "#2F5597", "alpha": 50, "nearest": "accent2" }`: `theme` is the slot that it names (FR-FMT-422); `spec` is there when the slot, or hex and alpha, do not say it all; `alpha` is a number in percent, left out when opaque; `nearest` is the theme slot of FR-CORE-329 | `#2F5597 (accent1 lumMod 75%)` | Style, Full |
| Insets, relative rectangles | objects of lengths or ratios with `left`, `top`, `right`, `bottom` | `l 7.2pt t 3.6pt r 7.2pt b 3.6pt` | Layout, Full |

`hex` is the color resolved in the element's context, quantized with FR-CORE-198. At `Full` level, colors also carry `explain` (the steps of `ColorResolver.Explain`) when `DescribeOptions.ExplainColors` asks for it. Insets, and lengths whose chapter names points, are points in JSON (`7.2pt`); positions and crops are fractions.

### 12.2 Shared parameter schemas

The primitives schema (`primitives.schema.json`) defines `$defs/length`, `$defs/angle`, `$defs/ratio`, `$defs/color` and `$defs/colorTransform` from the grammars of §6.13. The documents of the operations are self-contained: they hold definitions of the same grammars and refer to no other file (FR-CORE-321). The schema has the canonical spelling of the names; the parsers also take other case. Each operation states the allowed range and, for percent lengths, the reference dimension (for example slide width for `x` and `width`).

### 12.3 Error codes

| Code | Meaning | `expected` | `hint` |
|---|---|---|---|
| PSA0401 | Invalid length literal | length grammar | units list; "use an integer for EMU" |
| PSA0402 | Invalid angle literal | angle grammar | "degrees as a number, or '45deg'" |
| PSA0403 | Invalid ratio literal, or a fraction above 1 for a [0, 1] parameter | ratio grammar and range | "write '75%' for seventy-five percent" |
| PSA0404 | Invalid color literal | color grammar | nearest valid form |
| PSA0405 | Unknown color name | list of accepted name kinds | up to three nearest preset or scheme names by edit distance |
| PSA0406 | Theme color slot not available in this deck | slot names the deck defines | nearest defined slot |
| PSA0407 | Literal out of range for the parameter | the parameter's range | the clamped value |
| PSA0408 | Unit not allowed for the parameter (for example '%' without a reference dimension) | allowed units | an absolute alternative |
| PSA0409 | Invalid transform call (unknown name, missing or extra argument, argument of the wrong type) | transform signature | corrected call |
| PSA0410 | Literal too long or nested too deeply | 1,024 characters | none |

### 12.4 Lint support

No lint rules are owned here. Chapter 38's PSL3823 (contrast) uses `ColorMetrics.ContrastRatio` and its suggested fixes use `AdjustForContrast` (FR-CORE-216); PSL3829 (off-brand colors) uses `NearestSchemeColor` (FR-CORE-215). Requirements FR-CORE-320 to FR-CORE-329 in §4.15 cover this section.

## 13. Open questions

1. Namespaces for the primitives (`PowerSharp.Primitives.*` as proposed, or the most-used units in `PowerSharp`). Resolved by D-006: `PowerSharp.Primitives.*` as in §3.1 and [docs/api/namespaces.md](../api/namespaces.md). Decides: E01 API review (D-006).
2. Which color space PowerPoint uses for `tint`, `shade`, `inv`, `gray` and the red, green and blue transform families. Answered by measurement (§6.10): linear light, but gamma-encoded components for `gray`.
3. Tie rule for quantizing exact halves (Office palettes appear to show 7F for 127.5). Measured: PowerPoint 16.0 rounds most exact halves down (416 of 487), not all, so the last bits of its arithmetic seem to decide. Default: ties away from zero until the calibration shows otherwise. Decides: E04 calibration story.
4. Which preset token writers use for colors created through the API when both a 1st-edition and a full-name token exist. Default: the member the caller chose; documentation recommends full names. Decides: API review.
5. VML color strings with scheme-index suffixes (for example a trailing bracketed number) in legacy drawings. Default: plain `#rrggbb`. Decides: E15 by observing files saved by PowerPoint.
6. `PointF`, `SizeF` and `RectangleF` share names with `System.Drawing` types. Default: keep them (the namespaces differ). Decides: API review.
7. Whether `ToPromptText()` shows lengths in points or in the slide's display unit. Default: points. Decides: E38.
8. Whether `DeterministicMath` ports a permissively licensed reference implementation (with a notice) or derives its own polynomials. Default: derive from published methods. Decides: owner. Tracked as D-021.
9. A percent sign on `a:hue` and `a:hueOff` ([MS-OI29500] notes 2.1.1228(a) and 2.1.1230(a), section 5.4.1 D2): both elements hold an angle and no note says what percentage an angle maps to. Default: not a transform; the element is kept as an opaque child with PS0410. Alternative: read 100% as 360 degrees. Decides: owner, when Microsoft states the mapping. Tracked as D-157.
10. Colour writing, found by T04.08.01. SR-CORE-004 asks for `lastClr` from the table only on system colours created through the API, but ColorSpec cannot tell those from file colours that had no `lastClr`, so the writer fills every system colour without one unless told not to; the save layer must decide. SR-CORE-011 asks for the DrawingML namespace of the target conformance, while PptxXmlWriter writes Transitional names and the Strict mapping is another layer's.
11. Color writing modes, found by T04.08.03 and T04.08.04. SR-CORE-071's first-edition mode has no text saying how the save layer selects Ecma376First; the writer takes it from PptxXmlWriter.Conformance. When several first-edition preset tokens share an RGB the spec does not say which wins; the abbreviation of the same color is chosen, then the lowest member. Opaque child XML built through the API is written unvalidated, and the round-trip tests use a local canonical form until the S36.03 semantic XML diff exists.


