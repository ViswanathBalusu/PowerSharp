// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The feature tables that a variation instance uses (FR-LYT-151): the first record of the feature variations table of GSUB or GPOS whose
/// conditions the instance meets replaces the tables of some features, and so selects other lookups.
/// </summary>
internal readonly struct InstanceFeatures
{
    private readonly FeatureList _features;
    private readonly IReadOnlyList<FeatureSubstitution>? _substitutions;

    private InstanceFeatures(FeatureList features, IReadOnlyList<FeatureSubstitution>? substitutions)
    {
        _features = features;
        _substitutions = substitutions;
    }

    internal static InstanceFeatures Of(OpenTypeLayoutTable table, in VariationCoordinates coordinates)
    {
        // The default instance has every coordinate 0, which a condition can include.
        FeatureVariations variations = table.FeatureVariations;
        if (variations.Count == 0)
        {
            return new InstanceFeatures(table.Features, null);
        }

        ReadOnlySpan<int> normalized = coordinates.Normalized;
        Span<short> values = normalized.Length <= 64 ? stackalloc short[normalized.Length] : new short[normalized.Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = (short)normalized[i];
        }

        int match = variations.FindMatch(values);
        return new InstanceFeatures(table.Features, match < 0 ? null : variations.GetRecord(match).Substitutions);
    }

    internal FeatureTable? GetFeature(int index)
    {
        if (_substitutions is not null)
        {
            foreach (FeatureSubstitution substitution in _substitutions)
            {
                if (substitution.FeatureIndex == index)
                {
                    return substitution.Feature;
                }
            }
        }

        return _features.GetFeature(index);
    }
}
