// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.InteropServices;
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
    private readonly ResourceInterner<PendingPath> _paths;
    private readonly ResourceInterner<PendingPaint> _paints;
    private readonly List<int> _paintDepths = [];
    private readonly ResourceInterner<PendingStroke> _strokes;
    private readonly ResourceInterner<PendingImage> _images;
    private readonly ResourceInterner<PendingGlyphRun> _glyphRuns;
    private readonly List<PendingSubList> _subLists = [];
    private readonly List<BoundsTracker.Box> _subListBounds = [];
    private readonly List<PendingLink> _links = [];
    private readonly List<PendingTag> _tags = [];

    private long _pathPoints;

    /// <summary>Creates empty tables.</summary>
    /// <param name="limits">The limits that the number of resources and the number of path points are checked against (FR-DLS-017).</param>
    internal BuilderResources(BuilderLimits limits)
    {
        _limits = limits;

        // The tables are used one call at a time, so they share the two writers of canonical forms.
        var probe = new StructuralHasher();
        var stored = new StructuralHasher();
        _paths = new ResourceInterner<PendingPath>(probe, stored);
        _paints = new ResourceInterner<PendingPaint>(probe, stored);
        _strokes = new ResourceInterner<PendingStroke>(probe, stored);
        _images = new ResourceInterner<PendingImage>(probe, stored);
        _glyphRuns = new ResourceInterner<PendingGlyphRun>(probe, stored);
    }

    /// <summary>Gets the limits that the tables are checked against.</summary>
    internal BuilderLimits Limits => _limits;

    /// <summary>Gets a value that tells whether the page these tables belong to was built; sub-list builders of a built page cannot finish.</summary>
    internal bool IsClosed { get; private set; }

    internal int PathCount => _paths.Count;

    internal int PaintCount => _paints.Count;

    internal int StrokeCount => _strokes.Count;

    internal int ImageCount => _images.Count;

    internal int GlyphRunCount => _glyphRuns.Count;

    internal int SubListCount => _subLists.Count;

    internal int LinkCount => _links.Count;

    internal int TagCount => _tags.Count;

    internal PathId AddPath(PendingPath path)
    {
        ResourceInterner<PendingPath>.Lookup lookup = _paths.Find(path);
        if (lookup.Found)
        {
            return new PathId(lookup.Index);
        }

        _limits.RequirePathPointRoom(_pathPoints, path.PointCount);
        _limits.RequireResourceRoom(_paths.Count);
        PathId id = new(_paths.Add(path, lookup));
        _pathPoints += path.PointCount;
        return id;
    }

    internal PaintId AddPaint(PendingPaint paint, int subListDepth)
    {
        ResourceInterner<PendingPaint>.Lookup lookup = _paints.Find(paint);
        if (lookup.Found)
        {
            return new PaintId(lookup.Index);
        }

        _limits.RequireResourceRoom(_paints.Count);
        int index = _paints.Add(paint, lookup);
        _paintDepths.Add(subListDepth);
        return new PaintId(index);
    }

    internal StrokeId AddStroke(PendingStroke stroke)
    {
        return new StrokeId(Intern(_strokes, stroke));
    }

    internal ImageId AddImage(PendingImage image)
    {
        return new ImageId(Intern(_images, image));
    }

    internal GlyphRunId AddGlyphRun(PendingGlyphRun glyphRun)
    {
        return new GlyphRunId(Intern(_glyphRuns, glyphRun));
    }

    internal LinkId AddLink(PendingLink link)
    {
        _limits.RequireResourceRoom(_links.Count);
        _links.Add(link);
        return new LinkId(_links.Count - 1);
    }

    internal TagId AddTag(PendingTag tag)
    {
        _limits.RequireResourceRoom(_tags.Count);
        _tags.Add(tag);
        return new TagId(_tags.Count - 1);
    }

    /// <summary>Adds a finished sub-list with the bounds of its content in its own space (FR-DLS-016).</summary>
    internal SubListId AddSubList(PendingSubList subList, BoundsTracker.Box contentBounds)
    {
        _limits.RequireResourceRoom(_subLists.Count);
        _subLists.Add(subList);
        _subListBounds.Add(contentBounds);
        return new SubListId(_subLists.Count - 1);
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
        return _subListBounds[id.Index];
    }

    /// <summary>Gets the path that an ID refers to; the ID must have been checked.</summary>
    internal PendingPath PathAt(PathId id)
    {
        return _paths[id.Index];
    }

    /// <summary>Gets the stroke style that an ID refers to; the ID must have been checked.</summary>
    internal PendingStroke StrokeAt(StrokeId id)
    {
        return _strokes[id.Index];
    }

    /// <summary>Gets the glyph-run resource that an ID refers to; the ID must have been checked.</summary>
    internal PendingGlyphRun GlyphRunAt(GlyphRunId id)
    {
        return _glyphRuns[id.Index];
    }

    /// <summary>Gets the nesting depth of a finished sub-list; the ID must have been checked.</summary>
    internal int DepthOf(SubListId id)
    {
        return _subLists[id.Index].Depth;
    }

    /// <summary>Gets the depth of the sub-list that a paint refers to, or 0 when it refers to none; the ID must have been checked.</summary>
    internal int DepthOf(PaintId id)
    {
        return _paintDepths[id.Index];
    }

    /// <summary>Gets the image that an ID refers to; the ID must have been checked.</summary>
    internal PendingImage ImageAt(ImageId id)
    {
        return _images[id.Index];
    }

    /// <summary>Gets the paint that an ID refers to; the ID must have been checked.</summary>
    internal PendingPaint PaintAt(PaintId id)
    {
        return _paints[id.Index];
    }

    /// <summary>Freezes a copy of the tables as the resources of a display list.</summary>
    internal DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag> Freeze()
    {
        return new DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag>(
            ResourceTable.Create<PathId, PendingPath>(_paths.AsSpan()),
            ResourceTable.Create<PaintId, PendingPaint>(_paints.AsSpan()),
            ResourceTable.Create<StrokeId, PendingStroke>(_strokes.AsSpan()),
            ResourceTable.Create<ImageId, PendingImage>(_images.AsSpan()),
            ResourceTable.Create<GlyphRunId, PendingGlyphRun>(_glyphRuns.AsSpan()),
            ResourceTable.Create<SubListId, PendingSubList>(CollectionsMarshal.AsSpan(_subLists)),
            ResourceTable.Create<LinkId, PendingLink>(CollectionsMarshal.AsSpan(_links)),
            ResourceTable.Create<TagId, PendingTag>(CollectionsMarshal.AsSpan(_tags)));
    }

    /// <summary>Marks the tables as belonging to a built page.</summary>
    internal void Close()
    {
        IsClosed = true;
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
}
