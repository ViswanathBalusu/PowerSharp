// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Text.Caching;

/// <summary>
/// Glyph outlines per (face, instance, glyph), bounded by <c>Font.OutlineCacheBytes</c> (FR-LYT-411). Rasterizers and exporters share
/// it through <see cref="PowerSharp.Graphics.Text.IFontFaceRef.GetOutline(uint)"/> of the faces that a provider opened. It holds the
/// outlines in font units and, under a separate key, in the em units of the display list; neither holds the face.
/// </summary>
internal sealed class OutlineCache
{
    /// <summary>The default of <c>Font.OutlineCacheBytes</c>: 32 MiB.</summary>
    internal const long DefaultCapacityBytes = 32L * 1024 * 1024;

    // The charge of the key, the list node, the table slot and the objects of a path, on top of its arrays.
    private const long EntryOverheadBytes = 200;

    private readonly ByteBoundedLru<Key, object> _outlines;

    internal OutlineCache(long capacityBytes = DefaultCapacityBytes)
    {
        _outlines = new ByteBoundedLru<Key, object>(TextCacheMetrics.Outlines, capacityBytes);
    }

    internal long SizeInBytes => _outlines.SizeInBytes;

    internal int Count => _outlines.Count;

    internal long Hits => _outlines.Hits;

    internal long Misses => _outlines.Misses;

    /// <summary>The bytes that an outline is charged.</summary>
    internal static long SizeOf(Path path)
    {
        return EntryOverheadBytes + (path.VerbCount * (long)sizeof(PathVerb)) + (path.PointCount * 2L * sizeof(float));
    }

    internal GlyphOutline GetFontUnits(FontFace face, ushort glyphId, in VariationCoordinates coordinates)
    {
        var key = new Key(face.Id, coordinates, glyphId, EmUnits: false);
        if (_outlines.TryGet(key, out object cached))
        {
            return (GlyphOutline)cached;
        }

        GlyphOutline outline = face.ReadOutline(glyphId, coordinates);
        return (GlyphOutline)_outlines.Add(key, outline, SizeOf(outline.Path));
    }

    internal Path GetEmUnits(FontFace face, ushort glyphId)
    {
        var key = new Key(face.Id, default, glyphId, EmUnits: true);
        if (_outlines.TryGet(key, out object cached))
        {
            return (Path)cached;
        }

        Path path = PathTransform.Transform(face.ReadOutline(glyphId, default).Path, Matrix3x2.CreateScale(1f / face.UnitsPerEm));
        return (Path)_outlines.Add(key, path, SizeOf(path));
    }

    internal void Clear()
    {
        _outlines.Clear();
    }

    private readonly record struct Key(FontFaceId Face, VariationCoordinates Instance, ushort GlyphId, bool EmUnits);
}
