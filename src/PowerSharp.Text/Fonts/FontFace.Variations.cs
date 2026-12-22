// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts;

/// <summary>The variation axes, named instances and instance values of a face (chapter 12 section 4.13, FR-LYT-330, FR-LYT-332).</summary>
public sealed partial class FontFace
{
    private VariationSpace? _variations;
    private int _variationsLoaded;
    private VariationTables? _variationTables;
    private ConcurrentDictionary<InstanceGlyph, GlyphMetrics>? _instanceMetrics;

    /// <summary>Gets the variation axes of the <c>fvar</c> table; empty for a static face and for a face whose <c>fvar</c> table is unusable (PS1202).</summary>
    public IReadOnlyList<VariationAxis> Axes => Variations?.Axes ?? [];

    /// <summary>Gets the named instances of the <c>fvar</c> table, with names from the <c>name</c> and <c>STAT</c> tables; empty for a static face.</summary>
    public IReadOnlyList<NamedInstance> NamedInstances => Variations?.NamedInstances ?? [];

    /// <summary>Gets the design space of a variable face, read on first use, or <see langword="null"/> for a static face.</summary>
    internal VariationSpace? Variations
    {
        get
        {
            if (Volatile.Read(ref _variationsLoaded) == 0)
            {
                // Two threads may both read the tables; they read the same bytes and the first result wins.
                var space = VariationSpace.Load(_directory, _reporter, NameTable.Load(_directory, _reporter));
                Interlocked.CompareExchange(ref _variations, space, null);
                Volatile.Write(ref _variationsLoaded, 1);
            }

            return Volatile.Read(ref _variations);
        }
    }

    /// <summary>
    /// Gets the line and decoration metrics at a variation instance (FR-LYT-332): <see cref="Metrics"/> with the deltas of <c>MVAR</c>
    /// applied, each rounded to whole font units, halves away from zero.
    /// </summary>
    /// <remarks>
    /// The value tags of <c>MVAR</c> vary the typographic metrics (<c>hasc</c>, <c>hdsc</c>, <c>hlgp</c>), the Windows metrics (<c>hcla</c>,
    /// <c>hcld</c>), the vertical line metrics of <c>vhea</c> (<c>vasc</c>, <c>vdsc</c>, <c>vlgp</c>), x-height and cap height (<c>xhgt</c>,
    /// <c>cpht</c>), subscript and superscript (<c>sbxs</c> to <c>spyo</c>), strikeout (<c>strs</c>, <c>stro</c>) and underline (<c>unds</c>,
    /// <c>undo</c>). <c>MVAR</c> has no tag for the <c>hhea</c> line metrics, so <see cref="FontMetrics.Ascender"/>,
    /// <see cref="FontMetrics.Descender"/> and <see cref="FontMetrics.LineGap"/> vary only when they come from <c>OS/2</c> (a face
    /// without <c>hhea</c>). Values that the face derives rather than reads (x-height and cap height from glyph bounds, strikeout and
    /// underline defaults) are derived again at the instance; metric overrides of the load options do not vary.
    /// </remarks>
    /// <param name="coordinates">The variation instance.</param>
    /// <returns>The metrics; <see cref="Metrics"/> itself at the default instance and for a static face.</returns>
    public FontMetrics GetMetrics(in VariationCoordinates coordinates)
    {
        FontMetrics metrics = Metrics;
        if (coordinates.IsDefault || GetVariationTables() is not { } tables)
        {
            return metrics;
        }

        MvarTable? mvar = tables.Mvar;
        ItemVariationInstance? instance = mvar?.Store is { } store ? tables.GetInstance(store, coordinates) : null;
        if ((instance is null || instance.IsNeutral) && tables.Gvar is null && OutlineFormat != FontOutlineFormat.Cff2)
        {
            return metrics;
        }

        int Vary(uint tag, int value)
        {
            return mvar is not null && mvar.TryGetDelta(tag, instance, out double delta) ? ItemVariationInstance.Round(value + delta) : value;
        }

        bool ascentOverridden = _overrides?.Ascent is not null;
        bool descentOverridden = _overrides?.Descent is not null;
        int typoAscender = ascentOverridden ? metrics.TypoAscender : Vary(MvarTable.HorizontalAscender, metrics.TypoAscender);
        int typoDescender = descentOverridden ? metrics.TypoDescender : Vary(MvarTable.HorizontalDescender, metrics.TypoDescender);
        int typoLineGap = Vary(MvarTable.HorizontalLineGap, metrics.TypoLineGap);
        bool fromOs2 = _hhea is null;

        int xHeight;
        int capHeight;
        if (!_os2.IsSynthesized && _os2.HasHeights)
        {
            xHeight = Vary(MvarTable.XHeight, metrics.XHeight);
            capHeight = Vary(MvarTable.CapHeight, metrics.CapHeight);
        }
        else
        {
            xHeight = GetGlyphTop('x', coordinates) ?? metrics.XHeight;
            capHeight = GetGlyphTop('H', coordinates) ?? metrics.CapHeight;
        }

        int underlinePosition = _post is not null ? Vary(MvarTable.UnderlineOffset, metrics.UnderlinePosition) : metrics.UnderlinePosition;
        int underlineThickness = _post is not null ? Vary(MvarTable.UnderlineSize, metrics.UnderlineThickness) : metrics.UnderlineThickness;
        bool vhea = metrics.HasVerticalMetrics;
        return new FontMetrics
        {
            UnitsPerEm = metrics.UnitsPerEm,
            Ascender = fromOs2 && !ascentOverridden ? typoAscender : metrics.Ascender,
            Descender = fromOs2 && !descentOverridden ? typoDescender : metrics.Descender,
            LineGap = fromOs2 ? typoLineGap : metrics.LineGap,
            TypoAscender = typoAscender,
            TypoDescender = typoDescender,
            TypoLineGap = typoLineGap,
            UseTypoMetrics = metrics.UseTypoMetrics,
            WinAscent = ascentOverridden ? metrics.WinAscent : Vary(MvarTable.HorizontalClippingAscent, metrics.WinAscent),
            WinDescent = descentOverridden ? metrics.WinDescent : Vary(MvarTable.HorizontalClippingDescent, metrics.WinDescent),
            XHeight = xHeight,
            CapHeight = capHeight,
            UnderlinePosition = underlinePosition,
            UnderlineThickness = underlineThickness,
            StrikeoutPosition = _os2.IsSynthesized ? xHeight / 2 : Vary(MvarTable.StrikeoutOffset, metrics.StrikeoutPosition),
            StrikeoutSize = _os2.IsSynthesized ? underlineThickness : Vary(MvarTable.StrikeoutSize, metrics.StrikeoutSize),
            SubscriptXSize = Vary(MvarTable.SubscriptXSize, metrics.SubscriptXSize),
            SubscriptYSize = Vary(MvarTable.SubscriptYSize, metrics.SubscriptYSize),
            SubscriptXOffset = Vary(MvarTable.SubscriptXOffset, metrics.SubscriptXOffset),
            SubscriptYOffset = Vary(MvarTable.SubscriptYOffset, metrics.SubscriptYOffset),
            SuperscriptXSize = Vary(MvarTable.SuperscriptXSize, metrics.SuperscriptXSize),
            SuperscriptYSize = Vary(MvarTable.SuperscriptYSize, metrics.SuperscriptYSize),
            SuperscriptXOffset = Vary(MvarTable.SuperscriptXOffset, metrics.SuperscriptXOffset),
            SuperscriptYOffset = Vary(MvarTable.SuperscriptYOffset, metrics.SuperscriptYOffset),
            ItalicAngle = metrics.ItalicAngle,
            IsFixedPitch = metrics.IsFixedPitch,
            HasVerticalMetrics = vhea,
            VerticalAscender = vhea ? Vary(MvarTable.VerticalAscender, metrics.VerticalAscender) : metrics.VerticalAscender,
            VerticalDescender = vhea ? Vary(MvarTable.VerticalDescender, metrics.VerticalDescender) : metrics.VerticalDescender,
            VerticalLineGap = vhea ? Vary(MvarTable.VerticalLineGap, metrics.VerticalLineGap) : metrics.VerticalLineGap,
        };
    }

    /// <summary>Gets the variation tables of a variable face, read on first use, or <see langword="null"/> for a static face.</summary>
    /// <returns>The tables.</returns>
    internal VariationTables? GetVariationTables()
    {
        if (Variations is not { } space)
        {
            return null;
        }

        return Volatile.Read(ref _variationTables) ?? LoadVariationTables(space);
    }

    private VariationTables LoadVariationTables(VariationSpace space)
    {
        // Two threads may both read the tables; they read the same bytes and the first result wins.
        GvarTable? gvar = OutlineFormat == FontOutlineFormat.TrueType ? GvarTable.Load(Checked(GvarTable.GvarTag), _reporter, space.Axes.Count) : null;
        var tables = new VariationTables(
            gvar,
            HvarTable.Load(Checked(HvarTable.HvarTag), _reporter, vertical: false),
            HvarTable.Load(Checked(HvarTable.VvarTag), _reporter, vertical: true),
            MvarTable.Load(Checked(MvarTable.MvarTag), _reporter));
        return Interlocked.CompareExchange(ref _variationTables, tables, null) ?? tables;
    }

    private bool TryGetVariedGlyph(int glyphId, in VariationCoordinates coordinates, out VariedGlyph varied)
    {
        varied = default;
        if (OutlineFormat == FontOutlineFormat.Cff2)
        {
            return TryGetVariedCff2Glyph(glyphId, coordinates, out varied);
        }

        if (OutlineFormat != FontOutlineFormat.TrueType || GetVariationTables()?.Gvar is not { } gvar || _glyf.Value is not { } glyf)
        {
            return false;
        }

        varied = glyf.GetVariedGlyph(glyphId, gvar, coordinates.Normalized);
        return true;
    }

    // A CFF2 glyph at an instance (FR-LYT-015): the blends of its charstring take the deltas of the instance; CFF2 has no phantom points.
    private bool TryGetVariedCff2Glyph(int glyphId, in VariationCoordinates coordinates, out VariedGlyph varied)
    {
        varied = default;
        if (GetVariationTables() is not { } tables || _cff2.Value is not { } cff2 || tables.GetCharstringVariations(cff2, coordinates) is not { } variations)
        {
            return false;
        }

        var outline = new OutlineSink();
        var box = new ControlBoxSink();
        if (!DrawCff2(glyphId, new TeeSink(outline, box), variations))
        {
            // A broken charstring is broken at every instance: PS1202 was reported once, and the glyph is empty.
            varied = new VariedGlyph(GlyphOutline.Empty, default, false, default);
            return true;
        }

        varied = new VariedGlyph(outline.ToOutline(), box.HasPoints ? box.ToRectangle() : default, box.HasPoints, default);
        return true;
    }

    private int? GetGlyphTop(int codePoint, in VariationCoordinates coordinates)
    {
        if (!_cmap.TryGetGlyph(codePoint, out ushort glyphId))
        {
            return null;
        }

        GlyphMetrics metrics = GetGlyphMetrics(glyphId, coordinates);
        return metrics.Bounds == default ? null : (int)MathF.Ceiling(metrics.Bounds.Bottom);
    }

    // Metrics are kept per (instance, glyph) (FR-LYT-333); a face that fills the cache starts it again.
    private GlyphMetrics GetCachedVariedMetrics(ushort glyphId, in VariationCoordinates coordinates, bool vertical, VariationTables tables)
    {
        ConcurrentDictionary<InstanceGlyph, GlyphMetrics> cache = LazyInitializer.EnsureInitialized(ref _instanceMetrics);
        var key = new InstanceGlyph(coordinates, glyphId, vertical);
        if (!cache.TryGetValue(key, out GlyphMetrics metrics))
        {
            metrics = GetVariedGlyphMetrics(glyphId, coordinates, vertical, tables);
            if (cache.Count >= MaxInstanceMetrics)
            {
                cache.Clear();
            }

            cache[key] = metrics;
        }

        return metrics;
    }

    // The metrics of a glyph at an instance other than the default (FR-LYT-332): HVAR or VVAR deltas, else the gvar phantom points.
    private GlyphMetrics GetVariedGlyphMetrics(ushort glyphId, in VariationCoordinates coordinates, bool vertical, VariationTables tables)
    {
        GlyphBox box = GetGlyphBox(glyphId);
        RectangleF bounds = box.Bounds;
        bool hasBounds = box.HasBounds;
        bool varied = TryGetVariedGlyph(glyphId, coordinates, out VariedGlyph glyph);
        if (varied)
        {
            bounds = glyph.HasPoints ? glyph.ControlBox : default;
            hasBounds = glyph.HasPoints;
        }

        PhantomDeltas phantoms = glyph.Phantoms;
        HvarTable? table = vertical ? tables.Vvar : tables.Hvar;
        ItemVariationInstance? instance = table is not null ? tables.GetInstance(table.Store, coordinates) : null;
        if (vertical)
        {
            return GetVariedVerticalMetrics(glyphId, bounds, hasBounds, box, varied, phantoms, table, instance);
        }

        int metricsGlyph = OutlineFormat == FontOutlineFormat.TrueType && _glyf.Value is { } glyf ? glyf.GetMetricsGlyphId(glyphId) : glyphId;
        double advance;
        double sideBearing;
        if (_hmtx.Value is { } hmtx)
        {
            advance = hmtx.GetAdvance(metricsGlyph);
            sideBearing = hmtx.GetSideBearing(metricsGlyph);
        }
        else
        {
            advance = box.HasWidth ? MathF.Round(box.Width) : hasBounds ? Math.Max(0, MathF.Ceiling(bounds.Right)) : 0;
            sideBearing = hasBounds ? MathF.Floor(bounds.Left) : 0;
        }

        // The left side bearing point lies at xMin - lsb; the bearing at the instance is the varied xMin minus the varied point.
        double phantomBearing = (hasBounds && box.HasBounds ? bounds.Left - box.Bounds.Left : 0) - phantoms.LeftX;
        if (table is not null && instance is not null)
        {
            advance += table.GetAdvanceDelta(metricsGlyph, instance);
            if (table.TryGetStartBearingDelta(metricsGlyph, instance, out double bearingDelta))
            {
                sideBearing += bearingDelta;
            }
            else if (varied && _hmtx.Value is not null)
            {
                sideBearing += phantomBearing;
            }
        }
        else if (varied && _hmtx.Value is not null)
        {
            advance += phantoms.AdvanceX - phantoms.LeftX;
            sideBearing += phantomBearing;
        }

        int rounded = ItemVariationInstance.Round(advance);
        if (_overrides is not null && _overrides.TryGetAdvance(glyphId, out int overridden))
        {
            rounded = overridden;
        }

        return new GlyphMetrics(Math.Max(rounded, 0), ItemVariationInstance.Round(sideBearing), 0, bounds, false);
    }

    private GlyphMetrics GetVariedVerticalMetrics(ushort glyphId, RectangleF bounds, bool hasBounds, GlyphBox box, bool varied, PhantomDeltas phantoms, HvarTable? table, ItemVariationInstance? instance)
    {
        VerticalMetrics verticalMetrics = _vertical.Value;
        int? top = hasBounds ? (int)MathF.Ceiling(bounds.Bottom) : null;
        VerticalGlyphMetrics metrics = verticalMetrics.GetMetrics(glyphId, top);
        double advance = metrics.AdvanceHeight;
        double topBearing = metrics.TopSideBearing;
        double originY = metrics.OriginY;
        if (!metrics.IsFallback)
        {
            // The top origin point lies at yMax + tsb; the bearing at the instance is the varied point minus the varied yMax.
            double phantomBearing = phantoms.TopY - (hasBounds && box.HasBounds ? bounds.Bottom - box.Bounds.Bottom : 0);
            if (table is not null && instance is not null)
            {
                advance += table.GetAdvanceDelta(glyphId, instance);
                if (table.TryGetStartBearingDelta(glyphId, instance, out double bearingDelta))
                {
                    topBearing += bearingDelta;
                }
                else if (varied)
                {
                    topBearing += phantomBearing;
                }
            }
            else if (varied)
            {
                advance += phantoms.TopY - phantoms.BottomY;
                topBearing += phantomBearing;
            }

            if (!verticalMetrics.HasVerticalOrigins && top is int yMax)
            {
                originY = yMax + topBearing;
            }
        }

        if (verticalMetrics.HasVerticalOrigins && table is not null && instance is not null && table.TryGetOriginDelta(glyphId, instance, out double originDelta))
        {
            originY += originDelta;
        }

        return new GlyphMetrics(ItemVariationInstance.Round(advance), ItemVariationInstance.Round(topBearing), ItemVariationInstance.Round(originY), bounds, true);
    }

    private const int MaxInstanceMetrics = 65536;

    private readonly record struct InstanceGlyph(VariationCoordinates Coordinates, ushort GlyphId, bool Vertical);

    /// <summary>The variation tables of a variable face and the item variation deltas of the instance last asked for, per store.</summary>
    internal sealed class VariationTables
    {
        private CachedInstance? _hvar;
        private CachedInstance? _vvar;
        private CachedInstance? _mvar;
        private CachedCharstringVariations? _cff2;

        public VariationTables(GvarTable? gvar, HvarTable? hvar, HvarTable? vvar, MvarTable? mvar)
        {
            Gvar = gvar;
            Hvar = hvar;
            Vvar = vvar;
            Mvar = mvar;
        }

        /// <summary>Gets the glyph variations, for TrueType outlines.</summary>
        public GvarTable? Gvar { get; }

        /// <summary>Gets the horizontal metrics variations.</summary>
        public HvarTable? Hvar { get; }

        /// <summary>Gets the vertical metrics variations.</summary>
        public HvarTable? Vvar { get; }

        /// <summary>Gets the font-wide metrics variations.</summary>
        public MvarTable? Mvar { get; }

        /// <summary>Gets the deltas of one of the stores at an instance, reusing those of the last instance asked for.</summary>
        /// <param name="store">The store of <see cref="Hvar"/>, <see cref="Vvar"/> or <see cref="Mvar"/>.</param>
        /// <param name="coordinates">The instance.</param>
        /// <returns>The deltas.</returns>
        public ItemVariationInstance GetInstance(ItemVariationStore store, in VariationCoordinates coordinates)
        {
            ref CachedInstance? slot = ref _mvar;
            if (ReferenceEquals(store, Hvar?.Store))
            {
                slot = ref _hvar;
            }
            else if (ReferenceEquals(store, Vvar?.Store))
            {
                slot = ref _vvar;
            }

            CachedInstance? cached = Volatile.Read(ref slot);
            if (cached is not null && cached.Coordinates == coordinates)
            {
                return cached.Deltas;
            }

            var created = new CachedInstance(coordinates, store.CreateInstance(coordinates.Normalized));
            Volatile.Write(ref slot, created);
            return created.Deltas;
        }

        /// <summary>Gets the variations of the charstrings of a <c>CFF2</c> table at an instance, reusing those of the last instance asked for.</summary>
        /// <param name="table">The <c>CFF2</c> table of the face.</param>
        /// <param name="coordinates">The instance.</param>
        /// <returns>The variations; <see langword="null"/> when the table has no variation store.</returns>
        public CharstringVariations? GetCharstringVariations(Cff2Table table, in VariationCoordinates coordinates)
        {
            CachedCharstringVariations? cached = Volatile.Read(ref _cff2);
            if (cached is not null && cached.Coordinates == coordinates)
            {
                return cached.Variations;
            }

            var created = new CachedCharstringVariations(coordinates, table.CreateVariations(coordinates.Normalized));
            Volatile.Write(ref _cff2, created);
            return created.Variations;
        }

        private sealed record CachedInstance(VariationCoordinates Coordinates, ItemVariationInstance Deltas);

        private sealed record CachedCharstringVariations(VariationCoordinates Coordinates, CharstringVariations? Variations);
    }

    /// <summary>Sends the outline of a charstring to two sinks: the outline and its control box.</summary>
    private sealed class TeeSink(ICharstringPathSink first, ICharstringPathSink second) : ICharstringPathSink
    {
        public void MoveTo(float x, float y)
        {
            first.MoveTo(x, y);
            second.MoveTo(x, y);
        }

        public void LineTo(float x, float y)
        {
            first.LineTo(x, y);
            second.LineTo(x, y);
        }

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
        {
            first.CubicTo(x1, y1, x2, y2, x, y);
            second.CubicTo(x1, y1, x2, y2, x, y);
        }

        public void ClosePath()
        {
            first.ClosePath();
            second.ClosePath();
        }
    }
}
