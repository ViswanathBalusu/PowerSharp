// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Text;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What the pages of one session share to save work (spec 24 section 4.10). Every member is thread-safe and bounded, and never changes a result.
/// </summary>
internal sealed class SessionCaches
{
    private const int MaxOutlines = 4096;

    internal SessionCaches(CacheSwitch caches = CacheSwitch.Enabled)
    {
        bool isEnabled = caches == CacheSwitch.Enabled;
        TextLayouts = new TextLayoutCache(isEnabled ? TextLayoutCache.DefaultMaxEntries : 0);
        Outlines = new BoundedCache<(ShapeGeometry Geometry, SizeF Size), ShapeOutline>(isEnabled ? MaxOutlines : 0);
        SharedSubLists = new SharedSubListCache(caches);
    }

    /// <summary>Gets the layouts of equations.</summary>
    internal MathLayoutCache MathLayouts { get; } = new();

    /// <summary>Gets the layouts of text bodies (FR-LYT-413).</summary>
    internal TextLayoutCache TextLayouts { get; }

    /// <summary>Gets the evaluated geometries of shapes, by geometry with its adjust values and by size.</summary>
    internal BoundedCache<(ShapeGeometry Geometry, SizeF Size), ShapeOutline> Outlines { get; }

    /// <summary>Gets the drawn content of masters and layouts.</summary>
    internal SharedSubListCache SharedSubLists { get; }

    /// <summary>Gets the linked pictures that were asked for.</summary>
    internal LinkedImages LinkedImages { get; } = new();

    /// <summary>Gets the interpreted SVG pictures.</summary>
    internal VectorImageCache VectorImages { get; } = new();

    /// <summary>Gets the color glyphs of the text.</summary>
    internal ColorGlyphCache ColorGlyphs { get; } = new();

    /// <summary>Gets the most bytes of pixels of pictures that a session keeps.</summary>
    internal const long ImageBytes = 256L * 1024 * 1024;

    /// <summary>Drops everything that is cached. Builds that still run stay correct.</summary>
    internal void Clear()
    {
        MathLayouts.Clear();
        TextLayouts.Clear();
        Outlines.Clear();
        SharedSubLists.Clear();
        LinkedImages.Clear();
        VectorImages.Clear();
        ColorGlyphs.Clear();
    }
}
