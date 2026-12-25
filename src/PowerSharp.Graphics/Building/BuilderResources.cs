// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Resources;

// The resource types of chapter 03 are defined by later stories. The builder closes the resource tables over the same types as
// DisplayList; when a task replaces an alias in DisplayList.cs it replaces the matching alias here (see the list there) and gives
// the matching Add method of the builder the real type instead of object.
using PendingGlyphRun = object;
using PendingImage = object;
using PendingLink = object;
using PendingPaint = PowerSharp.Graphics.Paints.Paint;
using PendingPath = PowerSharp.Graphics.Paths.Path;
using PendingStroke = PowerSharp.Graphics.Paths.StrokeStyle;
using PendingSubList = PowerSharp.Graphics.SubList;
using PendingTag = object;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// The resource tables that a page builder and all its sub-list builders share (FR-DLS-015): the paths, paints, strokes,
/// images, glyph runs, links, tags and finished sub-lists issued so far, in ID order.
/// </summary>
/// <remarks>
/// <para>
/// An ID is valid for the builder exactly when this object issued it, so <see cref="BuilderValidation"/> tests IDs against the
/// counts here. IDs are assigned in order of first use, so the same call sequence always gives the same IDs.
/// </para>
/// <para>
/// Paths, paints, strokes, images (<see cref="Images.ImageResource"/>) and glyph runs (<see cref="Text.GlyphRun"/>) are interned
/// (FR-DLS-011, FR-DLS-014, <see cref="ResourceInterner{T}"/>): a value that is structurally equal to a stored one, with floats compared
/// by their bit patterns, gets the stored one's ID, is not stored again and does not count against the resource or path-point limits
/// again. Links, tags, sub-lists and image or glyph-run values of other types (the builder still takes <see langword="object"/> for
/// those kinds) are stored each time they are added.
/// </para>
/// <para>
/// Sub-lists are added when they are finished, so a sub-list can only refer to sub-lists with lower IDs and the references
/// cannot form a cycle. For each paint the table remembers the depth of the sub-list that the paint refers to (a pattern tile),
/// so that drawing with the paint counts toward the nesting depth of the drawing sub-list.
/// </para>
/// <para>Not thread-safe.</para>
/// </remarks>
internal sealed class BuilderResources
{
    private readonly BuilderLimits _limits;
    private Tables? _tables;
    private long _pathPoints;

    /// <summary>Creates empty tables.</summary>
    /// <param name="limits">The limits that the number of resources and the number of path points are checked against (FR-DLS-017).</param>
    /// <param name="tables">The empty tables of an earlier page, from <see cref="Close"/>, or <see langword="null"/> for new ones.</param>
    internal BuilderResources(BuilderLimits limits, Tables? tables = null)
    {
        _limits = limits;
        _tables = tables;
    }

    // New ones when there are none: at the first page of a builder, and for a late sub-list builder of a built page.
    private Tables Own => _tables ??= new Tables();

    /// <summary>Gets the limits that the tables are checked against.</summary>
    internal BuilderLimits Limits => _limits;

    /// <summary>Gets a value that tells whether the page these tables belong to was built; sub-list builders of a built page cannot finish.</summary>
    internal bool IsClosed { get; private set; }

    internal int PathCount => Own.Paths.Count;

    internal int PaintCount => Own.Paints.Count;

    internal int StrokeCount => Own.Strokes.Count;

    internal int ImageCount => Own.Images.Count;

    internal int GlyphRunCount => Own.GlyphRuns.Count;

    internal int SubListCount => Own.SubLists.Count;

    internal int LinkCount => Own.Links.Count;

    internal int TagCount => Own.Tags.Count;

    internal PathId AddPath(PendingPath path)
    {
        ResourceInterner<PendingPath>.Lookup lookup = Own.Paths.Find(path);
        if (lookup.Found)
        {
            return new PathId(lookup.Index);
        }

        _limits.RequirePathPointRoom(_pathPoints, path.PointCount);
        _limits.RequireResourceRoom(Own.Paths.Count);
        PathId id = new(Own.Paths.Add(path, lookup));
        _pathPoints += path.PointCount;
        return id;
    }

    internal PaintId AddPaint(PendingPaint paint, int subListDepth)
    {
        ResourceInterner<PendingPaint>.Lookup lookup = Own.Paints.Find(paint);
        if (lookup.Found)
        {
            return new PaintId(lookup.Index);
        }

        _limits.RequireResourceRoom(Own.Paints.Count);
        int index = Own.Paints.Add(paint, lookup);
        Own.PaintDepths.Add(subListDepth);
        return new PaintId(index);
    }

    internal StrokeId AddStroke(PendingStroke stroke)
    {
        return new StrokeId(Intern(Own.Strokes, stroke));
    }

    internal ImageId AddImage(PendingImage image)
    {
        return new ImageId(Intern(Own.Images, image));
    }

    internal GlyphRunId AddGlyphRun(PendingGlyphRun glyphRun)
    {
        return new GlyphRunId(Intern(Own.GlyphRuns, glyphRun));
    }

    internal LinkId AddLink(PendingLink link)
    {
        _limits.RequireResourceRoom(Own.Links.Count);
        Own.Links.Add(link);
        return new LinkId(Own.Links.Count - 1);
    }

    internal TagId AddTag(PendingTag tag)
    {
        _limits.RequireResourceRoom(Own.Tags.Count);
        Own.Tags.Add(tag);
        return new TagId(Own.Tags.Count - 1);
    }

    /// <summary>Adds a finished sub-list with the bounds of its content in its own space (FR-DLS-016).</summary>
    internal SubListId AddSubList(PendingSubList subList, BoundsTracker.Box contentBounds)
    {
        _limits.RequireResourceRoom(Own.SubLists.Count);
        Own.SubLists.Add(subList);
        Own.SubListBounds.Add(contentBounds);
        return new SubListId(Own.SubLists.Count - 1);
    }

    /// <summary>Gets the number of commands that finished sub-lists dropped (FR-DLS-018); the page adds them to its own count.</summary>
    internal long DroppedInSubLists { get; private set; }

    /// <summary>Adds the commands that a finished sub-list, or an imported list, dropped.</summary>
    internal void AddDropped(long count)
    {
        DroppedInSubLists = count > long.MaxValue - DroppedInSubLists ? long.MaxValue : DroppedInSubLists + count;
    }

    /// <summary>Gets the content bounds of a finished sub-list in its own space; the ID must have been checked.</summary>
    internal BoundsTracker.Box BoundsOf(SubListId id)
    {
        return Own.SubListBounds[id.Index];
    }

    /// <summary>Gets the path that an ID refers to; the ID must have been checked.</summary>
    internal PendingPath PathAt(PathId id)
    {
        return Own.Paths[id.Index];
    }

    /// <summary>Gets the stroke style that an ID refers to; the ID must have been checked.</summary>
    internal PendingStroke StrokeAt(StrokeId id)
    {
        return Own.Strokes[id.Index];
    }

    /// <summary>Gets the glyph-run resource that an ID refers to; the ID must have been checked.</summary>
    internal PendingGlyphRun GlyphRunAt(GlyphRunId id)
    {
        return Own.GlyphRuns[id.Index];
    }

    /// <summary>Gets the nesting depth of a finished sub-list; the ID must have been checked.</summary>
    internal int DepthOf(SubListId id)
    {
        return Own.SubLists[id.Index].Depth;
    }

    /// <summary>Gets the depth of the sub-list that a paint refers to, or 0 when it refers to none; the ID must have been checked.</summary>
    internal int DepthOf(PaintId id)
    {
        return Own.PaintDepths[id.Index];
    }

    /// <summary>Gets the image that an ID refers to; the ID must have been checked.</summary>
    internal PendingImage ImageAt(ImageId id)
    {
        return Own.Images[id.Index];
    }

    /// <summary>Gets the paint that an ID refers to; the ID must have been checked.</summary>
    internal PendingPaint PaintAt(PaintId id)
    {
        return Own.Paints[id.Index];
    }

    /// <summary>Freezes a copy of the tables as the resources of a display list.</summary>
    internal DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag> Freeze()
    {
        return new DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag>(
            ResourceTable.Create<PathId, PendingPath>(Own.Paths.AsSpan()),
            ResourceTable.Create<PaintId, PendingPaint>(Own.Paints.AsSpan()),
            ResourceTable.Create<StrokeId, PendingStroke>(Own.Strokes.AsSpan()),
            ResourceTable.Create<ImageId, PendingImage>(Own.Images.AsSpan()),
            ResourceTable.Create<GlyphRunId, PendingGlyphRun>(Own.GlyphRuns.AsSpan()),
            ResourceTable.Create<SubListId, PendingSubList>(Own.SubLists.AsSpan()),
            ResourceTable.Create<LinkId, PendingLink>(Own.Links.AsSpan()),
            ResourceTable.Create<TagId, PendingTag>(Own.Tags.AsSpan()));
    }

    /// <summary>
    /// Marks the resources as belonging to a built page and gives the tables away. A sub-list builder of that page may still add to them, which has no effect on the next page.
    /// </summary>
    /// <returns>The tables, empty.</returns>
    internal Tables Close()
    {
        IsClosed = true;
        Tables tables = Own;
        _tables = null;
        tables.Clear();
        return tables;
    }

    /// <summary>Makes room for a number of paths and paints at once.</summary>
    /// <param name="count">The number of each that is expected; a hint.</param>
    internal void EnsureCapacity(int count)
    {
        Own.Paths.EnsureCapacity(count);
        Own.Paints.EnsureCapacity(count);
        Own.PaintDepths.EnsureCapacity(count);
    }

    // Returns the ID of a stored equal value, or stores the value when the table has room.
    private int Intern<T>(ResourceInterner<T> table, T value)
        where T : class
    {
        ResourceInterner<T>.Lookup lookup = table.Find(value);
        if (lookup.Found)
        {
            return lookup.Index;
        }

        _limits.RequireResourceRoom(table.Count);
        return table.Add(value, lookup);
    }

    /// <summary>The tables themselves, which one page after the other uses.</summary>
    internal sealed class Tables
    {
        internal ResourceInterner<PendingPath> Paths { get; } = new();

        internal ResourceInterner<PendingPaint> Paints { get; } = new();

        internal PooledBuffer<int> PaintDepths { get; } = new();

        internal ResourceInterner<PendingStroke> Strokes { get; } = new();

        internal ResourceInterner<PendingImage> Images { get; } = new();

        internal ResourceInterner<PendingGlyphRun> GlyphRuns { get; } = new();

        internal PooledBuffer<PendingSubList> SubLists { get; } = new();

        internal PooledBuffer<BoundsTracker.Box> SubListBounds { get; } = new();

        internal PooledBuffer<PendingLink> Links { get; } = new();

        internal PooledBuffer<PendingTag> Tags { get; } = new();

        internal void Clear()
        {
            Paths.Clear();
            Paints.Clear();
            PaintDepths.Clear();
            Strokes.Clear();
            Images.Clear();
            GlyphRuns.Clear();
            SubLists.Clear();
            SubListBounds.Clear();
            Links.Clear();
            Tags.Clear();
        }
    }
}
