// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Resources;

/// <summary>
/// The frozen resource tables of a display list: paths, paints, strokes, images, glyph runs, sub-lists, links and
/// structure tags, each addressed by its own typed ID (IR-DLS-003, IR-DLS-006).
/// </summary>
/// <remarks>
/// <para>
/// The tables are created by the builder when it finishes (<see cref="ResourceTable.Create{TId, TValue}(ReadOnlySpan{TValue})"/> copies
/// its input), so a builder that is reused afterwards cannot change a finished list. All members are read-only and safe to call from any
/// number of threads.
/// </para>
/// <para>
/// The element types are type parameters because the resource types are defined by later stories of chapter 03 (paths, paints, images,
/// glyph runs, links and tags). Once they exist, the display list is expected to close this type over them; the lookup, <c>TryGet</c>
/// and count members stay as they are.
/// </para>
/// </remarks>
/// <typeparam name="TPath">The path resource type.</typeparam>
/// <typeparam name="TPaint">The paint resource type.</typeparam>
/// <typeparam name="TStroke">The stroke style resource type.</typeparam>
/// <typeparam name="TImage">The image resource type.</typeparam>
/// <typeparam name="TGlyphRun">The glyph run resource type.</typeparam>
/// <typeparam name="TSubList">The sub-list resource type.</typeparam>
/// <typeparam name="TLink">The link target resource type.</typeparam>
/// <typeparam name="TTag">The structure tag resource type.</typeparam>
public sealed class DisplayListResources<TPath, TPaint, TStroke, TImage, TGlyphRun, TSubList, TLink, TTag>
{
    /// <summary>Creates the resources of a display list from its finished tables.</summary>
    /// <param name="paths">The path table.</param>
    /// <param name="paints">The paint table.</param>
    /// <param name="strokes">The stroke style table.</param>
    /// <param name="images">The image table.</param>
    /// <param name="glyphRuns">The glyph run table.</param>
    /// <param name="subLists">The sub-list table.</param>
    /// <param name="links">The link target table.</param>
    /// <param name="tags">The structure tag table.</param>
    /// <exception cref="ArgumentNullException">A table is <see langword="null"/>.</exception>
    public DisplayListResources(
        ResourceTable<PathId, TPath> paths,
        ResourceTable<PaintId, TPaint> paints,
        ResourceTable<StrokeId, TStroke> strokes,
        ResourceTable<ImageId, TImage> images,
        ResourceTable<GlyphRunId, TGlyphRun> glyphRuns,
        ResourceTable<SubListId, TSubList> subLists,
        ResourceTable<LinkId, TLink> links,
        ResourceTable<TagId, TTag> tags)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(paints);
        ArgumentNullException.ThrowIfNull(strokes);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(glyphRuns);
        ArgumentNullException.ThrowIfNull(subLists);
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(tags);
        Paths = paths;
        Paints = paints;
        Strokes = strokes;
        Images = images;
        GlyphRuns = glyphRuns;
        SubLists = subLists;
        Links = links;
        Tags = tags;
    }

    /// <summary>Gets the path table.</summary>
    public ResourceTable<PathId, TPath> Paths { get; }

    /// <summary>Gets the paint table.</summary>
    public ResourceTable<PaintId, TPaint> Paints { get; }

    /// <summary>Gets the stroke style table.</summary>
    public ResourceTable<StrokeId, TStroke> Strokes { get; }

    /// <summary>Gets the image table.</summary>
    public ResourceTable<ImageId, TImage> Images { get; }

    /// <summary>Gets the glyph run table.</summary>
    public ResourceTable<GlyphRunId, TGlyphRun> GlyphRuns { get; }

    /// <summary>Gets the sub-list table.</summary>
    public ResourceTable<SubListId, TSubList> SubLists { get; }

    /// <summary>Gets the link target table.</summary>
    public ResourceTable<LinkId, TLink> Links { get; }

    /// <summary>Gets the structure tag table.</summary>
    public ResourceTable<TagId, TTag> Tags { get; }

    /// <summary>Gets the number of paths.</summary>
    public int PathCount => Paths.Count;

    /// <summary>Gets the number of paints.</summary>
    public int PaintCount => Paints.Count;

    /// <summary>Gets the number of stroke styles.</summary>
    public int StrokeCount => Strokes.Count;

    /// <summary>Gets the number of images.</summary>
    public int ImageCount => Images.Count;

    /// <summary>Gets the number of glyph runs.</summary>
    public int GlyphRunCount => GlyphRuns.Count;

    /// <summary>Gets the number of sub-lists.</summary>
    public int SubListCount => SubLists.Count;

    /// <summary>Gets the number of link targets.</summary>
    public int LinkCount => Links.Count;

    /// <summary>Gets the number of structure tags.</summary>
    public int TagCount => Tags.Count;

    /// <summary>Gets the path with the given ID.</summary>
    /// <param name="id">The ID of the path.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the path table.</exception>
    public TPath this[PathId id] => Paths[id];

    /// <summary>Gets the paint with the given ID.</summary>
    /// <param name="id">The ID of the paint.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the paint table.</exception>
    public TPaint this[PaintId id] => Paints[id];

    /// <summary>Gets the stroke style with the given ID.</summary>
    /// <param name="id">The ID of the stroke style.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the stroke table.</exception>
    public TStroke this[StrokeId id] => Strokes[id];

    /// <summary>Gets the image with the given ID.</summary>
    /// <param name="id">The ID of the image.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the image table.</exception>
    public TImage this[ImageId id] => Images[id];

    /// <summary>Gets the glyph run with the given ID.</summary>
    /// <param name="id">The ID of the glyph run.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the glyph-run table.</exception>
    public TGlyphRun this[GlyphRunId id] => GlyphRuns[id];

    /// <summary>Gets the sub-list with the given ID.</summary>
    /// <param name="id">The ID of the sub-list.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the sub-list table.</exception>
    public TSubList this[SubListId id] => SubLists[id];

    /// <summary>Gets the link target with the given ID.</summary>
    /// <param name="id">The ID of the link target.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the link table.</exception>
    public TLink this[LinkId id] => Links[id];

    /// <summary>Gets the structure tag with the given ID.</summary>
    /// <param name="id">The ID of the structure tag.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is outside the tag table.</exception>
    public TTag this[TagId id] => Tags[id];

    /// <summary>Gets the path with the given ID when it exists.</summary>
    /// <param name="id">The ID of the path.</param>
    /// <param name="value">The path, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the path table.</returns>
    public bool TryGet(PathId id, out TPath value)
    {
        return Paths.TryGet(id, out value);
    }

    /// <summary>Gets the paint with the given ID when it exists.</summary>
    /// <param name="id">The ID of the paint.</param>
    /// <param name="value">The paint, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the paint table.</returns>
    public bool TryGet(PaintId id, out TPaint value)
    {
        return Paints.TryGet(id, out value);
    }

    /// <summary>Gets the stroke style with the given ID when it exists.</summary>
    /// <param name="id">The ID of the stroke style.</param>
    /// <param name="value">The stroke style, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the stroke table.</returns>
    public bool TryGet(StrokeId id, out TStroke value)
    {
        return Strokes.TryGet(id, out value);
    }

    /// <summary>Gets the image with the given ID when it exists.</summary>
    /// <param name="id">The ID of the image.</param>
    /// <param name="value">The image, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the image table.</returns>
    public bool TryGet(ImageId id, out TImage value)
    {
        return Images.TryGet(id, out value);
    }

    /// <summary>Gets the glyph run with the given ID when it exists.</summary>
    /// <param name="id">The ID of the glyph run.</param>
    /// <param name="value">The glyph run, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the glyph-run table.</returns>
    public bool TryGet(GlyphRunId id, out TGlyphRun value)
    {
        return GlyphRuns.TryGet(id, out value);
    }

    /// <summary>Gets the sub-list with the given ID when it exists.</summary>
    /// <param name="id">The ID of the sub-list.</param>
    /// <param name="value">The sub-list, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the sub-list table.</returns>
    public bool TryGet(SubListId id, out TSubList value)
    {
        return SubLists.TryGet(id, out value);
    }

    /// <summary>Gets the link target with the given ID when it exists.</summary>
    /// <param name="id">The ID of the link target.</param>
    /// <param name="value">The link target, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the link table.</returns>
    public bool TryGet(LinkId id, out TLink value)
    {
        return Links.TryGet(id, out value);
    }

    /// <summary>Gets the structure tag with the given ID when it exists.</summary>
    /// <param name="id">The ID of the structure tag.</param>
    /// <param name="value">The structure tag, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="id"/> is inside the tag table.</returns>
    public bool TryGet(TagId id, out TTag value)
    {
        return Tags.TryGet(id, out value);
    }
}
