// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>An effect of PowerPoint 97 in terms of the presets.</summary>
/// <param name="PresetId">The number of the entrance preset; 0 for an effect that newer versions do not have, which PowerPoint turns into a plain appearance.</param>
/// <param name="Subtype">The option of the preset.</param>
/// <param name="Duration">The duration in milliseconds.</param>
internal readonly record struct LegacyEffect(int PresetId, int Subtype = 0, int Duration = LegacyEffect.Fast)
{
    internal const int Fast = 500;
    internal const int Slow = 1000;
    internal const int VerySlow = 5000;
    internal const int Brief = 75;

    /// <summary>Gets a value indicating whether the effect only makes the shape visible.</summary>
    internal bool IsInstant => PresetId is 0 or 1 or LegacyEffectTable.RandomEffects;

    /// <summary>Gets the duration of each word or letter when the text comes in by them.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>The duration in milliseconds.</returns>
    internal int DurationOf(IterationUnit unit)
    {
        const int WordFast = 300;
        const int LetterSlow = 750;
        bool isWord = unit == IterationUnit.Word;
        return Duration switch
        {
            Brief => Brief,
            Fast => isWord ? WordFast : Brief,
            Slow => isWord ? LetterSlow : Fast,
            _ => isWord ? Slow : LetterSlow,
        };
    }
}

/// <summary>
/// The presets for the effects and directions of an <c>AnimationInfoAtom</c> (spec 22 section 6.7, T22.14.03). Each row is what PowerPoint makes of the atom when it converts a
/// file that has no newer timing; docs/research/ppt-legacy-animation.md has the evidence.
/// </summary>
internal static class LegacyEffectTable
{
    private const int Appear = 1;
    private const int FlyIn = 2;
    private const int Blinds = 3;
    private const int Box = 4;
    private const int Checkerboard = 5;
    private const int Circle = 6;
    private const int CrawlIn = 7;
    private const int Diamond = 8;
    private const int DissolveIn = 9;
    private const int FlashOnce = 11;
    private const int PeekIn = 12;
    private const int Plus = 13;
    private const int RandomBars = 14;
    private const int SpiralIn = 15;
    private const int Split = 16;
    private const int Stretch = 17;
    private const int Strips = 18;
    private const int Swivel = 19;
    private const int Wedge = 20;
    private const int Wheel = 21;
    private const int Wipe = 22;
    private const int Zoom = 23;
    /// <summary>The number of the random effects, which the catalog of presets does not have.</summary>
    internal const int RandomEffects = 24;

    private static readonly LegacyEffect[] s_fly =
    [
        new(FlyIn, 8), new(FlyIn, 1), new(FlyIn, 2), new(FlyIn, 4), new(FlyIn, 9), new(FlyIn, 3), new(FlyIn, 12), new(FlyIn, 6),
        new(PeekIn, 8), new(PeekIn, 4), new(PeekIn, 2), new(PeekIn, 1),
        new(CrawlIn, 8, LegacyEffect.VerySlow), new(CrawlIn, 1, LegacyEffect.VerySlow), new(CrawlIn, 2, LegacyEffect.VerySlow), new(CrawlIn, 4, LegacyEffect.VerySlow),
        new(Zoom, 16), new(Zoom, 272), new(Zoom, 32), new(Zoom, 288), new(Zoom, 528), new(Zoom, 36),
        new(Stretch, 10), new(Stretch, 8), new(Stretch, 1), new(Stretch, 2), new(Stretch, 4),
        new(Swivel, 10, LegacyEffect.VerySlow),
        new(SpiralIn, 0, LegacyEffect.Slow),
    ];

    /// <summary>Finds the preset of an effect.</summary>
    /// <param name="effect">The <c>animEffect</c>.</param>
    /// <param name="direction">The <c>animEffectDirection</c>.</param>
    /// <param name="result">The preset; a plain appearance for an effect or a direction that [MS-PPT] does not define.</param>
    /// <returns>Whether [MS-PPT] defines the effect with the direction.</returns>
    internal static bool TryGet(byte effect, byte direction, out LegacyEffect result)
    {
        LegacyEffect? found = effect switch
        {
            0x00 when direction == 0 => new(Appear),
            0x00 when direction <= 2 => new(0),
            0x01 => new(RandomEffects),
            0x02 when direction <= 1 => new(Blinds, direction == 0 ? 5 : 10),
            0x03 when direction <= 1 => new(Checkerboard, direction == 0 ? 10 : 5),
            0x04 or 0x07 when direction <= 7 => new(0),
            0x05 => new(DissolveIn),
            0x06 => new(0),
            0x08 when direction <= 1 => new(RandomBars, direction == 0 ? 10 : 5),
            0x09 => direction switch { 4 => new(Strips, 9), 5 => new(Strips, 3), 6 => new(Strips, 12), 7 => new(Strips, 6), _ => null },
            0x0A => direction switch { 0 => new(Wipe, 2), 1 => new(Wipe, 4), 2 => new(Wipe, 8), 3 => new(Wipe, 1), _ => null },
            0x0B when direction <= 1 => new(Box, direction == 0 ? 32 : 16),
            0x0C when direction < s_fly.Length => s_fly[direction],
            0x0D => direction switch { 0 => new(Split, 42), 1 => new(Split, 26), 2 => new(Split, 37), 3 => new(Split, 21), _ => null },
            0x0E => direction switch { 0 => new(FlashOnce, 0, LegacyEffect.Brief), 1 => new(FlashOnce), 2 => new(FlashOnce, 0, LegacyEffect.Slow), _ => null },
            0x11 => new(Diamond, 32),
            0x12 => new(Plus, 32),
            0x13 => new(Wedge),
            0x1A when direction is 1 or 2 or 3 or 4 or 8 => new(Wheel, direction),
            0x1B => new(Circle, 32),
            _ => null,
        };
        result = found ?? new(Appear);
        return found is not null;
    }

    /// <summary>Finds the legacy effect of an entrance: the inverse of <see cref="TryGet"/> (FR-PPT-327).</summary>
    /// <param name="presetId">The number of the preset.</param>
    /// <param name="subtype">Its subtype.</param>
    /// <param name="duration">The duration in milliseconds, which chooses between effects that differ in their speed only.</param>
    /// <param name="effect">The effect.</param>
    /// <param name="direction">Its direction.</param>
    /// <returns><see langword="false"/> when PowerPoint 97 has no such entrance.</returns>
    internal static bool TryFind(int presetId, int subtype, int? duration, out byte effect, out byte direction)
    {
        const byte LastEffect = 0x1B;
        (effect, direction) = (0, 0);
        int best = int.MaxValue;
        for (byte e = 0; e <= LastEffect; e++)
        {
            for (byte d = 0; d < s_fly.Length; d++)
            {
                // The number 0 stands for effects that newer versions no longer have.
                if (TryGet(e, d, out LegacyEffect row) && row.PresetId != 0 && row.PresetId == presetId && (row.Subtype == subtype || row.IsInstant))
                {
                    int distance = duration is { } wanted && !row.IsInstant ? Math.Abs(row.Duration - wanted) : 0;
                    if (distance < best)
                    {
                        (effect, direction, best) = (e, d, distance);
                    }
                }
            }
        }

        return best != int.MaxValue;
    }
}
