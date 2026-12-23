// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Vision;

/// <summary>A rectangle of whole pixels, from the top left corner of an image.</summary>
/// <param name="X">The left edge. It is negative for an element that begins left of the image.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
public readonly record struct PixelBounds(int X, int Y, int Width, int Height)
{
    internal int Right => X + Width;

    internal int Bottom => Y + Height;

    internal bool Intersects(PixelBounds other)
    {
        return X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
    }

    internal long GetOverlap(PixelBounds other)
    {
        return Math.Max(0L, Math.Min(Right, other.Right) - Math.Max(X, other.X)) * Math.Max(0L, Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y));
    }

    internal PixelBounds Unite(PixelBounds other)
    {
        int x = Math.Min(X, other.X);
        int y = Math.Min(Y, other.Y);
        return new PixelBounds(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    internal PixelBounds Inflate(int by)
    {
        return new PixelBounds(X - by, Y - by, Width + (2 * by), Height + (2 * by));
    }
}

/// <summary>An element that a <see cref="MarkMap"/> lists.</summary>
/// <param name="Mark">The number, from 1, that the badge shows.</param>
/// <param name="Ref">The ref of the element, as in a <see cref="DeckView"/>.</param>
/// <param name="Kind">What the element is.</param>
/// <param name="Bounds">
/// The rectangle around everything the element draws, with its line, rotation and effects. It is not cut at the edges of the image.
/// </param>
/// <param name="Badge">
/// The rectangle of the badge, or <see langword="null"/> when none was drawn: without marks, or because the image has no room for another badge.
/// </param>
public sealed record MarkMapEntry(int Mark, ElementRef Ref, ShapeKind Kind, PixelBounds Bounds, PixelBounds? Badge)
{
    /// <summary>Gets the refs of the animation effects that run on the element at the moment that the image shows (RR-ANI-014). It is empty for a slide that is shown as declared.</summary>
    public IReadOnlyList<ElementRef> Effects { get; init; } = [];

    /// <summary>
    /// Gets what a chart shows in words, followed by its data as lines of cells with a bar between them, or <see langword="null"/> (FR-CHR-198). With
    /// <see cref="MarkScope.ChartElements"/> the first listed part of each chart has it. It is cut at <see cref="VisionRenderOptions.MaxSummaryLength"/>.
    /// </summary>
    public string? Summary { get; init; }
}

/// <summary>Where the elements of a slide are in a <see cref="VisionImage"/> (FR-AIX-060, FR-AIX-178).</summary>
public sealed class MarkMap
{
    internal MarkMap(MarkScope scope, int width, int height, IReadOnlyList<MarkMapEntry> entries)
    {
        Scope = scope;
        Width = width;
        Height = height;
        Entries = entries;
    }

    /// <summary>Gets which elements the map lists.</summary>
    public MarkScope Scope { get; }

    /// <summary>Gets the width of the image in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height of the image in pixels.</summary>
    public int Height { get; }

    /// <summary>
    /// Gets the elements that are in the image, back to front, so that the last one that contains a point is the one on top. A group comes before its
    /// members.
    /// </summary>
    public IReadOnlyList<MarkMapEntry> Entries { get; }

    internal static MarkMap Empty { get; } = new(MarkScope.TopLevelShapes, 0, 0, []);

    /// <summary>Writes the map as JSON, in the form of the published schema <c>mark-map</c>.</summary>
    /// <returns>The JSON text; equal maps give equal text.</returns>
    public string ToJson()
    {
        var entries = new MarkMapEntryContract[Entries.Count];
        for (int i = 0; i < entries.Length; i++)
        {
            MarkMapEntry entry = Entries[i];
            entries[i] = new MarkMapEntryContract
            {
                Mark = entry.Mark,
                Ref = entry.Ref,
                Kind = ContentContributor.KindToken(entry.Kind),
                Bounds = Contract(entry.Bounds),
                Badge = entry.Badge is { } badge ? Contract(badge) : null,
                Effects = entry.Effects.Count > 0 ? entry.Effects : null,
                Summary = entry.Summary,
            };
        }

        var map = new MarkMapContract { Scope = Scope, Width = Width, Height = Height, Entries = entries };
        return JsonSerializer.Serialize(map, MarkMapJsonContext.Default.MarkMapContract);
    }

    private static PixelBoundsContract Contract(PixelBounds bounds)
    {
        return new PixelBoundsContract { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height };
    }
}

/// <summary>The JSON form of a <see cref="MarkMap"/>.</summary>
internal sealed record MarkMapContract
{
    public required MarkScope Scope { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }

    public required IReadOnlyList<MarkMapEntryContract> Entries { get; init; }
}

/// <summary>The JSON form of a <see cref="MarkMapEntry"/>.</summary>
internal sealed record MarkMapEntryContract
{
    public required int Mark { get; init; }

    public required ElementRef Ref { get; init; }

    public required string Kind { get; init; }

    public required PixelBoundsContract Bounds { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PixelBoundsContract? Badge { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ElementRef>? Effects { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Summary { get; init; }
}

/// <summary>The JSON form of <see cref="PixelBounds"/>.</summary>
internal sealed record PixelBoundsContract
{
    public required int X { get; init; }

    public required int Y { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Metadata, Converters = [typeof(MarkScopeJsonConverter)])]
[JsonSerializable(typeof(MarkMapContract))]
internal sealed partial class MarkMapJsonContext : JsonSerializerContext;

internal sealed class MarkScopeJsonConverter() : JsonStringEnumConverter<MarkScope>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
