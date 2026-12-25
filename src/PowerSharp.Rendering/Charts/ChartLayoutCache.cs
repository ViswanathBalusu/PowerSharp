// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Keeps the layouts of charts until the presentation changes (T17.22.04, FR-CHR-154). A layout belongs to a version of the presentation, the parameters, the
/// texts and the fonts. A chart is not kept alive by its layouts.
/// </summary>
internal static class ChartLayoutCache
{
    // An agent, the marks and the lint rules ask for one chart with few different options.
    private const int MaxPerChart = 4;

    private static readonly ConditionalWeakTable<Chart, Slot> s_layouts = [];
    private static readonly ConditionalWeakTable<FontOptions, FontProvider> s_fonts = [];

    /// <summary>Gets the fonts of options, which are looked for once for each object.</summary>
    internal static IFontProvider GetFonts(FontOptions? options)
    {
        return options is null || options == FontOptions.Default ? SharedFonts.Provider : s_fonts.GetValue(options, static key => FontProvider.Create(key));
    }

    /// <summary>Gets the layout of a chart. Several threads can ask at the same time; they may then compute the same layout, of which one is kept.</summary>
    internal static ChartLayout Get(ChartFrame frame, ChartLayoutOptions options, IFontProvider fonts, CancellationToken ct = default)
    {
        Chart chart = frame.Chart;
        if (frame.Presentation is not { } presentation)
        {
            return ChartLayoutBuilder.Create(ChartRun.Create(frame, fonts, options, ct), 0, options, ct);
        }

        var key = new Key(presentation.Version, options.Parameters, options.Strings, options.Limits, options.Charts, fonts, fonts.Version, options.IncludePoints, options.IncludeLabels, options.IncludeTrace);
        Slot slot = s_layouts.GetOrCreateValue(chart);
        foreach (Entry entry in slot.Entries)
        {
            if (entry.Key.Matches(key))
            {
                return entry.Layout;
            }
        }

        // The boxes of points and labels are taken from the same run, and a trace from one that recorded it.
        ChartRun run = slot.Entries.FirstOrDefault(entry => (entry.Key.HasTrace || !key.HasTrace) && entry.Key.HasSameDrawing(key))?.Layout.Run ?? ChartRun.Create(frame, SharedFonts.For(presentation, fonts), options, ct);
        ChartLayout layout = ChartLayoutBuilder.Create(run, key.Version, options, ct);
        slot.Add(new Entry(key, layout));
        return layout;
    }

    private readonly record struct Key(long Version, ChartRenderParameters Parameters, ChartStrings Strings, ChartRenderLimits Limits, ChartRenderOptions Charts, IFontProvider Fonts, long FontVersion, bool HasPoints, bool HasLabels, bool HasTrace)
    {
        internal bool Matches(Key other)
        {
            return HasPoints == other.HasPoints && HasLabels == other.HasLabels && HasTrace == other.HasTrace && HasSameDrawing(other);
        }

        internal bool HasSameDrawing(Key other)
        {
            return Version == other.Version && FontVersion == other.FontVersion && ReferenceEquals(Fonts, other.Fonts)
                && ReferenceEquals(Parameters, other.Parameters) && ReferenceEquals(Strings, other.Strings) && Limits == other.Limits && Charts == other.Charts;
        }
    }

    private sealed record Entry(Key Key, ChartLayout Layout);

    private sealed class Slot
    {
        private ImmutableArray<Entry> _entries = [];

        internal ImmutableArray<Entry> Entries => _entries;

        internal void Add(Entry entry)
        {
            _ = ImmutableInterlocked.Update(
                ref _entries,
                static (entries, added) => [added, .. entries.Where(entry => entry.Key.Version == added.Key.Version && !entry.Key.Matches(added.Key)).Take(MaxPerChart - 1)],
                entry);
        }
    }
}
