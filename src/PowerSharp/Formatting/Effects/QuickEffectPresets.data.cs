// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The named quick effects (FR-FMT-135): three shadows, three reflections and a glow in three sizes for each accent color. Each preset is an <see cref="EffectList"/> with that one effect. The values are
/// team-authored.
/// </summary>
/// <remarks>Maps to the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public static class QuickEffectPresets
{
    private static readonly (string Name, EffectList Effects)[] s_presets = Create();

    private static readonly FrozenDictionary<string, EffectList> s_lookup = s_presets.ToFrozenDictionary(static preset => preset.Name, static preset => preset.Effects, StringComparer.Ordinal);

    /// <summary>Gets the names, in a fixed order.</summary>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public static IReadOnlyList<string> Names { get; } = [.. s_presets.Select(static preset => preset.Name)];

    /// <summary>Gets the effects of a preset.</summary>
    /// <param name="name">A name of <see cref="Names"/>.</param>
    /// <param name="effects">The effects, or <see langword="null"/> when there is no such preset.</param>
    /// <returns><see langword="true"/> when there is such a preset.</returns>
    /// <remarks>Part of the mapping of the effects of DrawingML (<c>a:effectLst</c>, <c>a:effectDag</c>) (ECMA-376 Part 1).</remarks>
    public static bool TryGet(string name, [NotNullWhen(true)] out EffectList? effects)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_lookup.TryGetValue(name, out effects);
    }

    private static (string Name, EffectList Effects)[] Create()
    {
        var presets = new List<(string Name, EffectList Effects)>(24)
        {
            ("subtleShadow", Shadow(35, 4, 2, 90)),
            ("mediumShadow", Shadow(40, 8, 4, 45)),
            ("strongShadow", Shadow(50, 18, 9, 45)),
            ("tightReflection", Reflect(52, 35, 0)),
            ("halfReflection", Reflect(52, 55, 0)),
            ("fullReflection", Reflect(52, 90, 0)),
        };
        for (int accent = 1; accent <= 6; accent++)
        {
            SchemeColor slot = SchemeColor.Accent1 + (accent - 1);
            foreach ((string size, int radius) in new[] { ("Small", 5), ("Medium", 11), ("Large", 18) })
            {
                ColorSpec color = ColorSpec.FromScheme(slot).WithAlpha(Ratio.FromPercent(40));
                presets.Add((string.Create(System.Globalization.CultureInfo.InvariantCulture, $"accent{accent}{size}Glow"), new EffectList(Glow: new Glow(color, Length.FromPoints(radius)))));
            }
        }

        return [.. presets];
    }

    private static EffectList Shadow(int alpha, int blur, int distance, int direction)
    {
        ColorSpec color = ColorSpec.FromSrgb(0, 0, 0).WithAlpha(Ratio.FromPercent(alpha));
        return new EffectList(OuterShadow: OuterShadow.Default(color) with
        {
            BlurRadius = Length.FromPoints(blur),
            Distance = Length.FromPoints(distance),
            Direction = Angle.FromDegrees(direction),
            RotateWithShape = false,
        });
    }

    private static EffectList Reflect(int startOpacity, int length, int distance)
    {
        return new EffectList(Reflection: Reflection.Default with
        {
            BlurRadius = Length.FromPoints(0.5),
            StartOpacity = Ratio.FromPercent(startOpacity),
            EndOpacity = Ratio.FromPercent(0.3),
            EndPosition = Ratio.FromPercent(length),
            Distance = Length.FromPoints(distance),
            Direction = Angle.Quarter,
            ScaleY = Ratio.FromPercent(-100),
            Alignment = RectAlignment.BottomLeft,
            RotateWithShape = false,
        });
    }
}
