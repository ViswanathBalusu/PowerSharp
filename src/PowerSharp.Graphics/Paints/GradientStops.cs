// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints;

/// <summary>One color stop of a gradient: a position along the gradient and the straight-alpha color there (spec 03 section 4.3).</summary>
/// <remarks>
/// The type is a plain carrier and does not validate; <see cref="GradientStops.Create(ReadOnlySpan{GradientStop})"/> checks and
/// normalizes. Its properties are declared without <see langword="init"/> accessors, so a stop cannot change after it is created.
/// </remarks>
/// <param name="Offset">The position along the gradient; after normalization it lies in [0, 1].</param>
/// <param name="Color">The color of the stop, with straight alpha.</param>
public readonly record struct GradientStop(float Offset, ColorF Color)
{
    /// <summary>Gets the position along the gradient; after normalization it lies in [0, 1].</summary>
    public float Offset { get; } = Offset;

    /// <summary>Gets the color of the stop, with straight alpha.</summary>
    public ColorF Color { get; } = Color;
}

/// <summary>
/// The normalized, immutable stops of a gradient (spec 03 section 4.3, FR-DLS-031): at least one stop, with offsets in
/// [0, 1] in non-decreasing order.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create(ReadOnlySpan{GradientStop})"/> clamps every offset to [0, 1] (so offsets of <c>-0.5</c> and <c>-3</c> both
/// become 0, and <c>+Infinity</c> becomes 1), then sorts the stops by offset with a stable sort: stops with equal offsets keep
/// the order in which they were given, which is how a hard stop (two stops at one offset) is expressed. A list that is already
/// in order is copied unchanged. The result owns a private copy, so the caller can reuse its array.
/// </para>
/// <para>
/// A single stop is a solid color: <see cref="IsSolid"/> is <see langword="true"/> and evaluators return that color everywhere,
/// whatever the extend mode. Stops that coincide after normalization compare equal, so paints built from equivalent stop
/// lists are equal.
/// </para>
/// </remarks>
public sealed class GradientStops : IEquatable<GradientStops>
{
    private readonly GradientStop[] _stops;

    // The caller hands over a normalized array that nothing else refers to.
    private GradientStops(GradientStop[] stops)
    {
        _stops = stops;
    }

    /// <summary>Gets the number of stops; it is at least 1.</summary>
    public int Count => _stops.Length;

    /// <summary>Gets a value that tells whether there is a single stop, so that the gradient is the solid color of that stop.</summary>
    public bool IsSolid => _stops.Length == 1;

    /// <summary>Gets the stop at a position of the normalized order.</summary>
    /// <param name="index">The zero-based position, 0 to <see cref="Count"/> - 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public GradientStop this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _stops.Length);
            return _stops[index];
        }
    }

    /// <summary>Creates the stops of a gradient: clamps the offsets to [0, 1] and stable-sorts them by offset.</summary>
    /// <param name="stops">The stops in any order; at least one.</param>
    /// <returns>The normalized stops.</returns>
    /// <exception cref="ArgumentException"><paramref name="stops"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An offset is NaN, or a color component is NaN or infinite.</exception>
    public static GradientStops Create(ReadOnlySpan<GradientStop> stops)
    {
        if (stops.IsEmpty)
        {
            throw new ArgumentException("A gradient needs at least one stop.", nameof(stops));
        }

        var normalized = new GradientStop[stops.Length];
        bool sorted = true;
        for (int i = 0; i < stops.Length; i++)
        {
            GradientStop stop = stops[i];
            if (float.IsNaN(stop.Offset))
            {
                throw new ArgumentOutOfRangeException(nameof(stops), string.Create(CultureInfo.InvariantCulture, $"The offset of stop {i} is NaN."));
            }

            if (!(float.IsFinite(stop.Color.R) && float.IsFinite(stop.Color.G) && float.IsFinite(stop.Color.B) && float.IsFinite(stop.Color.A)))
            {
                throw new ArgumentOutOfRangeException(nameof(stops), string.Create(CultureInfo.InvariantCulture, $"The color of stop {i} has a NaN or infinite component."));
            }

            // The comparisons also turn -0 into +0, so that equal stops have equal bit patterns.
            float offset = stop.Offset <= 0f ? 0f : (stop.Offset >= 1f ? 1f : stop.Offset);
            normalized[i] = new GradientStop(offset, stop.Color);
            if (i > 0 && offset < normalized[i - 1].Offset)
            {
                sorted = false;
            }
        }

        if (!sorted)
        {
            StableSortByOffset(normalized);
        }

        return new GradientStops(normalized);
    }

    /// <summary>Creates the stops of a solid color: a single stop at offset 0.</summary>
    /// <param name="color">The color.</param>
    /// <returns>Stops for which <see cref="IsSolid"/> is <see langword="true"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A component of <paramref name="color"/> is NaN or infinite.</exception>
    public static GradientStops Solid(ColorF color)
    {
        return Create([new GradientStop(0f, color)]);
    }

    /// <summary>Gets the stops in normalized order as a read-only view of the private storage; enumerating it does not allocate.</summary>
    /// <returns>A span over all stops.</returns>
    public ReadOnlySpan<GradientStop> AsSpan()
    {
        return _stops;
    }

    /// <summary>Tells whether two lists have the same stops in the same order.</summary>
    /// <param name="other">The stops to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="other"/> is not <see langword="null"/> and every stop is equal.</returns>
    public bool Equals(GradientStops? other)
    {
        return other is not null && (ReferenceEquals(this, other) || _stops.AsSpan().SequenceEqual(other._stops));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is GradientStops other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(_stops.Length);
        foreach (GradientStop stop in _stops)
        {
            hash.Add(stop);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the stops with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>[0: (1, 0, 0, 1), 1: (0, 0, 1, 1)]</c>.</returns>
    public override string ToString()
    {
        var text = new StringBuilder("[");
        for (int i = 0; i < _stops.Length; i++)
        {
            if (i > 0)
            {
                text.Append(", ");
            }

            text.Append(string.Create(CultureInfo.InvariantCulture, $"{_stops[i].Offset}: ")).Append(PaintChecks.Format(_stops[i].Color));
        }

        return text.Append(']').ToString();
    }

    // The sort key is the offset and then the input position, which is a total order, so the result does not depend on the
    // algorithm and equal offsets keep their input order.
    private static void StableSortByOffset(GradientStop[] stops)
    {
        var entries = new Entry[stops.Length];
        for (int i = 0; i < stops.Length; i++)
        {
            entries[i] = new Entry(stops[i], i);
        }

        Array.Sort(entries, static (a, b) =>
        {
            int byOffset = a.Stop.Offset.CompareTo(b.Stop.Offset);
            return byOffset != 0 ? byOffset : a.Position.CompareTo(b.Position);
        });

        for (int i = 0; i < stops.Length; i++)
        {
            stops[i] = entries[i].Stop;
        }
    }

    private readonly record struct Entry(GradientStop Stop, int Position);
}
