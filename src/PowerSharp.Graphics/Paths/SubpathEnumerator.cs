// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Enumerates the subpaths of a <see cref="Path"/> in drawing order without allocating; returned by
/// <see cref="Path.EnumerateSubpaths"/> and usable directly with <see langword="foreach"/>.
/// </summary>
public ref struct SubpathEnumerator
{
    private readonly ReadOnlySpan<PathVerb> _verbs;
    private readonly ReadOnlySpan<Vector2> _points;
    private int _nextVerb;
    private int _nextPoint;
    private Subpath _current;

    internal SubpathEnumerator(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points)
    {
        _verbs = verbs;
        _points = points;
        _nextVerb = 0;
        _nextPoint = 0;
        _current = default;
    }

    /// <summary>Gets the subpath at the current position; valid after <see cref="MoveNext"/> returned <see langword="true"/>.</summary>
    public readonly Subpath Current => _current;

    /// <summary>Returns this enumerator, so that the result of <see cref="Path.EnumerateSubpaths"/> works with <see langword="foreach"/>.</summary>
    /// <returns>A copy of this enumerator at its current position.</returns>
    public readonly SubpathEnumerator GetEnumerator()
    {
        return this;
    }

    /// <summary>Advances to the next subpath.</summary>
    /// <returns><see langword="true"/> when there is another subpath; <see langword="false"/> at the end of the path.</returns>
    public bool MoveNext()
    {
        int verbStart = _nextVerb;
        if (verbStart >= _verbs.Length)
        {
            return false;
        }

        // Canonical paths start every subpath with exactly one MoveTo, so a subpath runs up to the next MoveTo.
        int pointStart = _nextPoint;
        int verb = verbStart;
        int point = pointStart;
        do
        {
            point += _verbs[verb].PointCount();
            verb++;
        }
        while (verb < _verbs.Length && _verbs[verb] != PathVerb.MoveTo);

        _current = new Subpath(_verbs[verbStart..verb], _points[pointStart..point], verbStart, pointStart);
        _nextVerb = verb;
        _nextPoint = point;
        return true;
    }
}
