// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Benchmarks.Values;

/// <summary>
/// T04.14.01: parsing (under 20 ns and no allocation, NFR-CORE-001) and formatting (no allocation, NFR-CORE-002) of the OOXML values, and the
/// lookup of a preset color token from UTF-8 (under 30 ns, NFR-CORE-009). Each benchmark calls 1,000 times, so the budget of one call is the
/// median divided by 1,000 and the allocation of the benchmark has to be 0. The nightly job <c>harness benchmarks</c> runs them with those of the colors and of the
/// deterministic math, and fails when one gets more than 10% slower (TR-CORE-015).
/// </summary>
internal static class ValueCodecBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        const OoxmlValueSyntax Transitional = OoxmlValueSyntax.Transitional;
        yield return Parse("parse.integer", static () => OoxmlValues.ParseInteger("-1234567", long.MinValue, long.MaxValue, ParseStrictness.Lenient).Value);
        yield return Parse("parse.coordinate", static () => OoxmlValues.ParseCoordinate("12700000", CoordinateType.Coordinate, ParseStrictness.Lenient).Value.Emu);
        yield return Parse("parse.angle", static () => OoxmlValues.ParseAngle("5400000", AngleType.Angle).Value);
        yield return Parse("parse.percentage.transitional", static () => OoxmlValues.ParsePercentage("50000", PercentageType.Percentage, Transitional).Value);
        yield return Parse("parse.percentage.strict", static () => OoxmlValues.ParsePercentage("50%", PercentageType.Percentage, OoxmlValueSyntax.Strict).Value);
        yield return Parse("parse.double", static () => OoxmlValues.ParseDouble("3.141592653589793").Value);

        byte[] token = "cornflowerBlue"u8.ToArray();
        yield return Micro.Of("core.lookup.preset.utf8.x1000", "core", () =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                _ = PresetColors.FromToken(token);
            }
        }, "NFR-CORE-009");

        yield return Format("format.integer", static buffer => _ = 1234567.TryFormat(buffer, out _, default, System.Globalization.CultureInfo.InvariantCulture));
        yield return Format("format.coordinate", static buffer => _ = OoxmlValues.TryFormatCoordinate(new Length(12_700_000), CoordinateType.Coordinate, buffer, out _, out _));
        yield return Format("format.angle", static buffer => _ = OoxmlValues.TryFormatAngle(new Angle(5_400_000), AngleType.Angle, buffer, out _, out _));
        yield return Format("format.percentage.transitional", static buffer => _ = OoxmlValues.TryFormatPercentage(new Ratio(50_000), PercentageType.Percentage, Transitional, buffer, out _, out _));
        yield return Format("format.percentage.strict", static buffer => _ = OoxmlValues.TryFormatPercentage(new Ratio(50_000), PercentageType.Percentage, OoxmlValueSyntax.Strict, buffer, out _, out _));
        yield return Format("format.length", static buffer => _ = new Length(12_700_000).TryFormat(buffer, out _, default, System.Globalization.CultureInfo.InvariantCulture));
    }

    private static IBenchmark Parse<T>(string name, Func<T> parse)
    {
        return Micro.Of("core." + name + ".x1000", "core", () =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                _ = parse();
            }
        }, "NFR-CORE-001");
    }

    private static IBenchmark Format(string name, FormatAction format)
    {
        return Micro.Of("core." + name + ".x1000", "core", () =>
        {
            Span<byte> buffer = stackalloc byte[64];
            for (int i = 0; i < Micro.Batch; i++)
            {
                format(buffer);
            }
        }, "NFR-CORE-002");
    }

    private delegate void FormatAction(Span<byte> buffer);
}
