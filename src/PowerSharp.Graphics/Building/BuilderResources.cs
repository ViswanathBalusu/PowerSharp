// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
/// counts here. IDs are assigned in order of first use, so the same call sequence always gives the same IDs. Until structural
/// interning exists (T03.02.03) one instance added twice is stored once, and two equal instances are stored twice.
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
    private readonly List<PendingPath> _paths = [];
    private readonly List<PendingPaint> _paints = [];
    private readonly List<int> _paintDepths = [];
    private readonly List<PendingStroke> _strokes = [];
    private readonly List<PendingImage> _images = [];
    private readonly List<PendingGlyphRun> _glyphRuns = [];
    private readonly List<PendingSubList> _subLists = [];
    private readonly List<PendingLink> _links = [];
    private readonly List<PendingTag> _tags = [];

    private readonly Dictionary<object, int> _pathIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, int> _paintIds = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, int> _strokeIds = new(ReferenceEqualityComparer.Instance);

    private long _pathPoints;

    /// <summary>Creates empty tables.</summary>
    /// <param name="limits">The limits that the number of resources and the number of path points are checked against (FR-DLS-017).</param>
    internal BuilderResources(BuilderLimits limits)
    {
        _limits = limits;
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
        if (_pathIds.TryGetValue(path, out int known))
        {
            return new PathId(known);
        }

        _limits.RequirePathPointRoom(_pathPoints, path.PointCount);
        PathId id = new(AddShared(_paths, _pathIds, path));
        _pathPoints += path.PointCount;
        return id;
    }

    internal PaintId AddPaint(PendingPaint paint, int subListDepth)
    {
        int before = _paints.Count;
        int index = AddShared(_paints, _paintIds, paint);
        if (index == before)
        {
            _paintDepths.Add(subListDepth);
        }

        return new PaintId(index);
    }

    internal StrokeId AddStroke(PendingStroke stroke)
    {
        return new StrokeId(AddShared(_strokes, _strokeIds, stroke));
    }

    internal ImageId AddImage(PendingImage image)
    {
        _limits.RequireResourceRoom(_images.Count);
        _images.Add(image);
        return new ImageId(_images.Count - 1);
    }

    internal GlyphRunId AddGlyphRun(PendingGlyphRun glyphRun)
    {
        _limits.RequireResourceRoom(_glyphRuns.Count);
        _glyphRuns.Add(glyphRun);
        return new GlyphRunId(_glyphRuns.Count - 1);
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

    internal SubListId AddSubList(PendingSubList subList)
    {
        _limits.RequireResourceRoom(_subLists.Count);
        _subLists.Add(subList);
        return new SubListId(_subLists.Count - 1);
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

    /// <summary>Gets the paint that an ID refers to; the ID must have been checked.</summary>
    internal PendingPaint PaintAt(PaintId id)
    {
        return _paints[id.Index];
    }

    /// <summary>Freezes a copy of the tables as the resources of a display list.</summary>
    internal DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag> Freeze()
    {
        return new DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag>(
            ResourceTable.Create<PathId, PendingPath>(CollectionsMarshal.AsSpan(_paths)),
            ResourceTable.Create<PaintId, PendingPaint>(CollectionsMarshal.AsSpan(_paints)),
            ResourceTable.Create<StrokeId, PendingStroke>(CollectionsMarshal.AsSpan(_strokes)),
            ResourceTable.Create<ImageId, PendingImage>(CollectionsMarshal.AsSpan(_images)),
            ResourceTable.Create<GlyphRunId, PendingGlyphRun>(CollectionsMarshal.AsSpan(_glyphRuns)),
            ResourceTable.Create<SubListId, PendingSubList>(CollectionsMarshal.AsSpan(_subLists)),
            ResourceTable.Create<LinkId, PendingLink>(CollectionsMarshal.AsSpan(_links)),
            ResourceTable.Create<TagId, PendingTag>(CollectionsMarshal.AsSpan(_tags)));
    }

    /// <summary>Marks the tables as belonging to a built page.</summary>
    internal void Close()
    {
        IsClosed = true;
    }

    private int AddShared<T>(List<T> table, Dictionary<object, int> ids, T value)
        where T : class
    {
        if (ids.TryGetValue(value, out int existing))
        {
            return existing;
        }

        _limits.RequireResourceRoom(table.Count);
        table.Add(value);
        ids.Add(value, table.Count - 1);
        return table.Count - 1;
    }
}
