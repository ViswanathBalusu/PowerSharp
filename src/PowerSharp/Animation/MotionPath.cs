// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace PowerSharp.Animation;

/// <summary>
/// The motion path of a <c>p:animMotion</c> behavior (<c>@path</c>, spec 20 sections 4.12 and 6.8, FR-ANI-230, FR-ANI-231,
/// FR-ANI-450): an immutable list of <see cref="MotionPathSegment"/> values that mirrors the path string grammar, with coordinates
/// in fractions of the slide width and height.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Parse(string)"/> and <see cref="ToString"/> round-trip: a path that was parsed formats back to the text it was parsed
/// from, however that text spells its numbers and separators (<see cref="RawText"/>); a path that was built in code formats to the
/// canonical form, which has the invariant culture, the shortest digits that round-trip a <see cref="double"/> and single spaces,
/// for example <c>M 0 0 L 0.25 0 E</c>. <see cref="ToCanonicalString"/> gives the canonical form of any path.
/// </para>
/// <para>
/// Paths are equal when their segments are equal; the spelling of the text they were parsed from does not matter. A path is never
/// empty. Reading a path that is not valid, or has more points than the limit, is reported by the reader of the file with PS2005
/// (FR-ANI-450) and the behavior keeps the raw text; it is not an exception of the load.
/// </para>
/// </remarks>
public sealed partial class MotionPath : IEquatable<MotionPath>
{
    /// <summary>The default limit of the number of points of a path, 10,000 (FR-ANI-800).</summary>
    public const int DefaultMaxPoints = 10_000;

    private readonly MotionPathSegment[] _segments;

    /// <summary>Initializes a path from segments that are already checked.</summary>
    /// <param name="segments">The segments, which the path keeps.</param>
    /// <param name="rawText">The text the path was parsed from, or <see langword="null"/> for a path that was built.</param>
    private MotionPath(MotionPathSegment[] segments, string? rawText)
    {
        _segments = segments;
        Segments = new ReadOnlyCollection<MotionPathSegment>(segments);
        RawText = rawText;
        int count = 0;
        foreach (MotionPathSegment segment in segments)
        {
            count += segment.Points.Count;
        }

        PointCount = count;
    }

    /// <summary>Gets the segments in order. The list is never empty.</summary>
    public IReadOnlyList<MotionPathSegment> Segments { get; }

    /// <summary>Gets the total number of points of all segments.</summary>
    public int PointCount { get; }

    /// <summary>Gets the exact text that the path was parsed from, or <see langword="null"/> for a path that was built from segments.</summary>
    public string? RawText { get; }

    /// <summary>Creates a path from segments.</summary>
    /// <param name="segments">The segments, in order.</param>
    /// <returns>The path, whose text is the canonical form.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="segments"/> is <see langword="null"/> or has a <see langword="null"/> segment.</exception>
    /// <exception cref="ArgumentException"><paramref name="segments"/> is empty.</exception>
    public static MotionPath Create(IEnumerable<MotionPathSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        MotionPathSegment[] array = [.. segments];
        if (array.Length == 0)
        {
            throw new ArgumentException("A motion path needs at least one segment.", nameof(segments));
        }

        foreach (MotionPathSegment segment in array)
        {
            ArgumentNullException.ThrowIfNull(segment, nameof(segments));
        }

        return new MotionPath(array, null);
    }

    /// <summary>Parses the path string of a <c>p:animMotion</c> behavior with the default limit of points.</summary>
    /// <param name="text">The path text, for example <c>M 0 0 L 0.25 0 E</c>.</param>
    /// <returns>The path, which formats back to <paramref name="text"/> with <see cref="ToString"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not a path or has more than <see cref="DefaultMaxPoints"/> points; the message names the position.</exception>
    public static MotionPath Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (MotionPathParser.TryParse(text, DefaultMaxPoints, out MotionPath? path, out MotionPathParseError error))
        {
            return path;
        }

        throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"The motion path is not valid at position {error.Position}: {error.Message}"));
    }

    /// <summary>Tries to parse the path string of a <c>p:animMotion</c> behavior with the default limit of points.</summary>
    /// <param name="text">The path text.</param>
    /// <param name="path">The path, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a path with at most <see cref="DefaultMaxPoints"/> points.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out MotionPath? path)
    {
        return TryParse(text, DefaultMaxPoints, out path, out _);
    }

    /// <summary>Tries to parse the path string of a <c>p:animMotion</c> behavior.</summary>
    /// <param name="text">The path text.</param>
    /// <param name="maxPoints">The largest number of points the path may have; a path with more is rejected (FR-ANI-450).</param>
    /// <param name="path">The path, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <param name="error">The position and the reason of the failure, or the default value when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is a path within the limit.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPoints"/> is negative.</exception>
    public static bool TryParse([NotNullWhen(true)] string? text, int maxPoints, [NotNullWhen(true)] out MotionPath? path, out MotionPathParseError error)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxPoints);
        if (text is null)
        {
            path = null;
            error = new MotionPathParseError(0, "The motion path text is missing.", false);
            return false;
        }

        return MotionPathParser.TryParse(text, maxPoints, out path, out error);
    }

    /// <summary>Returns whether another path has equal segments, whatever the text they were parsed from.</summary>
    /// <param name="other">The other path.</param>
    /// <returns><see langword="true"/> when the paths are equal.</returns>
    public bool Equals(MotionPath? other)
    {
        return other is not null && _segments.AsSpan().SequenceEqual(other._segments);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as MotionPath);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (MotionPathSegment segment in _segments)
        {
            hash.Add(segment);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns the text that is written to the file: <see cref="RawText"/> for a parsed path, the canonical form for a built one.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return RawText ?? ToCanonicalString();
    }

    /// <summary>Returns the canonical form of the path: every command spelled out, numbers with the shortest digits that round-trip, separated by single spaces.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public string ToCanonicalString()
    {
        var builder = new StringBuilder();
        foreach (MotionPathSegment segment in _segments)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            segment.AppendCanonical(builder);
        }

        return builder.ToString();
    }

    /// <summary>Creates a parsed path, which formats back to <paramref name="rawText"/>.</summary>
    /// <param name="segments">The segments, which the path keeps; not empty.</param>
    /// <param name="rawText">The text that was parsed.</param>
    /// <returns>The path.</returns>
    internal static MotionPath FromParsed(MotionPathSegment[] segments, string rawText)
    {
        return new MotionPath(segments, rawText);
    }
}
