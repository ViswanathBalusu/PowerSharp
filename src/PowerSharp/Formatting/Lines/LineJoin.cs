// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

// The join records of spec 10 section 3.3 (FR-FMT-095, SR-FMT-053). The three kinds of the EG_LineJoinProperties choice are a
// closed hierarchy: the base constructor is not accessible outside the assembly. A declared join that is null means "inherit"
// and is never represented by a record. The records are immutable and carry value equality.

/// <summary>
/// How two segments of a line are joined: <see cref="RoundJoin"/> (<c>a:round</c>), <see cref="BevelJoin"/> (<c>a:bevel</c>) or
/// <see cref="MiterJoin"/> (<c>a:miter</c>). A <see langword="null"/> declared join means "inherit" and is never a
/// <see cref="LineJoin"/>.
/// </summary>
/// <remarks>Maps to EG_LineJoinProperties (<c>a:round</c>, <c>a:bevel</c>, <c>a:miter</c>) (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
[ModelHierarchy]
public abstract record LineJoin
{
    private protected LineJoin()
    {
    }

    /// <summary>Gets the shared round join (<c>a:round</c>).</summary>
    /// <remarks>Part of the mapping of EG_LineJoinProperties (<c>a:round</c>, <c>a:bevel</c>, <c>a:miter</c>) (ECMA-376 Part 1).</remarks>
    public static RoundJoin Round => RoundJoin.Shared;

    /// <summary>Gets the shared bevel join (<c>a:bevel</c>).</summary>
    /// <remarks>Part of the mapping of EG_LineJoinProperties (<c>a:round</c>, <c>a:bevel</c>, <c>a:miter</c>) (ECMA-376 Part 1).</remarks>
    public static BevelJoin Bevel => BevelJoin.Shared;

    /// <summary>Creates a miter join (<c>a:miter</c>).</summary>
    /// <param name="limit">The miter limit as a ratio (<c>lim</c>, 100,000 units are a factor of 1), or <see langword="null"/> to declare none.</param>
    /// <returns>A miter join with <paramref name="limit"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative.</exception>
    /// <remarks>Part of the mapping of EG_LineJoinProperties (<c>a:round</c>, <c>a:bevel</c>, <c>a:miter</c>) (ECMA-376 Part 1).</remarks>
    public static MiterJoin Miter(Ratio? limit = null)
    {
        return new MiterJoin(limit);
    }
}

/// <summary>The round join (<c>a:round</c>). All instances are equal; <see cref="LineJoin.Round"/> is the shared one.</summary>
/// <remarks>Maps to <c>a:round</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record RoundJoin : LineJoin
{
    internal static readonly RoundJoin Shared = new();
}

/// <summary>The bevel join (<c>a:bevel</c>). All instances are equal; <see cref="LineJoin.Bevel"/> is the shared one.</summary>
/// <remarks>Maps to <c>a:bevel</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record BevelJoin : LineJoin
{
    internal static readonly BevelJoin Shared = new();
}

/// <summary>
/// The miter join (<c>a:miter</c>) with an optional limit. The limit is the declared <c>lim</c> attribute
/// (<c>ST_PositivePercentage</c>, zero or more): <see langword="null"/> means that the file declares none, which resolves to a
/// ratio of 8 (FR-FMT-095, spec 10 section 6.10).
/// </summary>
/// <remarks>Maps to <c>a:miter</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record MiterJoin : LineJoin
{
    private readonly Ratio? _limit;

    /// <summary>Initializes a miter join.</summary>
    /// <param name="limit">The miter limit, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative.</exception>
    /// <remarks>Part of the mapping of <c>a:miter</c> (ECMA-376 Part 1).</remarks>
    public MiterJoin(Ratio? limit = null)
    {
        ValidateLimit(limit, nameof(limit));
        _limit = limit;
    }

    /// <summary>Gets the declared miter limit (<c>lim</c>), or <see langword="null"/> when not declared.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value assigned in an object initializer or <see langword="with"/> expression is negative.</exception>
    /// <remarks>Part of the mapping of <c>a:miter</c> (ECMA-376 Part 1).</remarks>
    public Ratio? Limit
    {
        get => _limit;
        init
        {
            ValidateLimit(value, nameof(value));
            _limit = value;
        }
    }

    /// <summary>Deconstructs the join into its member.</summary>
    /// <param name="limit">The miter limit.</param>
    /// <remarks>Part of the mapping of <c>a:miter</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out Ratio? limit)
    {
        limit = _limit;
    }

    private static void ValidateLimit(Ratio? limit, string paramName)
    {
        if (limit is { Units: < 0 } negative)
        {
            throw new ArgumentOutOfRangeException(paramName, negative, "A miter limit is zero or more (ST_PositivePercentage).");
        }
    }
}
