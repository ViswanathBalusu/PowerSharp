// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt.Masters;

/// <summary>
/// Gives the slides that keep a color scheme of their own (<c>fMasterScheme</c> false) a copy of their master whose theme has that scheme
/// (spec 22 FR-PPT-063). Slides of one master with equal schemes share the copy.
/// </summary>
/// <remarks>
/// A file can name another scheme on every slide, and each copy repeats the shapes of its master, so the masters and their copies together are limited by
/// <c>MaxMasters</c>.
/// </remarks>
internal sealed class DerivedMasterFactory
{
    private readonly Dictionary<(SlideMaster Master, PptColorScheme Scheme), SlideMaster> _derived = [];
    private readonly Dictionary<SlideMaster, PptColorScheme> _schemes = [];
    private readonly Dictionary<SlideMaster, int> _counts = [];
    private readonly LayoutSynthesis _layouts;
    private readonly long _maxMasters;
    private readonly DiagnosticsReporter _reporter;

    /// <summary>Starts the derivation of one load.</summary>
    /// <param name="layouts">The layouts of the load.</param>
    /// <param name="maxMasters">The limit <c>MaxMasters</c>.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal DerivedMasterFactory(LayoutSynthesis layouts, long maxMasters, DiagnosticsReporter reporter)
    {
        _layouts = layouts;
        _maxMasters = maxMasters;
        _reporter = reporter;
    }

    /// <summary>Records the scheme of a master of the file.</summary>
    /// <param name="master">The master.</param>
    /// <param name="scheme">Its scheme.</param>
    internal void Register(SlideMaster master, PptColorScheme scheme)
    {
        _schemes[master] = scheme;
    }

    /// <summary>Finds or makes the master for a slide with its own scheme.</summary>
    /// <param name="master">The master the slide refers to.</param>
    /// <param name="scheme">The scheme of the slide.</param>
    /// <returns>The master itself when it has the same colors, otherwise the derived one.</returns>
    /// <exception cref="ResourceLimitExceededException">The presentation would have more masters than <c>MaxMasters</c>.</exception>
    internal SlideMaster GetOrCreate(SlideMaster master, PptColorScheme scheme)
    {
        if (_schemes.TryGetValue(master, out PptColorScheme? own) && own.Equals(scheme))
        {
            return master;
        }

        if (_derived.TryGetValue((master, scheme), out SlideMaster? existing))
        {
            return existing;
        }

        MasterCollection masters = master.HomePresentation.Masters;
        PptLimits.Require(_reporter, LimitIds.MaxMasters, _maxMasters, masters.Count + 1L);
        int number = _counts.GetValueOrDefault(master) + 1;
        _counts[master] = number;
        SlideMaster copy = PageCloner.Clone(master, withLayouts: false);
        copy.Name = string.Create(CultureInfo.InvariantCulture, $"{master.Name ?? master.Theme.Name} ({number})");
        copy.Theme.Name = copy.Name;
        ThemeSynthesis.ApplyColors(copy.Theme.Colors, scheme);
        masters.AttachLast(copy);
        if (_layouts.GetTitleLayout(master) is { } title)
        {
            SlideLayout titleCopy = PageCloner.Clone(title);
            _layouts.Attach(copy, titleCopy);
            _ = _layouts.RegisterTitleLayout(copy, titleCopy);
        }

        _derived.Add((master, scheme), copy);
        _schemes.Add(copy, scheme);
        _reporter.Report(DiagnosticDescriptors.LayoutThemeOrDerivedMasterSynthesized, default(DiagnosticLocation), default, "master '" + copy.Name + "'");
        return copy;
    }
}
