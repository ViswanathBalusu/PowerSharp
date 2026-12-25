// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Benchmarks.Values;

/// <summary>
/// T04.14.02: a scheme color with four transforms through a context that holds its slot colors (under 300 ns and no allocation,
/// NFR-CORE-003), and token lookups from UTF-8 and UTF-16 (no allocation, NFR-CORE-007). Each benchmark calls 1,000 times.
/// </summary>
internal static class ColorBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        ColorSpec spec = ColorSpec.FromScheme(SchemeColor.Accent1).WithTransforms(
        [
            ColorTransform.LuminanceModulation(new Ratio(75_000)),
            ColorTransform.LuminanceOffset(new Ratio(25_000)),
            ColorTransform.SaturationModulation(new Ratio(110_000)),
            ColorTransform.Alpha(new Ratio(80_000)),
        ]);
        var context = new SlotContext();
        yield return Micro.Of("core.color.resolve4.x1000", "core", () =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                _ = ColorResolver.Resolve(spec, context);
            }
        }, "NFR-CORE-003");

        byte[] utf8 = PresetColors.GetTokenUtf8(PresetColor.CornflowerBlue).ToArray();
        yield return Lookup("preset.utf16", () => _ = PresetColors.FromToken("cornflowerBlue".AsSpan()));
        yield return Lookup("preset.utf8", () => _ = PresetColors.FromToken(utf8));
        yield return Lookup("scheme.utf8", static () => _ = ColorTokens.GetSchemeTokenUtf8(SchemeColor.Accent6).Length);
        yield return Lookup("system.utf8", static () => _ = ColorTokens.GetSystemTokenUtf8(SystemColor.WindowText).Length);
        byte[] name = "lumMod"u8.ToArray();
        yield return Lookup("transform.utf8", () => _ = ColorTransform.TryGetKind(name, out _));
    }

    private static IBenchmark Lookup(string name, Action lookup)
    {
        return Micro.Of("core.lookup.color." + name + ".x1000", "core", () =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                lookup();
            }
        }, "NFR-CORE-007");
    }

    private sealed class SlotContext : IColorContext
    {
        private readonly ColorSpec _accent = ColorSpec.FromSrgb(0x44, 0x72, 0xC4);

        public SystemColorPolicy SystemColors { get; } = SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return _accent;
        }
    }
}
