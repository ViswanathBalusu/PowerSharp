// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Copies a part of a display list into a list of its own that holds nothing else, so that a backend can render what it cannot express, also when the
/// part stands in a sub-list, whose commands have no bounds and cannot be rendered in part.
/// </summary>
internal static class DisplayListExtract
{
    /// <summary>Copies commands.</summary>
    /// <param name="source">The page.</param>
    /// <param name="commands">Commands of the page or of a sub-list; their scopes are balanced.</param>
    /// <param name="payloads">The payloads of the commands.</param>
    /// <param name="toPage">The matrix from the space of the commands to the page.</param>
    /// <returns>A page of the same size, without a background, that draws the commands.</returns>
    internal static DisplayList Commands(DisplayList source, ReadOnlySpan<Command> commands, CommandPayloads payloads, Matrix3x2 toPage)
    {
        var builder = new DisplayListBuilder(source.PageSize);
        var importer = new DisplayListBuilder.SubListImporter(builder, source);
        builder.PushTransform(toPage);
        importer.Replay(builder, commands, payloads);
        builder.PopTransform();
        return builder.Build();
    }

    /// <summary>Makes a page that fills an area with a paint of a list.</summary>
    /// <param name="source">The page that holds the paint.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="area">The area in the space of the paint's command.</param>
    /// <param name="toPage">The matrix from that space to the page.</param>
    /// <returns>A page of the same size, without a background.</returns>
    internal static DisplayList Paint(DisplayList source, PaintId paint, Path area, Matrix3x2 toPage)
    {
        var builder = new DisplayListBuilder(source.PageSize);
        var importer = new DisplayListBuilder.SubListImporter(builder, source);
        PaintId copy = importer.MapPaint(paint);
        builder.PushTransform(toPage);
        builder.FillPath(builder.AddPath(area), copy);
        builder.PopTransform();
        return builder.Build();
    }

    /// <summary>Makes a page of the size of a pattern tile that draws the tile.</summary>
    /// <param name="source">The page that holds the tile.</param>
    /// <param name="tile">The sub-list of the tile.</param>
    /// <param name="area">The tile rectangle in the space of the sub-list.</param>
    /// <returns>A page without a background.</returns>
    internal static DisplayList Tile(DisplayList source, SubListId tile, RectangleF area)
    {
        var builder = new DisplayListBuilder(new SizeF(area.Width, area.Height));
        var importer = new DisplayListBuilder.SubListImporter(builder, source);
        builder.DrawList(importer.MapSubList(tile), Matrix3x2.CreateTranslation(-area.X, -area.Y));
        return builder.Build();
    }
}
