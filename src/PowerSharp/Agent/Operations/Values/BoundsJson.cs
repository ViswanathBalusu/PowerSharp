// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A position in an operation, <c>{"x": ..., "y": ...}</c> with two <see cref="LengthJson"/> members (spec 38 section 6.6, FR-AIX-211,
/// FR-SHP-401): <c>x</c> is measured along the slide width and <c>y</c> along the slide height, so a percent is a percent of that axis.
/// </summary>
/// <remarks>
/// Use it as an operation member (<c>public required PointJson From { get; init; }</c>). It is an ordinary class that the serializer reads
/// member by member, so an error names the member (<c>/ops/2/from/y</c>). The schema export writes the shared definition <c>pointValue</c>.
/// The percents stay as written until <see cref="TryResolve"/> runs when the operation does. Immutable.
/// </remarks>
public sealed record PointJson
{
    /// <summary>Gets the horizontal position; a percent is a percent of the slide width.</summary>
    [JsonPropertyName("x")]
    public required LengthJson X { get; init; }

    /// <summary>Gets the vertical position; a percent is a percent of the slide height.</summary>
    [JsonPropertyName("y")]
    public required LengthJson Y { get; init; }

    /// <summary>Makes a point from two lengths.</summary>
    /// <param name="x">The horizontal position.</param>
    /// <param name="y">The vertical position.</param>
    /// <returns>The point.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> or <paramref name="y"/> is <see langword="null"/>.</exception>
    public static PointJson Create(LengthJson x, LengthJson y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return new PointJson { X = x, Y = y };
    }

    /// <summary>Takes the point on a slide: percents are resolved against the slide, and both coordinates are checked against the range of a presentation.</summary>
    /// <param name="context">The validation context that collects the errors.</param>
    /// <param name="relativePointer">The pointer of the member that holds the point, relative to the operation, such as <c>/from</c>; an empty string for the operation itself.</param>
    /// <param name="slide">The size of the slide whose width and height the percents refer to.</param>
    /// <param name="result">The point in EMU, or the default when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when both coordinates could be taken and are in range; otherwise every problem was reported, <c>PSA0917</c> for a coordinate out of range.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public bool TryResolve(ValidationContext context, string relativePointer, SlideSize slide, out Point2D result)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        bool x = BoundsJson.TryResolveCoordinate(context, X, relativePointer + "/x", slide.Width, out Length left);
        bool y = BoundsJson.TryResolveCoordinate(context, Y, relativePointer + "/y", slide.Height, out Length top);
        result = x && y ? new Point2D(left, top) : default;
        return x && y;
    }
}

/// <summary>
/// A rectangle in an operation, <c>{"x": ..., "y": ..., "width": ..., "height": ...}</c> with four <see cref="LengthJson"/> members
/// (spec 38 section 6.6, FR-AIX-211, FR-AIX-212, FR-SHP-401).
/// </summary>
/// <remarks>
/// <para>
/// A percent of <c>x</c> and <c>width</c> refers to the slide width; a percent of <c>y</c> and <c>height</c> to the slide height. All four
/// members are required; an operation that changes only some of the four (<c>setBounds</c>) declares the members itself. Use the type
/// as an operation member (<c>public required BoundsJson Bounds { get; init; }</c>); the schema export writes the shared definition
/// <c>boundsValue</c>, which lists the members and the allowed length forms.
/// </para>
/// <para>
/// <see cref="TryResolve"/> turns the values into a <see cref="Rect2D"/> when the operation runs. It reports a negative width or height with
/// <c>PSA3806</c> at that member (FR-AIX-212) and a coordinate or size beyond the range of a presentation with <c>PSA0917</c>. Immutable.
/// </para>
/// </remarks>
public sealed record BoundsJson
{
    /// <summary>Gets the horizontal position of the left edge; a percent is a percent of the slide width.</summary>
    [JsonPropertyName("x")]
    public required LengthJson X { get; init; }

    /// <summary>Gets the vertical position of the top edge; a percent is a percent of the slide height.</summary>
    [JsonPropertyName("y")]
    public required LengthJson Y { get; init; }

    /// <summary>Gets the width; a percent is a percent of the slide width. It must not be negative.</summary>
    [JsonPropertyName("width")]
    public required LengthJson Width { get; init; }

    /// <summary>Gets the height; a percent is a percent of the slide height. It must not be negative.</summary>
    [JsonPropertyName("height")]
    public required LengthJson Height { get; init; }

    /// <summary>Makes bounds from four lengths.</summary>
    /// <param name="x">The left edge.</param>
    /// <param name="y">The top edge.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <returns>The bounds.</returns>
    /// <exception cref="ArgumentNullException">A length is <see langword="null"/>.</exception>
    public static BoundsJson Create(LengthJson x, LengthJson y, LengthJson width, LengthJson height)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(width);
        ArgumentNullException.ThrowIfNull(height);
        return new BoundsJson { X = x, Y = y, Width = width, Height = height };
    }

    /// <summary>Takes the rectangle on a slide: percents are resolved against the slide, and the position and size are checked.</summary>
    /// <param name="context">The validation context that collects the errors.</param>
    /// <param name="relativePointer">The pointer of the member that holds the bounds, relative to the operation, such as <c>/bounds</c>.</param>
    /// <param name="slide">The size of the slide whose width and height the percents refer to.</param>
    /// <param name="result">The rectangle in EMU, or the default when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when all four members could be taken and are in range; otherwise every problem was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public bool TryResolve(ValidationContext context, string relativePointer, SlideSize slide, out Rect2D result)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        bool x = TryResolveCoordinate(context, X, relativePointer + "/x", slide.Width, out Length left);
        bool y = TryResolveCoordinate(context, Y, relativePointer + "/y", slide.Height, out Length top);
        bool width = TryResolveSize(context, Width, relativePointer + "/width", slide.Width, out Length wide);
        bool height = TryResolveSize(context, Height, relativePointer + "/height", slide.Height, out Length high);
        bool ok = x && y && width && height;
        result = ok ? new Rect2D(left, top, wide, high) : default;
        return ok;
    }

    /// <summary>Resolves a position and checks it against the range of a coordinate (<c>PSA0917</c>).</summary>
    internal static bool TryResolveCoordinate(ValidationContext context, LengthJson value, string pointer, Length reference, out Length result)
    {
        if (!value.TryResolve(context, pointer, reference, out result))
        {
            return false;
        }

        if (result < Length.MinCoordinate || result > Length.MaxCoordinate)
        {
            _ = ShapeOperationErrors.Report(context, pointer, ShapeOperationErrors.CoordinateOutOfRange(result.Emu));
            return false;
        }

        return true;
    }

    private static bool TryResolveSize(ValidationContext context, LengthJson value, string pointer, Length reference, out Length result)
    {
        if (!value.TryResolve(context, pointer, reference, out result))
        {
            return false;
        }

        // A size is not negative (PSA3806 names the member, FR-AIX-212), and a size beyond the coordinate range is as unusable as a position.
        if (result > Length.MaxCoordinate)
        {
            _ = ShapeOperationErrors.Report(context, pointer, ShapeOperationErrors.CoordinateOutOfRange(result.Emu));
            return false;
        }

        return context.CheckRange(result, Length.Zero, Length.MaxCoordinate, pointer);
    }
}
