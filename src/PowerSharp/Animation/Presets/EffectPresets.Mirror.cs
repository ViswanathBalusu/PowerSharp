// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

// What the subtypes and the presets become when a slide is mirrored (mirror-table.xml, FR-ANI-237).
public static partial class EffectPresets
{
    private static readonly (EffectSubtype First, EffectSubtype Second)[][] s_mirroredSubtypes = [CreateHorizontalSubtypes(), CreateVerticalSubtypes()];

    private static readonly (EffectClass Class, int First, int Second)[][] s_mirroredPresets = [CreateHorizontalPresets(), CreateVerticalPresets()];

    /// <summary>Gets the subtype of a preset that shows the same on a mirrored slide.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="subtype">One of its subtypes.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The other subtype, or <see langword="null"/> when <paramref name="subtype"/> has no direction on the axis.</returns>
    internal static EffectSubtypeInfo? MirrorOf(EffectPreset preset, EffectSubtypeInfo subtype, MirrorAxis axis)
    {
        foreach ((EffectSubtype first, EffectSubtype second) in s_mirroredSubtypes[(int)axis])
        {
            if (first == subtype.Name || second == subtype.Name)
            {
                EffectSubtype other = first == subtype.Name ? second : first;
                foreach (EffectSubtypeInfo candidate in preset.Subtypes)
                {
                    if (candidate.Name == other)
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Gets the preset whose effect is the mirror image of another one.</summary>
    /// <param name="effectClass">The class of the preset.</param>
    /// <param name="presetId">The number of the preset.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The number of the other preset, or <paramref name="presetId"/> when no preset is the mirror image.</returns>
    internal static int MirrorOf(EffectClass effectClass, int presetId, MirrorAxis axis)
    {
        foreach ((EffectClass known, int first, int second) in s_mirroredPresets[(int)axis])
        {
            if (known == effectClass && (first == presetId || second == presetId))
            {
                return first == presetId ? second : first;
            }
        }

        return presetId;
    }
}
