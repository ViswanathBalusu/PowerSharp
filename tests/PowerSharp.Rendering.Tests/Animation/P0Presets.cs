// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>The presets of FR-ANI-177, written down from the requirement.</summary>
internal static class P0Presets
{
    private static readonly int[] s_none = [0];

    // Top, right, bottom and left, then the corners.
    private static readonly int[] s_sides = [1, 2, 4, 8];
    private static readonly int[] s_all = [1, 2, 4, 8, 3, 6, 9, 12];

    /// <summary>Gets every preset with each of its subtypes, by the group that the requirement puts it in.</summary>
    public static IReadOnlyList<(string Group, string Name, EffectPresetKey Key)> All { get; } =
    [
        .. Of(EffectClass.Entrance, "Appear", 1, s_none),
        .. Of(EffectClass.Entrance, "Fade", 10, s_none),
        .. Of(EffectClass.Entrance, "Fly In", 2, s_all),
        .. Of(EffectClass.Entrance, "Wipe", 22, s_sides),
        .. Of(EffectClass.Entrance, "Zoom", 23, 16, 32),
        .. Of(EffectClass.Entrance, "Split", 16, 21, 26, 37, 42),
        .. Of(EffectClass.Entrance, "Float In up", 42, s_none),
        .. Of(EffectClass.Entrance, "Float In down", 47, s_none),
        .. Of(EffectClass.Entrance, "Wheel", 21, 1, 2, 3, 4, 8),
        .. Of(EffectClass.Entrance, "Random Bars", 14, 5, 10),
        .. Of(EffectClass.Exit, "Disappear", 1, s_none),
        .. Of(EffectClass.Exit, "Fade", 10, s_none),
        .. Of(EffectClass.Exit, "Fly Out", 2, s_all),
        .. Of(EffectClass.Exit, "Wipe", 22, s_sides),
        .. Of(EffectClass.Exit, "Zoom", 23, 16, 32),
        .. Of(EffectClass.Emphasis, "Spin", 8, s_none),
        .. Of(EffectClass.Emphasis, "Grow/Shrink", 6, s_none),
        .. Of(EffectClass.Emphasis, "Transparency", 9, s_none),
        .. Of(EffectClass.Emphasis, "Pulse", 26, s_none),
        .. Of(EffectClass.Emphasis, "Teeter", 32, s_none),
        .. Of(EffectClass.Emphasis, "Color Pulse", 27, s_none),
        .. Of(EffectClass.Emphasis, "Change Fill Color", 1, 2),
        .. Of(EffectClass.MotionPath, "Line down", 42, s_none),
        .. Of(EffectClass.MotionPath, "Line left", 35, s_none),
        .. Of(EffectClass.MotionPath, "Line right", 63, s_none),
        .. Of(EffectClass.MotionPath, "Line up", 64, s_none),
        .. Of(EffectClass.MotionPath, "Arc down", 37, s_none),
        .. Of(EffectClass.MotionPath, "Arc left", 51, s_none),
        .. Of(EffectClass.MotionPath, "Arc right", 58, s_none),
        .. Of(EffectClass.MotionPath, "Arc up", 44, s_none),
        .. Of(EffectClass.MotionPath, "Circle", 1, s_none),
        .. Of(EffectClass.MotionPath, "Turn down", 50, s_none),
        .. Of(EffectClass.MotionPath, "Turn right", 36, s_none),
        .. Of(EffectClass.MotionPath, "Turn up", 43, s_none),
        .. Of(EffectClass.MotionPath, "Turn up right", 57, s_none),
        .. Of(EffectClass.MotionPath, "Custom", 0, s_none),
    ];

    private static IEnumerable<(string, string, EffectPresetKey)> Of(EffectClass effectClass, string name, int id, params int[] subtypes)
    {
        return subtypes.Select(subtype => (effectClass.ToString(), subtype == 0 ? name : name + " " + EffectPresets.Find(effectClass, id)!.FindSubtype(subtype)!.Name, new EffectPresetKey(effectClass, id, subtype)));
    }
}
