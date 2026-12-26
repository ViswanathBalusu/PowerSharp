// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>A row of table 5.10: an identifier of a producer and the preset it stands for.</summary>
/// <param name="Name">The <c>presentation:preset-id</c>.</param>
/// <param name="Class">The class of the preset.</param>
/// <param name="PresetId">The number of the preset in its class.</param>
internal readonly record struct AnimationPresetRow(string Name, EffectClass Class, int PresetId);

/// <summary>
/// The animation presets of spec 23 table 5.10 (FR-ODP-293, SR-040). ODF names no presets; the identifiers are those that LibreOffice writes. How each row was
/// observed is in docs/research/odf-animation-presets.md.
/// </summary>
internal static class AnimationPresetTable
{
    private const int Checkerboard = 5;
    private const int Stretch = 17;
    private const int Strips = 18;
    private const int Wheel = 21;

    private static readonly AnimationPresetRow[] s_rows =
    [
        // Entrance.
        new("ooo-entrance-appear", EffectClass.Entrance, 1),
        new("ooo-entrance-fly-in", EffectClass.Entrance, 2),
        new("ooo-entrance-venetian-blinds", EffectClass.Entrance, 3),
        new("ooo-entrance-box", EffectClass.Entrance, 4),
        new("ooo-entrance-checkerboard", EffectClass.Entrance, 5),
        new("ooo-entrance-circle", EffectClass.Entrance, 6),
        new("ooo-entrance-fly-in-slow", EffectClass.Entrance, 7),
        new("ooo-entrance-diamond", EffectClass.Entrance, 8),
        new("ooo-entrance-dissolve-in", EffectClass.Entrance, 9),
        new("ooo-entrance-fade-in", EffectClass.Entrance, 10),
        new("ooo-entrance-flash-once", EffectClass.Entrance, 11),
        new("ooo-entrance-peek-in", EffectClass.Entrance, 12),
        new("ooo-entrance-plus", EffectClass.Entrance, 13),
        new("ooo-entrance-random-bars", EffectClass.Entrance, 14),
        new("ooo-entrance-spiral-in", EffectClass.Entrance, 15),
        new("ooo-entrance-split", EffectClass.Entrance, 16),
        new("ooo-entrance-stretchy", EffectClass.Entrance, 17),
        new("ooo-entrance-diagonal-squares", EffectClass.Entrance, 18),
        new("ooo-entrance-swivel", EffectClass.Entrance, 19),
        new("ooo-entrance-wedge", EffectClass.Entrance, 20),
        new("ooo-entrance-wheel", EffectClass.Entrance, 21),
        new("ooo-entrance-wipe", EffectClass.Entrance, 22),
        new("ooo-entrance-zoom", EffectClass.Entrance, 23),
        new("ooo-entrance-random", EffectClass.Entrance, 24),
        new("ooo-entrance-boomerang", EffectClass.Entrance, 25),
        new("ooo-entrance-bounce", EffectClass.Entrance, 26),
        new("ooo-entrance-colored-lettering", EffectClass.Entrance, 27),
        new("ooo-entrance-movie-credits", EffectClass.Entrance, 28),
        new("ooo-entrance-ease-in", EffectClass.Entrance, 29),
        new("ooo-entrance-float", EffectClass.Entrance, 30),
        new("ooo-entrance-turn-and-grow", EffectClass.Entrance, 31),
        new("ooo-entrance-breaks", EffectClass.Entrance, 34),
        new("ooo-entrance-pinwheel", EffectClass.Entrance, 35),
        new("ooo-entrance-rise-up", EffectClass.Entrance, 37),
        new("ooo-entrance-falling-in", EffectClass.Entrance, 38),
        new("ooo-entrance-thread", EffectClass.Entrance, 39),
        new("ooo-entrance-unfold", EffectClass.Entrance, 40),
        new("ooo-entrance-whip", EffectClass.Entrance, 41),
        new("ooo-entrance-ascend", EffectClass.Entrance, 42),
        new("ooo-entrance-center-revolve", EffectClass.Entrance, 43),
        new("ooo-entrance-fade-in-and-swivel", EffectClass.Entrance, 45),
        new("ooo-entrance-descend", EffectClass.Entrance, 47),
        new("ooo-entrance-sling", EffectClass.Entrance, 48),
        new("ooo-entrance-spin-in", EffectClass.Entrance, 49),
        new("ooo-entrance-compress", EffectClass.Entrance, 50),
        new("ooo-entrance-magnify", EffectClass.Entrance, 51),
        new("ooo-entrance-curve-up", EffectClass.Entrance, 52),
        new("ooo-entrance-fade-in-and-zoom", EffectClass.Entrance, 53),
        new("ooo-entrance-glide", EffectClass.Entrance, 54),
        new("ooo-entrance-expand", EffectClass.Entrance, 55),
        new("ooo-entrance-flip", EffectClass.Entrance, 56),
        new("ooo-entrance-fold", EffectClass.Entrance, 58),
        // Emphasis.
        new("ooo-emphasis-fill-color", EffectClass.Emphasis, 1),
        new("ooo-emphasis-font", EffectClass.Emphasis, 2),
        new("ooo-emphasis-font-color", EffectClass.Emphasis, 3),
        new("ooo-emphasis-font-size", EffectClass.Emphasis, 4),
        new("ooo-emphasis-font-style", EffectClass.Emphasis, 5),
        new("ooo-emphasis-grow-and-shrink", EffectClass.Emphasis, 6),
        new("ooo-emphasis-line-color", EffectClass.Emphasis, 7),
        new("ooo-emphasis-spin", EffectClass.Emphasis, 8),
        new("ooo-emphasis-transparency", EffectClass.Emphasis, 9),
        new("ooo-emphasis-bold-flash", EffectClass.Emphasis, 10),
        new("ooo-emphasis-blast", EffectClass.Emphasis, 14),
        new("ooo-emphasis-bold-reveal", EffectClass.Emphasis, 15),
        new("ooo-emphasis-color-over-by-word", EffectClass.Emphasis, 16),
        new("ooo-emphasis-reveal-underline", EffectClass.Emphasis, 18),
        new("ooo-emphasis-color-blend", EffectClass.Emphasis, 19),
        new("ooo-emphasis-color-over-by-letter", EffectClass.Emphasis, 20),
        new("ooo-emphasis-complementary-color", EffectClass.Emphasis, 21),
        new("ooo-emphasis-complementary-color-2", EffectClass.Emphasis, 22),
        new("ooo-emphasis-contrasting-color", EffectClass.Emphasis, 23),
        new("ooo-emphasis-darken", EffectClass.Emphasis, 24),
        new("ooo-emphasis-desaturate", EffectClass.Emphasis, 25),
        new("ooo-emphasis-flash-bulb", EffectClass.Emphasis, 26),
        new("ooo-emphasis-flicker", EffectClass.Emphasis, 27),
        new("ooo-emphasis-grow-with-color", EffectClass.Emphasis, 28),
        new("ooo-emphasis-lighten", EffectClass.Emphasis, 30),
        new("ooo-emphasis-style-emphasis", EffectClass.Emphasis, 31),
        new("ooo-emphasis-teeter", EffectClass.Emphasis, 32),
        new("ooo-emphasis-vertical-highlight", EffectClass.Emphasis, 33),
        new("ooo-emphasis-wave", EffectClass.Emphasis, 34),
        new("ooo-emphasis-shimmer", EffectClass.Emphasis, 36),
        // Exit.
        new("ooo-exit-disappear", EffectClass.Exit, 1),
        new("ooo-exit-fly-out", EffectClass.Exit, 2),
        new("ooo-exit-venetian-blinds", EffectClass.Exit, 3),
        new("ooo-exit-box", EffectClass.Exit, 4),
        new("ooo-exit-checkerboard", EffectClass.Exit, 5),
        new("ooo-exit-circle", EffectClass.Exit, 6),
        new("ooo-exit-crawl-out", EffectClass.Exit, 7),
        new("ooo-exit-diamond", EffectClass.Exit, 8),
        new("ooo-exit-dissolve", EffectClass.Exit, 9),
        new("ooo-exit-fade-out", EffectClass.Exit, 10),
        new("ooo-exit-flash-once", EffectClass.Exit, 11),
        new("ooo-exit-peek-out", EffectClass.Exit, 12),
        new("ooo-exit-plus", EffectClass.Exit, 13),
        new("ooo-exit-random-bars", EffectClass.Exit, 14),
        new("ooo-exit-spiral-out", EffectClass.Exit, 15),
        new("ooo-exit-split", EffectClass.Exit, 16),
        new("ooo-exit-collapse", EffectClass.Exit, 17),
        new("ooo-exit-diagonal-squares", EffectClass.Exit, 18),
        new("ooo-exit-swivel", EffectClass.Exit, 19),
        new("ooo-exit-wedge", EffectClass.Exit, 20),
        new("ooo-exit-wheel", EffectClass.Exit, 21),
        new("ooo-exit-wipe", EffectClass.Exit, 22),
        new("ooo-exit-zoom", EffectClass.Exit, 23),
        new("ooo-exit-random", EffectClass.Exit, 24),
        new("ooo-exit-boomerang", EffectClass.Exit, 25),
        new("ooo-exit-bounce", EffectClass.Exit, 26),
        new("ooo-exit-colored-lettering", EffectClass.Exit, 27),
        new("ooo-exit-movie-credits", EffectClass.Exit, 28),
        new("ooo-exit-ease-out", EffectClass.Exit, 29),
        new("ooo-exit-float", EffectClass.Exit, 30),
        new("ooo-exit-turn-and-grow", EffectClass.Exit, 31),
        new("ooo-exit-breaks", EffectClass.Exit, 34),
        new("ooo-exit-pinwheel", EffectClass.Exit, 35),
        new("ooo-exit-sink-down", EffectClass.Exit, 37),
        new("ooo-exit-swish", EffectClass.Exit, 38),
        new("ooo-exit-thread", EffectClass.Exit, 39),
        new("ooo-exit-unfold", EffectClass.Exit, 40),
        new("ooo-exit-whip", EffectClass.Exit, 41),
        new("ooo-exit-descend", EffectClass.Exit, 42),
        new("ooo-exit-center-revolve", EffectClass.Exit, 43),
        new("ooo-exit-fade-out-and-swivel", EffectClass.Exit, 45),
        new("ooo-exit-ascend", EffectClass.Exit, 47),
        new("ooo-exit-sling", EffectClass.Exit, 48),
        new("ooo-exit-spin-out", EffectClass.Exit, 49),
        new("ooo-exit-stretchy", EffectClass.Exit, 50),
        new("ooo-exit-magnify", EffectClass.Exit, 51),
        new("ooo-exit-curve-down", EffectClass.Exit, 52),
        new("ooo-exit-fade-out-and-zoom", EffectClass.Exit, 53),
        new("ooo-exit-glide", EffectClass.Exit, 54),
        new("ooo-exit-contract", EffectClass.Exit, 55),
        new("ooo-exit-flip", EffectClass.Exit, 56),
        new("ooo-exit-fold", EffectClass.Exit, 58),
        // Motion paths.
        new("ooo-motionpath-circle", EffectClass.MotionPath, 1),
        new("ooo-motionpath-right-triangle", EffectClass.MotionPath, 2),
        new("ooo-motionpath-diamond", EffectClass.MotionPath, 3),
        new("ooo-motionpath-hexagon", EffectClass.MotionPath, 4),
        new("ooo-motionpath-5-point-star", EffectClass.MotionPath, 5),
        new("ooo-motionpath-crescent-moon", EffectClass.MotionPath, 6),
        new("ooo-motionpath-square", EffectClass.MotionPath, 7),
        new("ooo-motionpath-trapezoid", EffectClass.MotionPath, 8),
        new("ooo-motionpath-heart", EffectClass.MotionPath, 9),
        new("ooo-motionpath-octagon", EffectClass.MotionPath, 10),
        new("ooo-motionpath-6-point-star", EffectClass.MotionPath, 11),
        new("ooo-motionpath-oval", EffectClass.MotionPath, 12),
        new("ooo-motionpath-equal-triangle", EffectClass.MotionPath, 13),
        new("ooo-motionpath-parallelogram", EffectClass.MotionPath, 14),
        new("ooo-motionpath-pentagon", EffectClass.MotionPath, 15),
        new("ooo-motionpath-4-point-star", EffectClass.MotionPath, 16),
        new("ooo-motionpath-8-point-star", EffectClass.MotionPath, 17),
        new("ooo-motionpath-teardrop", EffectClass.MotionPath, 18),
        new("ooo-motionpath-pointy-star", EffectClass.MotionPath, 19),
        new("ooo-motionpath-curved-square", EffectClass.MotionPath, 20),
        new("ooo-motionpath-curved-x", EffectClass.MotionPath, 21),
        new("ooo-motionpath-vertical-figure-8", EffectClass.MotionPath, 22),
        new("ooo-motionpath-curvy-star", EffectClass.MotionPath, 23),
        new("ooo-motionpath-loop-de-loop", EffectClass.MotionPath, 24),
        new("ooo-motionpath-buzz-saw", EffectClass.MotionPath, 25),
        new("ooo-motionpath-horizontal-figure-8", EffectClass.MotionPath, 26),
        new("ooo-motionpath-peanut", EffectClass.MotionPath, 27),
        new("ooo-motionpath-figure-8-four", EffectClass.MotionPath, 28),
        new("ooo-motionpath-neutron", EffectClass.MotionPath, 29),
        new("ooo-motionpath-swoosh", EffectClass.MotionPath, 30),
        new("ooo-motionpath-bean", EffectClass.MotionPath, 31),
        new("ooo-motionpath-clover", EffectClass.MotionPath, 32),
        new("ooo-motionpath-inverted-triangle", EffectClass.MotionPath, 33),
        new("ooo-motionpath-inverted-square", EffectClass.MotionPath, 34),
        new("ooo-motionpath-left", EffectClass.MotionPath, 35),
        new("ooo-motionpath-turn-down-right", EffectClass.MotionPath, 36),
        new("ooo-motionpath-arc-down", EffectClass.MotionPath, 37),
        new("ooo-motionpath-zigzag", EffectClass.MotionPath, 38),
        new("ooo-motionpath-s-curve-2", EffectClass.MotionPath, 39),
        new("ooo-motionpath-sine-wave", EffectClass.MotionPath, 40),
        new("ooo-motionpath-bounce-left", EffectClass.MotionPath, 41),
        new("ooo-motionpath-down", EffectClass.MotionPath, 42),
        new("ooo-motionpath-turn-up", EffectClass.MotionPath, 43),
        new("ooo-motionpath-arc-up", EffectClass.MotionPath, 44),
        new("ooo-motionpath-heartbeat", EffectClass.MotionPath, 45),
        new("ooo-motionpath-spiral-right", EffectClass.MotionPath, 46),
        new("ooo-motionpath-wave", EffectClass.MotionPath, 47),
        new("ooo-motionpath-curvy-left", EffectClass.MotionPath, 48),
        new("ooo-motionpath-diagonal-down-right", EffectClass.MotionPath, 49),
        new("ooo-motionpath-turn-down", EffectClass.MotionPath, 50),
        new("ooo-motionpath-arc-left", EffectClass.MotionPath, 51),
        new("ooo-motionpath-funnel", EffectClass.MotionPath, 52),
        new("ooo-motionpath-spring", EffectClass.MotionPath, 53),
        new("ooo-motionpath-bounce-right", EffectClass.MotionPath, 54),
        new("ooo-motionpath-spiral-left", EffectClass.MotionPath, 55),
        new("ooo-motionpath-diagonal-up-right", EffectClass.MotionPath, 56),
        new("ooo-motionpath-turn-up-right", EffectClass.MotionPath, 57),
        new("ooo-motionpath-arc-right", EffectClass.MotionPath, 58),
        new("ooo-motionpath-s-curve-1", EffectClass.MotionPath, 59),
        new("ooo-motionpath-decaying-wave", EffectClass.MotionPath, 60),
        new("ooo-motionpath-curvy-right", EffectClass.MotionPath, 61),
        new("ooo-motionpath-stairs-down", EffectClass.MotionPath, 62),
        new("ooo-motionpath-right", EffectClass.MotionPath, 63),
        new("ooo-motionpath-up", EffectClass.MotionPath, 64),
    ];

    // A name stands for one number whatever the preset is; which name a number has depends on the preset.
    private static readonly (string Name, int Subtype)[] s_subtypes =
    [
        ("from-top", 1),
        ("from-right", 2),
        ("from-bottom", 4),
        ("from-left", 8),
        ("from-top-left", 9),
        ("from-top-right", 3),
        ("from-bottom-right", 6),
        ("from-bottom-left", 12),
        ("left-to-top", 9),
        ("right-to-top", 3),
        ("right-to-bottom", 6),
        ("left-to-bottom", 12),
        ("vertical", 10),
        ("horizontal", 5),
        ("across", 10),
        ("downward", 5),
        ("in", 16),
        ("out", 32),
        ("horizontal-in", 26),
        ("horizontal-out", 42),
        ("vertical-in", 21),
        ("vertical-out", 37),
        ("in-slightly", 272),
        ("in-from-screen-center", 528),
        ("out-slightly", 288),
        ("out-from-screen-center", 36),
    ];

    private static readonly Lazy<FrozenDictionary<string, AnimationPresetRow>> s_byName = new(static () => s_rows.ToFrozenDictionary(static row => row.Name, StringComparer.Ordinal));
    private static readonly Lazy<FrozenDictionary<(EffectClass, int), string>> s_byPreset = new(static () => s_rows.ToFrozenDictionary(static row => (row.Class, row.PresetId), static row => row.Name));
    private static readonly Lazy<FrozenDictionary<string, int>> s_bySubtypeName = new(static () => s_subtypes.ToFrozenDictionary(static row => row.Name, static row => row.Subtype, StringComparer.Ordinal));

    /// <summary>Gets the rows.</summary>
    public static IReadOnlyList<AnimationPresetRow> Rows => s_rows;

    /// <summary>Finds the preset of an identifier.</summary>
    /// <param name="name">The <c>presentation:preset-id</c>, or <see langword="null"/>.</param>
    /// <param name="row">The row.</param>
    /// <returns>Whether the table has the identifier.</returns>
    public static bool TryFind(string? name, out AnimationPresetRow row)
    {
        row = default;
        return name is not null && s_byName.Value.TryGetValue(name.Trim(), out row);
    }

    /// <summary>Finds the identifier of a preset.</summary>
    /// <param name="effectClass">The class.</param>
    /// <param name="presetId">The number.</param>
    /// <returns>The identifier, or <see langword="null"/>.</returns>
    public static string? FindName(EffectClass effectClass, int presetId)
    {
        return s_byPreset.Value.GetValueOrDefault((effectClass, presetId));
    }

    /// <summary>Gets the number of a subtype.</summary>
    /// <param name="name">The <c>presentation:preset-sub-type</c>, or <see langword="null"/>.</param>
    /// <returns>The number, 0 for no subtype, or <see langword="null"/> for an unknown one.</returns>
    public static int? ParseSubtype(string? name)
    {
        string text = name?.Trim() ?? string.Empty;
        return text.Length == 0 ? 0
            : s_bySubtypeName.Value.TryGetValue(text, out int subtype) ? subtype
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number
            : null;
    }

    /// <summary>Gets the name of a subtype.</summary>
    /// <param name="effectClass">The class of the preset.</param>
    /// <param name="presetId">The number of the preset.</param>
    /// <param name="subtype">The number of the subtype.</param>
    /// <returns>The name, the number as text when it has none, or <see langword="null"/> for no subtype.</returns>
    public static string? FormatSubtype(EffectClass effectClass, int presetId, int subtype)
    {
        if (subtype == 0)
        {
            return null;
        }

        string number = subtype.ToString(CultureInfo.InvariantCulture);
        if (effectClass is not (EffectClass.Entrance or EffectClass.Exit) || presetId == Wheel)
        {
            return number;
        }

        return (presetId, subtype) switch
        {
            (Strips, 9) => "left-to-top",
            (Strips, 3) => "right-to-top",
            (Strips, 6) => "right-to-bottom",
            (Strips, 12) => "left-to-bottom",
            (Checkerboard or Stretch, 10) => "across",
            (Checkerboard, 5) => "downward",
            _ => FirstName(subtype) ?? number,
        };
    }

    private static string? FirstName(int subtype)
    {
        return s_subtypes.FirstOrDefault(row => row.Subtype == subtype).Name;
    }
}
