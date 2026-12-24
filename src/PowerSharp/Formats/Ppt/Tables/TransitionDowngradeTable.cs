// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>What a transition is in <c>SlideShowSlideInfoAtom</c>.</summary>
/// <param name="EffectType">The value of <c>effectType</c>.</param>
/// <param name="Direction">The value of <c>effectDirection</c>.</param>
/// <param name="IsExact">Whether the format has the transition itself; the others become the nearest one, which is reported as PS2247.</param>
/// <param name="Evidence">Why the row is as it is.</param>
internal readonly record struct LegacyTransition(byte EffectType, byte Direction, bool IsExact, string Evidence);

/// <summary>
/// Finds the legacy effect for a transition of the model: the inverse of <see cref="TransitionMap"/> for the transitions of PowerPoint 2003, and the nearest effect for later ones
/// (FR-PPT-361, spec 22 section 5.7).
/// </summary>
/// <remarks>
/// PowerPoint 16 writes a smooth fade for every later transition (FR-PPT-206, measured). The rows here are the choice of this library: they keep the motion that the audience sees, and its
/// direction, where the format has an effect with the same motion, and are the fade of PowerPoint everywhere else.
/// </remarks>
internal static class TransitionDowngradeTable
{
    private const string Exact = "spec 22 table 5.7, read back by TransitionMap";
    private const string AsPowerPoint = "PowerPoint 16 writes a smooth fade (measured, FR-PPT-206)";
    private const byte NoEffect = 0;
    private const byte NoCut = 2;
    private const byte Cover = 4;
    private const byte Dissolve = 5;
    private const byte Uncover = 7;
    private const byte Strips = 9;
    private const byte Wipe = 10;
    private const byte Zoom = 11;
    private const byte Split = 13;
    private const byte Push = 20;
    private const byte Newsflash = 22;
    private const byte SmoothFade = 23;
    private const byte Wheel = 26;
    private const byte Circle = 27;

    /// <summary>Finds the effect.</summary>
    /// <param name="kind">The transition.</param>
    /// <param name="options">Its options.</param>
    /// <returns>The effect; a smooth fade for a transition that nothing resembles.</returns>
    internal static LegacyTransition Find(TransitionKind kind, TransitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return kind switch
        {
            TransitionKind.None => Row(NoEffect, NoCut),
            TransitionKind.Cut => Row(NoEffect, options is ThroughBlackOptions { ThroughBlack: true } ? 1 : 0),
            TransitionKind.Random => Row(1, 0),

            // The number of the blinds is the other way round than that of every other pair of orientations.
            TransitionKind.Blinds => Row(2, 1 - Orientation(options)),
            TransitionKind.Checker => Row(3, Orientation(options)),
            TransitionKind.Cover => Row(Cover, Direction(options)),
            TransitionKind.Dissolve => Row(Dissolve, 0),
            TransitionKind.Fade => Row(options is ThroughBlackOptions { ThroughBlack: true } ? 6 : SmoothFade, 0),
            TransitionKind.Pull => Row(Uncover, Direction(options)),
            TransitionKind.RandomBar => Row(8, Orientation(options)),
            TransitionKind.Strips => Row(Strips, options is CornerDirectionOptions corner ? 4 + (int)corner.Direction : 4),
            TransitionKind.Wipe => Row(Wipe, Direction(options)),
            TransitionKind.Zoom => Row(Zoom, IsIn(options) ? 1 : 0),
            TransitionKind.Split => Row(Split, options is SplitOptions split ? (2 * (int)split.Orientation) + (split.Direction == InOutDirection.In ? 1 : 0) : 0),
            TransitionKind.Diamond => Row(17, 0),
            TransitionKind.Plus => Row(18, 0),
            TransitionKind.Wedge => Row(19, 0),
            TransitionKind.Push => Row(Push, Direction(options)),
            TransitionKind.Comb => Row(21, Orientation(options)),
            TransitionKind.Newsflash => Row(Newsflash, 0),
            TransitionKind.Wheel => FindWheel(options),
            TransitionKind.Circle => Row(Circle, 0),
            _ => FindNearest(kind, options),
        };
    }

    private static LegacyTransition FindNearest(TransitionKind kind, TransitionOptions options)
    {
        return kind switch
        {
            TransitionKind.WheelReverse => Near(Wheel, FindWheel(options).Direction, "the same wheel, which turns the other way"),
            TransitionKind.Vortex => Near(Wheel, 4, "spec 22 section 5.7 names the wheel: both turn around the middle"),
            TransitionKind.Ripple => Near(Circle, 0, "a circle that grows from the middle"),
            TransitionKind.Honeycomb or TransitionKind.Fracture or TransitionKind.Glitter or TransitionKind.Shred => Near(Dissolve, 0, "the slide falls apart into small pieces"),
            TransitionKind.Prestige or TransitionKind.Crush or TransitionKind.Origami or TransitionKind.Airplane => Near(SmoothFade, 0, AsPowerPoint),
            TransitionKind.Pan or TransitionKind.Cube or TransitionKind.Box or TransitionKind.Rotate or TransitionKind.Orbit =>
                Near(Push, Direction(options), "both slides move together in the direction of the option"),
            TransitionKind.Ferris or TransitionKind.Gallery or TransitionKind.Conveyor or TransitionKind.Switch or TransitionKind.Flip =>
                Near(Push, options is LeftRightOptions { Direction: LeftRightDirection.Right } ? 2 : 0, "both slides move together to the side of the option"),
            TransitionKind.Doors => Near(Split, (2 * Orientation(options)) + 0, "two halves open from the middle"),
            TransitionKind.Window => Near(Split, (2 * Orientation(options)) + 0, "two halves turn away from the middle"),
            TransitionKind.Curtains => Near(Split, 2, "two halves open to the sides"),
            TransitionKind.Warp => Near(Zoom, IsIn(options) ? 1 : 0, "a zoom in the direction of the option"),
            TransitionKind.Flythrough => Near(Zoom, options is FlyThroughOptions { Direction: InOutDirection.In } ? 1 : 0, "a zoom in the direction of the option"),
            TransitionKind.PageCurlDouble or TransitionKind.PageCurlSingle or TransitionKind.PeelOff => Near(Uncover, IsInverted(options) ? 2 : 0, "the old slide goes to the side and shows the new one"),
            TransitionKind.Wind or TransitionKind.Drape => Near(Wipe, IsInverted(options) ? 2 : 0, "the new slide shows from one side to the other"),
            TransitionKind.FallOver => Near(Uncover, 3, "the old slide falls down and shows the new one"),
            _ => Near(SmoothFade, 0, AsPowerPoint),
        };
    }

    private static LegacyTransition FindWheel(TransitionOptions options)
    {
        int spokes = options is WheelOptions wheel ? wheel.Spokes : 4;
        return spokes is 1 or 2 or 3 or 4 or 8 ? Row(Wheel, spokes) : Near(Wheel, spokes > 5 ? 8 : 4, "the format has wheels with 1, 2, 3, 4 and 8 spokes");
    }

    private static LegacyTransition Row(int effect, int direction)
    {
        return new LegacyTransition((byte)effect, (byte)direction, true, Exact);
    }

    private static LegacyTransition Near(int effect, int direction, string evidence)
    {
        return new LegacyTransition((byte)effect, (byte)direction, false, evidence);
    }

    private static int Orientation(TransitionOptions options)
    {
        return options is OrientationOptions orientation ? (int)orientation.Orientation : 0;
    }

    private static int Direction(TransitionOptions options)
    {
        return options switch
        {
            SideDirectionOptions side => (int)side.Direction,
            EightDirectionOptions eight => (int)eight.Direction,
            _ => 0,
        };
    }

    private static bool IsIn(TransitionOptions options)
    {
        return options is InOutOptions { Direction: InOutDirection.In };
    }

    private static bool IsInverted(TransitionOptions options)
    {
        return options is PresetTransitionOptions { InvertX: true };
    }
}
