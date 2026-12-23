// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>The parts of a path.</summary>
internal enum PdfPathVerb : byte
{
    /// <summary>Begins a subpath at one point.</summary>
    Move = 0,

    /// <summary>A line to one point.</summary>
    Line,

    /// <summary>A Bézier curve: two control points and the end point.</summary>
    Cubic,

    /// <summary>A line back to the start of the subpath, without a point.</summary>
    Close,
}

/// <summary>An immutable path in page space.</summary>
internal sealed class PdfPath
{
    /// <summary>Initializes a path.</summary>
    /// <param name="verbs">The parts.</param>
    /// <param name="points">Their points.</param>
    public PdfPath(ImmutableArray<PdfPathVerb> verbs, ImmutableArray<PdfPoint> points)
    {
        Verbs = verbs;
        Points = points;
        Bounds = points.IsEmpty ? default : PdfRectangle.Around(points.AsSpan());
    }

    /// <summary>Gets the path without parts.</summary>
    public static PdfPath Empty { get; } = new([], []);

    /// <summary>Gets the parts.</summary>
    public ImmutableArray<PdfPathVerb> Verbs { get; }

    /// <summary>Gets the points of the parts.</summary>
    public ImmutableArray<PdfPoint> Points { get; }

    /// <summary>Gets the bounds of the points, control points included.</summary>
    public PdfRectangle Bounds { get; }

    /// <summary>Makes the path of a rectangle.</summary>
    /// <param name="rectangle">The rectangle in user space.</param>
    /// <param name="matrix">The matrix from user space to page space.</param>
    /// <returns>The path.</returns>
    public static PdfPath FromRectangle(in PdfRectangle rectangle, in PdfMatrix matrix)
    {
        var builder = new PathBuilder();
        builder.Rectangle(matrix, rectangle.X0, rectangle.Y0, rectangle.Width, rectangle.Height);
        return builder.Build();
    }
}

/// <summary>Builds the current path of the interpreter (ISO 32000-2 section 8.5.2, spec 31 FR-IMP-125). Points are transformed when they are added.</summary>
internal sealed class PathBuilder
{
    private readonly List<PdfPathVerb> _verbs = [];
    private readonly List<PdfPoint> _points = [];
    private PdfPoint _start;
    private PdfPoint _current;
    private bool _hasCurrent;
    private bool _isFinite = true;

    /// <summary>Gets a value that tells whether every point is a finite number. A path that is not cannot be painted.</summary>
    public bool IsFinite => _isFinite;

    /// <summary>Begins a subpath, <c>m</c>.</summary>
    /// <param name="matrix">The matrix to page space.</param>
    /// <param name="x">The x-coordinate.</param>
    /// <param name="y">The y-coordinate.</param>
    public void MoveTo(in PdfMatrix matrix, double x, double y)
    {
        Begin(matrix.Transform(x, y));
    }

    /// <summary>Adds a line, <c>l</c>.</summary>
    /// <param name="matrix">The matrix to page space.</param>
    /// <param name="x">The x-coordinate.</param>
    /// <param name="y">The y-coordinate.</param>
    /// <returns><see langword="false"/> when there was no current point, so that the line became the start of a subpath.</returns>
    public bool LineTo(in PdfMatrix matrix, double x, double y)
    {
        if (!_hasCurrent)
        {
            MoveTo(matrix, x, y);
            return false;
        }

        Continue(PdfPathVerb.Line);
        Add(matrix.Transform(x, y));
        return true;
    }

    /// <summary>Adds a curve, <c>c</c>.</summary>
    /// <param name="matrix">The matrix to page space.</param>
    /// <param name="first">The first control point in user space, or <see langword="null"/> for the current point (<c>v</c>).</param>
    /// <param name="second">The second control point in user space.</param>
    /// <param name="end">The end point in user space.</param>
    /// <returns><see langword="false"/> when there was no current point, so that the curve starts at its first control point.</returns>
    public bool CurveTo(in PdfMatrix matrix, PdfPoint? first, PdfPoint second, PdfPoint end)
    {
        bool hadCurrent = _hasCurrent;
        if (!hadCurrent)
        {
            Begin(matrix.Transform(first ?? second));
        }

        PdfPoint control = first is { } point ? matrix.Transform(point) : _current;
        Continue(PdfPathVerb.Cubic);
        Add(control);
        Add(matrix.Transform(second));
        Add(matrix.Transform(end));
        return hadCurrent;
    }

    /// <summary>Adds a closed rectangle, <c>re</c>.</summary>
    /// <param name="matrix">The matrix to page space.</param>
    /// <param name="x">The x-coordinate of a corner.</param>
    /// <param name="y">The y-coordinate of the corner.</param>
    /// <param name="width">The width, which may be negative.</param>
    /// <param name="height">The height, which may be negative.</param>
    public void Rectangle(in PdfMatrix matrix, double x, double y, double width, double height)
    {
        MoveTo(matrix, x, y);
        _ = LineTo(matrix, x + width, y);
        _ = LineTo(matrix, x + width, y + height);
        _ = LineTo(matrix, x, y + height);
        _ = Close();
    }

    /// <summary>Closes the subpath, <c>h</c>. The current point is its start then.</summary>
    /// <returns><see langword="false"/> when there is no current point.</returns>
    public bool Close()
    {
        if (!_hasCurrent)
        {
            return false;
        }

        if (_verbs[^1] != PdfPathVerb.Close)
        {
            _verbs.Add(PdfPathVerb.Close);
            _current = _start;
        }

        return true;
    }

    /// <summary>Finishes the path and starts an empty one. A subpath that is only a point is left out.</summary>
    /// <returns>The path; empty when nothing was added.</returns>
    public PdfPath Build()
    {
        DropPoint();
        PdfPath path = _verbs.Count == 0 ? PdfPath.Empty : new PdfPath([.. _verbs], [.. _points]);
        _verbs.Clear();
        _points.Clear();
        _hasCurrent = false;
        _isFinite = true;
        return path;
    }

    private void Begin(PdfPoint point)
    {
        DropPoint();
        _verbs.Add(PdfPathVerb.Move);
        Add(point);
        _start = point;
        _hasCurrent = true;
    }

    // A move that is followed by another one, or by the end, has no effect.
    private void DropPoint()
    {
        if (_verbs.Count > 0 && _verbs[^1] == PdfPathVerb.Move)
        {
            _verbs.RemoveAt(_verbs.Count - 1);
            _points.RemoveAt(_points.Count - 1);
        }
    }

    private void Continue(PdfPathVerb verb)
    {
        if (_verbs[^1] == PdfPathVerb.Close)
        {
            // Section 8.5.2.1: what follows a closed subpath begins a new one at the same start.
            Begin(_start);
        }

        _verbs.Add(verb);
    }

    private void Add(PdfPoint point)
    {
        _isFinite &= double.IsFinite(point.X) && double.IsFinite(point.Y);
        _points.Add(point);
        _current = point;
    }
}
