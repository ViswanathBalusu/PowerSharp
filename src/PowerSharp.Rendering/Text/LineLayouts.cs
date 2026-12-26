// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

/// <summary>The layouts of texts on one line that differ only in their characters (NFR-CHR-005): a text is found by its characters alone, without an input or a key of its own.</summary>
/// <param name="layouter">Lays out the texts.</param>
/// <param name="maxEntries">The most layouts that are kept; 0 for none.</param>
/// <param name="metrics">Counts what is found, or <see langword="null"/>.</param>
/// <remarks>Safe for concurrent use.</remarks>
internal sealed class LineLayouts(LineLayouter layouter, int maxEntries = TextLayoutCache.DefaultMaxEntries, TextCacheMetrics? metrics = null)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, TextLayout> _layouts = new(StringComparer.Ordinal);

    internal TextLayout GetOrLayout(string text, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_layouts.TryGetValue(text, out TextLayout? known))
            {
                metrics?.AddHit();
                return known;
            }
        }

        metrics?.AddMiss();
        TextLayout layout = layouter.Layout(text, cancellationToken);
        if (maxEntries > 0)
        {
            lock (_gate)
            {
                if (_layouts.Count >= maxEntries)
                {
                    _layouts.Clear();
                }

                _layouts[text] = layout;
            }
        }

        return layout;
    }
}
