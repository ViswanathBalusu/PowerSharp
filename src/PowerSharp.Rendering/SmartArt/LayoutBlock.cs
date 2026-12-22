// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>The size that an item gets from its parent.</summary>
/// <param name="Width">The width of its box in millimeters.</param>
/// <param name="Height">The height of its box.</param>
/// <param name="MaxWidth">How wide its own rules can make it.</param>
/// <param name="MaxHeight">How high its own rules can make it.</param>
/// <param name="Probe">Whether only the sizes matter; text whose size changes nothing is not fitted then.</param>
internal readonly record struct LayoutSlot(double Width, double Height, double MaxWidth, double MaxHeight, bool Probe = false);

/// <summary>An item after its layout: the place of its content in its box, and the items in it.</summary>
/// <remarks>The content of a leaf is its box. The content of a container is the rectangle around its children, which is also where its own shape is drawn.</remarks>
internal sealed class LayoutBlock
{
    private readonly double _overflowPt;

    internal LayoutBlock(LayoutItem item, double x, double y, double width, double height, IReadOnlyList<PlacedBlock>? children = null)
    {
        Item = item;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        Children = children ?? [];
        TextFits = Children.All(static child => child.Block.TextFits);
        ContentFits = Children.All(static child => child.Block.Fits);
    }

    internal LayoutItem Item { get; }

    /// <summary>Gets the distance of the content from the left edge of the box.</summary>
    internal double X { get; }

    /// <summary>Gets the distance of the content from the top edge of the box.</summary>
    internal double Y { get; }

    internal double Width { get; }

    internal double Height { get; }

    internal IReadOnlyList<PlacedBlock> Children { get; }

    /// <summary>Gets a value indicating whether the content is not larger than the box.</summary>
    internal bool Fits { get; init; } = true;

    /// <summary>Gets a value indicating whether the content is smaller than its constraints say, because it did not fit.</summary>
    internal bool IsScaled { get; set; }

    /// <summary>Gets the space that is left where the children flow; a search for a scale ends when little is left.</summary>
    internal double Slack { get; init; } = double.PositiveInfinity;

    /// <summary>Gets a value indicating whether the text of the item and of all items in it fits.</summary>
    internal bool TextFits { get; private init; }

    /// <summary>Gets a value indicating whether the containers in the item had room.</summary>
    internal bool ContentFits { get; }

    /// <summary>Gets a value indicating whether everything fits.</summary>
    internal bool AllFits => Fits && ContentFits && TextFits;

    /// <summary>Gets how much too high the text of the item itself is in points; infinity when a word is broken.</summary>
    internal double OverflowPt
    {
        get => _overflowPt;
        init
        {
            _overflowPt = value;
            TextFits &= value <= 0;
        }
    }

    /// <summary>Gets the size of the text of the first level in points, or 0 without text.</summary>
    internal double PrimaryPt { get; init; }

    /// <summary>Gets the size of the text of the lower levels in points.</summary>
    internal double SecondaryPt { get; init; }

    /// <summary>Gets a value indicating whether a rule made the item higher.</summary>
    internal bool GrewHigher { get; set; }

    /// <summary>Gets a value indicating whether a rule made the item wider.</summary>
    internal bool GrewWider { get; set; }

    /// <summary>Gets the values of the first adjustments of the geometry that the layout decides, as fractions, or <see langword="null"/>.</summary>
    internal IReadOnlyList<double>? Adjustments { get; init; }

    /// <summary>Gets the geometry when the layout decides all of it, as for connectors, or <see langword="null"/>.</summary>
    internal ShapeGeometry? Geometry { get; init; }

    /// <summary>Enumerates the block and those in it.</summary>
    internal IEnumerable<LayoutBlock> SelfAndDescendants()
    {
        var pending = new Stack<LayoutBlock>();
        pending.Push(this);
        while (pending.TryPop(out LayoutBlock? block))
        {
            yield return block;
            for (int i = block.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(block.Children[i].Block);
            }
        }
    }
}

/// <summary>A block in the box of its parent.</summary>
/// <param name="Block">The block.</param>
/// <param name="X">The left edge of its box in the box of the parent.</param>
/// <param name="Y">The top edge of its box.</param>
internal sealed record PlacedBlock(LayoutBlock Block, double X, double Y)
{
    /// <summary>Gets how far the shape is turned clockwise around its center, in degrees.</summary>
    internal double Rotation { get; init; }

    /// <summary>Gets how far the user moved the item along its circle.</summary>
    internal (double X, double Y) RadialShift { get; init; }

    internal double ContentLeft => X + Block.X;

    internal double ContentTop => Y + Block.Y;

    internal double ContentRight => ContentLeft + Block.Width;

    internal double ContentBottom => ContentTop + Block.Height;

    internal double CenterX => ContentLeft + (Block.Width / 2);

    internal double CenterY => ContentTop + (Block.Height / 2);

    internal PlacedBlock Move(double x, double y)
    {
        return this with { X = X + x, Y = Y + y };
    }
}

/// <summary>A rectangle around placed blocks.</summary>
internal readonly record struct BlockBounds(double Left, double Top, double Right, double Bottom)
{
    internal double Width => Right - Left;

    internal double Height => Bottom - Top;

    /// <summary>Gets the rectangle around the content of blocks; it is empty without any.</summary>
    internal static BlockBounds Of(IReadOnlyList<PlacedBlock> blocks)
    {
        return blocks.Count == 0
            ? default
            : new BlockBounds(
                blocks.Min(static block => block.ContentLeft),
                blocks.Min(static block => block.ContentTop),
                blocks.Max(static block => Math.Max(block.ContentLeft, block.ContentRight)),
                blocks.Max(static block => Math.Max(block.ContentTop, block.ContentBottom)));
    }
}
