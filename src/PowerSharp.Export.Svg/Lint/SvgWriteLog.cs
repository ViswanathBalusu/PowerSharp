// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics.Effects;

namespace PowerSharp.Export.Svg.Lint;

/// <summary>What the SVG writer notes for the rules of the preflight when a run asks for it.</summary>
internal sealed class SvgWriteLog
{
    private readonly SortedDictionary<string, int> _effects = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _languages = new(StringComparer.Ordinal);

    /// <summary>Gets how often each kind of effect is no filter.</summary>
    public IReadOnlyDictionary<string, int> Effects => _effects;

    /// <summary>Gets the languages of the runs that become outlines.</summary>
    public IReadOnlyCollection<string> Languages => _languages;

    /// <summary>Gets the number of runs that the hybrid rule writes as outlines.</summary>
    public int OutlinedRuns { get; private set; }

    /// <summary>Notes the effects of a layer that are no filter.</summary>
    /// <param name="effects">The effects.</param>
    public void AddEffects(IEnumerable<Effect> effects)
    {
        foreach (string kind in effects.Select(static effect => effect.Kind.ToString()))
        {
            _effects[kind] = _effects.GetValueOrDefault(kind) + 1;
        }
    }

    /// <summary>Notes a run that becomes outlines.</summary>
    /// <param name="language">Its language, or <see langword="null"/>.</param>
    public void AddOutlines(string? language)
    {
        OutlinedRuns++;
        if (!string.IsNullOrEmpty(language))
        {
            _ = _languages.Add(language);
        }
    }
}
