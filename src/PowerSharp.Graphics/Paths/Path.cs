// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// An immutable path: a sequence of <see cref="PathVerb"/> values and the <see cref="Vector2"/> points they consume, in page
/// points or in the user space of the command that draws it (spec 03 section 4.2, FR-DLS-020, IR-DLS-001, IR-DLS-008).
/// </summary>
/// <remarks>
/// <para>
/// Paths are created with <see cref="PathBuilder"/>, which keeps them in one canonical form: a non-empty path starts with
/// <see cref="PathVerb.MoveTo"/>, every subpath starts with exactly one <see cref="PathVerb.MoveTo"/>, a
/// <see cref="PathVerb.Close"/> is followed by a <see cref="PathVerb.MoveTo"/> or ends the path, the path does not end with a
/// <see cref="PathVerb.MoveTo"/>, and every point is finite. Zero-length subpaths (a <see cref="PathVerb.MoveTo"/> followed by
/// <see cref="PathVerb.Close"/>, or segments that do not move) are kept because stroking draws caps for them (FR-DLS-022).
/// </para>
/// <para>
/// Storage is compact: one byte per verb and one <see cref="Vector2"/> per point, held in private arrays that nothing else
/// references. A path never changes after construction, so it can be shared between display lists and read from any number
/// of threads at once (IR-DLS-006). Each path has a slot for its bounds that is filled the first time they are asked for; the
/// cache is not observable state, because the bounds are a deterministic function of the points.
/// </para>
/// <para>
/// Equality is structural and exact: two paths are equal when their verbs are equal and their points have identical bit
/// patterns, so <c>0f</c> and <c>-0f</c> differ. This is the comparison that resource interning uses (FR-DLS-011).
/// </para>
/// </remarks>
public sealed class Path : IEquatable<Path>
{
    private static readonly Func<Path, RectangleF> s_computeBounds = PathBounds.Compute;

    private readonly PathVerb[] _verbs;
    private readonly Vector2[] _points;
    private readonly BoundsSlot _bounds = new();

    // The caller hands over ownership of both arrays, which must already be in canonical form (see PathBuilder.ToPath).
    internal Path(PathVerb[] verbs, Vector2[] points, int subpathCount)
    {
        _verbs = verbs;
        _points = points;
        SubpathCount = subpathCount;
    }

    /// <summary>Gets the path without verbs or points.</summary>
    public static Path Empty { get; } = new Path([], [], 0);

    /// <summary>Gets the verbs of the path in drawing order.</summary>
    public ReadOnlySpan<PathVerb> Verbs => _verbs;

    /// <summary>Gets the points of the path in drawing order; each verb consumes <see cref="PathVerbExtensions.PointCount(PathVerb)"/> of them.</summary>
    public ReadOnlySpan<Vector2> Points => _points;

    /// <summary>Gets the number of verbs.</summary>
    public int VerbCount => _verbs.Length;

    /// <summary>Gets the number of points.</summary>
    public int PointCount => _points.Length;

    /// <summary>Gets the number of subpaths, which is the number of <see cref="PathVerb.MoveTo"/> verbs.</summary>
    public int SubpathCount { get; }

    /// <summary>Gets a value that tells whether the path has no verbs; filling or stroking it draws nothing.</summary>
    public bool IsEmpty => _verbs.Length == 0;

    /// <summary>
    /// Gets the tight bounds of the path geometry, from its end points and the extrema of its curves (FR-DLS-025); the empty path
    /// has the default rectangle. The value is computed on first use and cached, so reading it from several threads is safe
    /// and costs nothing after the first call. Stroke width is not included.
    /// </summary>
    public RectangleF Bounds => GetOrComputeBounds(s_computeBounds);

    /// <summary>Tells whether two Path instances are structurally equal; see <see cref="Equals(Path)"/>.</summary>
    /// <param name="left">The first path, or <see langword="null"/>.</param>
    /// <param name="right">The second path, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are structurally equal.</returns>
    public static bool operator ==(Path? left, Path? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two Path instances differ structurally; see <see cref="Equals(Path)"/>.</summary>
    /// <param name="left">The first path, or <see langword="null"/>.</param>
    /// <param name="right">The second path, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not structurally equal.</returns>
    public static bool operator !=(Path? left, Path? right)
    {
        return !(left == right);
    }

    /// <summary>Enumerates the subpaths in drawing order without allocating.</summary>
    /// <returns>An enumerator usable with <see langword="foreach"/>; each <see cref="Subpath"/> starts with its <see cref="PathVerb.MoveTo"/>.</returns>
    public SubpathEnumerator EnumerateSubpaths()
    {
        return new SubpathEnumerator(_verbs, _points);
    }

    /// <summary>Tells whether another path has the same verbs and bit-identical points.</summary>
    /// <param name="other">The path to compare with.</param>
    /// <returns><see langword="true"/> when the paths are structurally equal.</returns>
    public bool Equals(Path? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return other is not null
            && MemoryMarshal.AsBytes(_verbs.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(other._verbs.AsSpan()))
            && MemoryMarshal.AsBytes(_points.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(other._points.AsSpan()));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as Path);
    }

    /// <summary>Returns a hash code over the verbs and the bit patterns of the points, consistent with <see cref="Equals(Path)"/>.</summary>
    /// <returns>The hash code. Like every <see cref="HashCode"/> value it differs between processes; resource interning uses its own stable hash.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.AddBytes(MemoryMarshal.AsBytes(_verbs.AsSpan()));
        hash.AddBytes(MemoryMarshal.AsBytes(_points.AsSpan()));
        return hash.ToHashCode();
    }

    /// <summary>Formats the path as SVG-like path data with the invariant culture, for diagnostics.</summary>
    /// <returns>Text such as <c>M 0 0 L 10 0 Q 10 5 5 5 C 0 5 0 2 0 0 Z</c>; the empty path gives an empty string.</returns>
    /// <remarks>Coordinates use the shortest text that round-trips. The debug serialization of spec 03 section 9 is defined separately.</remarks>
    public override string ToString()
    {
        var text = new StringBuilder();
        int point = 0;
        foreach (PathVerb verb in _verbs)
        {
            if (text.Length != 0)
            {
                text.Append(' ');
            }

            text.Append(verb switch
            {
                PathVerb.MoveTo => 'M',
                PathVerb.LineTo => 'L',
                PathVerb.QuadTo => 'Q',
                PathVerb.CubicTo => 'C',
                _ => 'Z',
            });

            int count = verb.PointCount();
            for (int i = 0; i < count; i++)
            {
                Vector2 p = _points[point++];
                text.Append(' ').Append(p.X.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(p.Y.ToString(CultureInfo.InvariantCulture));
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Gets the bounds from the path's cache, computing and storing them on first use. Concurrent first calls may each
    /// compute; they store identical values because <paramref name="compute"/> must be a deterministic function of the path.
    /// </summary>
    /// <param name="compute">Computes the bounds of the path (the tight bounds of T03.03.04).</param>
    /// <returns>The cached or newly computed bounds.</returns>
    internal RectangleF GetOrComputeBounds(Func<Path, RectangleF> compute)
    {
        if (_bounds.TryGet(out RectangleF bounds))
        {
            return bounds;
        }

        bounds = compute(this);
        _bounds.Store(bounds);
        return bounds;
    }

    // The lazily filled bounds cache. The value is written before the flag (a volatile, releasing write), and read after the
    // flag (a volatile, acquiring read), so a reader that sees the flag sees a complete value. Racing writers store the same
    // bits, so an interleaving of their writes still yields that value.
    private sealed class BoundsSlot
    {
        private RectangleF _value;
        private volatile bool _hasValue;

        public bool TryGet(out RectangleF value)
        {
            if (_hasValue)
            {
                value = _value;
                return true;
            }

            value = default;
            return false;
        }

        public void Store(RectangleF value)
        {
            _value = value;
            _hasValue = true;
        }
    }
}
