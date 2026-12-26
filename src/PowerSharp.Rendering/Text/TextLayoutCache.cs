// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Rendering.Text;

/// <summary>
/// The text layouts of a render session (T12.14.03, FR-LYT-413). A layout is found again when the text body and its effective formatting
/// give the same layout input, the text rectangle and the options are the same and the font provider has not changed. The input holds the
/// text, the values of the fields and every effective value that places text, so that the cache needs no version of the body: what did
/// not change the input cannot change the layout.
/// </summary>
/// <remarks>Safe for concurrent use. Diagnostics of a layout are reported when it is computed, not when it is found again.</remarks>
internal sealed class TextLayoutCache
{
    internal const int DefaultMaxEntries = 4096;

    private const int MaxLineFormats = 64;

    private readonly Lock _gate = new();
    private readonly int _maxEntries;
    private readonly Dictionary<Key, LinkedListNode<(Key Key, TextLayout Layout)>> _table = [];
    private readonly LinkedList<(Key Key, TextLayout Layout)> _order = new();
    private readonly Dictionary<Key, LineLayouts> _lines = [];
    private readonly TextCacheMetrics _metrics = new(TextCacheMetrics.Layouts);

    internal TextLayoutCache(int maxEntries = DefaultMaxEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        _maxEntries = maxEntries;
    }

    internal long Hits => _metrics.Hits;

    internal long Misses => _metrics.Misses;

    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _table.Count;
            }
        }
    }

    internal TextLayout GetOrLayout(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fonts);
        var key = new Key(input, fonts, fonts.Version, options ?? TextLayoutOptions.Default);
        lock (_gate)
        {
            if (_table.TryGetValue(key, out LinkedListNode<(Key Key, TextLayout Layout)>? found))
            {
                _order.Remove(found);
                _order.AddFirst(found);
                _metrics.AddHit();
                return found.Value.Layout;
            }
        }

        _metrics.AddMiss();
        TextLayout layout = TextLayoutEngine.Layout(input, fonts, key.Options, cancellationToken);
        lock (_gate)
        {
            if (_maxEntries > 0 && !_table.ContainsKey(key))
            {
                _table.Add(key, _order.AddFirst((key, layout)));
                if (_table.Count > _maxEntries)
                {
                    _table.Remove(_order.Last!.Value.Key);
                    _order.RemoveLast();
                }
            }
        }

        return layout;
    }

    /// <summary>Gets the layouts of texts on one line that differ only in their characters.</summary>
    /// <param name="input">An input with one paragraph of one text.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    /// <param name="options">The options.</param>
    /// <returns>The layouts, or <see langword="null"/> when texts with this formatting need <see cref="GetOrLayout"/>.</returns>
    internal LineLayouts? GetLines(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(options);
        if (LineLayouter.Create(input, fonts, options) is not { } layouter)
        {
            return null;
        }

        // The characters are no part of what the texts have in common.
        LayoutParagraph line = input.Paragraphs[0];
        var key = new Key(input with { Paragraphs = [line with { Inlines = [new LayoutInline.Text("0", line.Inlines[0].Style, 0, 1)] }] }, fonts, fonts.Version, options);
        lock (_gate)
        {
            if (_lines.TryGetValue(key, out LineLayouts? known))
            {
                return known;
            }

            var lines = new LineLayouts(layouter, _maxEntries, _metrics);
            if (_maxEntries > 0)
            {
                if (_lines.Count >= MaxLineFormats)
                {
                    _lines.Clear();
                }

                _lines.Add(key, lines);
            }

            return lines;
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _lines.Clear();
            _table.Clear();
            _order.Clear();
        }
    }

    // The records of the input compare by value, except where they hold lists: tab stops and warp adjustments are compared here.
    private sealed class Key(TextLayoutInput input, IFontProvider fonts, long version, TextLayoutOptions options) : IEquatable<Key>
    {
        private readonly TextLayoutInput _input = input;
        private readonly IFontProvider _fonts = fonts;
        private readonly long _version = version;
        private readonly int _hash = Hash(input, version, options);

        internal TextLayoutOptions Options { get; } = options;

        public bool Equals(Key? other)
        {
            return other is not null
                && _hash == other._hash
                && ReferenceEquals(_fonts, other._fonts)
                && _version == other._version
                && Options == other.Options
                && _input.TextRectangle == other._input.TextRectangle
                && Equals(_input.Box, other._input.Box)
                && Equals(_input.Kinsoku, other._input.Kinsoku)
                && ReferenceEquals(_input.Transform, other._input.Transform)
                && _input.Paragraphs.Count == other._input.Paragraphs.Count
                && _input.Paragraphs.Zip(other._input.Paragraphs).All(static pair => Equals(pair.First, pair.Second));
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as Key);
        }

        public override int GetHashCode()
        {
            return _hash;
        }

        private static int Hash(TextLayoutInput input, long version, TextLayoutOptions options)
        {
            var hash = default(HashCode);
            hash.Add(version);
            hash.Add(options);
            hash.Add(input.TextRectangle);
            hash.Add(input.Box.Anchor);
            hash.Add(input.Box.VerticalType);
            foreach (LayoutParagraph paragraph in input.Paragraphs)
            {
                hash.Add(paragraph.SourceIndex);
                hash.Add(paragraph.EndStyle);
                foreach (LayoutInline inline in paragraph.Inlines)
                {
                    hash.Add(inline);
                }
            }

            return hash.ToHashCode();
        }

        private static bool Equals(TextBoxSettings first, TextBoxSettings second)
        {
            return first with { Warp = null } == second with { Warp = null }
                && (first.Warp, second.Warp) switch
                {
                    (null, null) => true,
                    ({ } a, { } b) => a.Preset == b.Preset && a.Adjustments.SequenceEqual(b.Adjustments),
                    _ => false,
                };
        }

        private static bool Equals(KinsokuSet? first, KinsokuSet? second)
        {
            return first is null ? second is null : first.Equals(second);
        }

        private static bool Equals(LayoutParagraph first, LayoutParagraph second)
        {
            return first.SourceIndex == second.SourceIndex
                && first.HasEndStyle == second.HasEndStyle
                && first.EndStyle == second.EndStyle
                && first.Bullet == second.Bullet
                && first.Style with { TabStops = [] } == second.Style with { TabStops = [] }
                && first.Style.TabStops.SequenceEqual(second.Style.TabStops)
                && first.Inlines.SequenceEqual(second.Inlines);
        }
    }
}
