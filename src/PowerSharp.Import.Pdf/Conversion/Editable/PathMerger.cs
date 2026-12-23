// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Document;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>Something that becomes one shape.</summary>
/// <param name="Order">The index of its mark in the list of the page, which decides the z-order.</param>
internal abstract record EditableItem(int Order)
{
    /// <summary>Gets what the document says about it.</summary>
    public GraphicsAccess Access { get; init; }

    /// <summary>Gets the form whose shapes become a group, or <see langword="null"/>.</summary>
    public FormInvocation? Form { get; init; }
}

/// <summary>A path on the slide in points that is cut by its clip already and shows the same under both fill rules.</summary>
/// <param name="Order">The index of its mark.</param>
/// <param name="Path">The path.</param>
/// <param name="Fill">What its area is painted with, or <see langword="null"/>.</param>
/// <param name="Line">Its line, or <see langword="null"/>.</param>
internal sealed record PathItem(int Order, PdfPath Path, EditablePaint? Fill, LineProperties? Line) : EditableItem(Order)
{
    /// <summary>Gets a value that tells whether something shows through it.</summary>
    public bool IsTranslucent { get; init; }
}

/// <summary>An image.</summary>
/// <param name="Order">The index of its mark.</param>
/// <param name="Mark">The mark.</param>
internal sealed record ImageItem(int Order, ImageMark Mark) : EditableItem(Order);

/// <summary>A mark that is drawn into a picture.</summary>
/// <param name="Order">The index of the mark.</param>
/// <param name="Mark">The mark.</param>
internal sealed record DrawnItem(int Order, PageMark Mark) : EditableItem(Order);

/// <summary>Text that is painted between paths, which are not joined across it. It does not become a shape.</summary>
/// <param name="Order">The index of the mark.</param>
internal sealed record TextGap(int Order) : EditableItem(Order);

/// <summary>
/// Joins paths that follow each other and look the same into one shape, as programs write a drawing in many small pieces (spec 31 FR-IMP-294). Translucent paths,
/// and areas with a line around them, are joined only while they do not overlap; other areas that overlap are united, as two areas of one shape would cancel.
/// </summary>
/// <param name="operations">Combines paths.</param>
internal sealed class PathMerger(PathOperations operations)
{
    /// <summary>The number of segments that a joined path does not exceed.</summary>
    public const int MaxSegments = 2_000;

    // Beyond this many paths only the bounds around all of them are looked at.
    private const int MaxBoxes = 256;

    private readonly List<EditableItem> _result = [];
    private readonly List<PathItem> _open = [];
    private readonly List<PdfRectangle> _boxes = [];
    private PdfRectangle _around;
    private int _segments;
    private bool _overlaps;

    /// <summary>Joins items.</summary>
    /// <param name="items">The items in painting order.</param>
    /// <returns>The items after joining, in painting order.</returns>
    public IReadOnlyList<EditableItem> Merge(IEnumerable<EditableItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _result.Clear();
        foreach (EditableItem item in items)
        {
            if (item is not PathItem path || path.Fill is { IsSolid: false })
            {
                Flush();
                if (item is not TextGap)
                {
                    _result.Add(item);
                }

                continue;
            }

            PdfRectangle box = GetBox(path);
            bool overlaps = _open.Count > 0 && Overlaps(box);
            if (_open.Count > 0 && !CanJoin(path, overlaps))
            {
                Flush();
                overlaps = false;
            }

            _around = _open.Count == 0 ? box : new PdfRectangle(Math.Min(_around.X0, box.X0), Math.Min(_around.Y0, box.Y0), Math.Max(_around.X1, box.X1), Math.Max(_around.Y1, box.Y1));
            _overlaps |= overlaps;
            _segments += path.Path.Verbs.Length;
            _open.Add(path);
            _boxes.Add(box);
        }

        Flush();
        return [.. _result];
    }

    // The bounds with the line, whose corners may reach out further than half of its width.
    private static PdfRectangle GetBox(PathItem item)
    {
        PdfRectangle bounds = item.Path.Bounds;
        double corner = item.Line?.Join is not MiterJoin { Limit: { } limit } || item.Path.Points.Length <= 2 ? 1.5
            : PathConverter.ToRectangle(item.Path) is null ? Math.Min(limit.ToFraction(), 10)
            : 1.5;
        double reach = item.Line?.Width is { } width ? width.ToPoints() / 2 * corner : 0;
        return new PdfRectangle(bounds.X0 - reach, bounds.Y0 - reach, bounds.X1 + reach, bounds.Y1 + reach);
    }

    private static bool Meets(in PdfRectangle a, in PdfRectangle b)
    {
        return a.X0 < b.X1 && b.X0 < a.X1 && a.Y0 < b.Y1 && b.Y0 < a.Y1;
    }

    private bool Overlaps(in PdfRectangle box)
    {
        if (!Meets(box, _around))
        {
            return false;
        }

        if (_boxes.Count > MaxBoxes)
        {
            return true;
        }

        foreach (PdfRectangle other in _boxes)
        {
            if (Meets(box, other))
            {
                return true;
            }
        }

        return false;
    }

    private bool CanJoin(PathItem item, bool overlaps)
    {
        PathItem last = _open[^1];
        return last.Fill == item.Fill && last.Line == item.Line && last.Access == item.Access && ReferenceEquals(last.Form, item.Form) && _segments + item.Path.Verbs.Length <= MaxSegments
            && (!overlaps || (!item.IsTranslucent && (item.Fill is null || item.Line is null)));
    }

    private void Flush()
    {
        if (_open.Count == 1)
        {
            _result.Add(_open[0]);
        }
        else if (_open.Count > 1)
        {
            if (_overlaps && _open[0].Fill is not null)
            {
                // Without a union the paths stay apart.
                if (Unite() is { } union)
                {
                    _result.Add(_open[0] with { Path = union });
                }
                else
                {
                    _result.AddRange(_open);
                }
            }
            else
            {
                _result.Add(_open[0] with { Path = Join() });
            }
        }

        _open.Clear();
        _boxes.Clear();
        _segments = 0;
        _overlaps = false;
    }

    private PdfPath Join()
    {
        ImmutableArray<PdfPathVerb>.Builder verbs = ImmutableArray.CreateBuilder<PdfPathVerb>();
        ImmutableArray<PdfPoint>.Builder points = ImmutableArray.CreateBuilder<PdfPoint>();
        foreach (PathItem item in _open)
        {
            verbs.AddRange(item.Path.Verbs);
            points.AddRange(item.Path.Points);
        }

        return new PdfPath(verbs.ToImmutable(), points.ToImmutable());
    }

    private PdfPath? Unite()
    {
        List<GraphicsPath> paths = [];
        foreach (PathItem item in _open)
        {
            if (MarkWriter.ToPath(item.Path, PdfMatrix.Identity) is not { } path)
            {
                return null;
            }

            paths.Add(path);
        }

        return operations.Union(paths) is { IsEmpty: false } union ? PathOperations.ToPdfPath(union) : null;
    }
}
