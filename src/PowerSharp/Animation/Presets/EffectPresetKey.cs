// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>What identifies a preset in a file: the values of <c>presetClass</c>, <c>presetID</c> and <c>presetSubtype</c>. A key need not be in <see cref="EffectPresets"/>: an effect of a file keeps what it has (FR-ANI-179).</summary>
/// <param name="Class">The class of the effect.</param>
/// <param name="PresetId">The number of the preset in its class; 0 is a custom effect.</param>
/// <param name="Subtype">The number of the option, for example a direction; 0 when the preset has none.</param>
public readonly record struct EffectPresetKey(EffectClass Class, int PresetId, int Subtype = 0);
