// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>What a <see cref="PlaceholderKind"/> makes (spec 07 section 6.12).</summary>
internal static class PlaceholderKindMap
{
    /// <summary>Gets the placeholder type and orientation of a kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The type and the orientation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member.</exception>
    internal static (PlaceholderType Type, PlaceholderOrientation Orientation) Of(PlaceholderKind kind)
    {
        const PlaceholderOrientation Horizontal = PlaceholderOrientation.Horizontal;
        const PlaceholderOrientation Vertical = PlaceholderOrientation.Vertical;
        return kind switch
        {
            PlaceholderKind.Content => (PlaceholderType.Object, Horizontal),
            PlaceholderKind.VerticalContent => (PlaceholderType.Object, Vertical),
            PlaceholderKind.Text => (PlaceholderType.Body, Horizontal),
            PlaceholderKind.VerticalText => (PlaceholderType.Body, Vertical),
            PlaceholderKind.Picture => (PlaceholderType.Picture, Horizontal),
            PlaceholderKind.Chart => (PlaceholderType.Chart, Horizontal),
            PlaceholderKind.Table => (PlaceholderType.Table, Horizontal),
            PlaceholderKind.SmartArt => (PlaceholderType.Diagram, Horizontal),
            PlaceholderKind.Media => (PlaceholderType.Media, Horizontal),
            PlaceholderKind.OnlineImage => (PlaceholderType.ClipArt, Horizontal),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a placeholder kind."),
        };
    }
}
