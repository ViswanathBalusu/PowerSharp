// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// One subpath of a <see cref="Path"/>, as returned by <see cref="Path.EnumerateSubpaths"/>: a view of the verbs and points
/// from one <see cref="PathVerb.MoveTo"/> up to the next one or the end of the path.
/// </summary>
/// <remarks>
/// The view does not copy; its spans refer to the path's storage. <see cref="Verbs"/> always starts with
/// <see cref="PathVerb.MoveTo"/>, so <see cref="Points"/> always has at least one point, and it ends with
/// <see cref="PathVerb.Close"/> exactly when <see cref="IsClosed"/> is true. The default value, which the enumerator never
/// returns, has empty spans.
/// </remarks>
public readonly ref struct Subpath
{
    internal Subpath(ReadOnlySpan<PathVerb> verbs, ReadOnlySpan<Vector2> points, int verbIndex, int pointIndex)
    {
        Verbs = verbs;
        Points = points;
        VerbIndex = verbIndex;
        PointIndex = pointIndex;
    }

    /// <summary>Gets the verbs of the subpath, starting with its <see cref="PathVerb.MoveTo"/>.</summary>
    public ReadOnlySpan<PathVerb> Verbs { get; }

    /// <summary>Gets the points of the subpath, starting with its start point.</summary>
    public ReadOnlySpan<Vector2> Points { get; }

    /// <summary>Gets the index in <see cref="Path.Verbs"/> of the subpath's first verb.</summary>
    public int VerbIndex { get; }

    /// <summary>Gets the index in <see cref="Path.Points"/> of the subpath's first point.</summary>
    public int PointIndex { get; }

    /// <summary>Gets the point given to the subpath's <see cref="PathVerb.MoveTo"/>.</summary>
    public Vector2 StartPoint => Points[0];

    /// <summary>Gets a value that tells whether the subpath ends with <see cref="PathVerb.Close"/>; <see langword="false"/> for the default value.</summary>
    public bool IsClosed => !Verbs.IsEmpty && Verbs[^1] == PathVerb.Close;
}
