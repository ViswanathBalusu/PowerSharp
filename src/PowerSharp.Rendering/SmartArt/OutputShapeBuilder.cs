// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.Algorithms;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>A shape of a laid-out diagram (FR-SMA-181), in EMU from the corner of the frame.</summary>
/// <param name="Item">The item.</param>
/// <param name="Block">Its layout.</param>
/// <param name="Bounds">The box of the shape before its rotation.</param>
/// <param name="Rotation">The rotation around the center.</param>
/// <param name="Geometry">The geometry.</param>
/// <param name="Text">The paragraphs that it shows.</param>
internal sealed record OutputShape(LayoutItem Item, LayoutBlock Block, Rect2D Bounds, Angle Rotation, ShapeGeometry Geometry, IReadOnlyList<ShownParagraph> Text)
{
    /// <summary>Gets the place of the text, or <see langword="null"/> when the shape has none.</summary>
    internal ShownTextFrame? TextFrame { get; init; }

    /// <summary>Gets the font size of paragraphs without a bullet, in points.</summary>
    internal double PrimaryPt { get; init; }

    /// <summary>Gets the font size of paragraphs with a bullet.</summary>
    internal double SecondaryPt { get; init; }

    /// <summary>Gets a value indicating whether the user mirrored the shape from left to right.</summary>
    internal bool FlipHorizontal => Item.Custom?.FlipHorizontal == true;

    /// <summary>Gets a value indicating whether the user mirrored the shape from top to bottom.</summary>
    internal bool FlipVertical => Item.Custom?.FlipVertical == true;

    /// <summary>Gets which ends of a connector without an area have an arrowhead. An arrow with an area has its heads in its geometry.</summary>
    internal (bool Begin, bool End) Arrowheads => Geometry is CustomGeometry && Item.Algorithm == AlgorithmType.Connector
        ? (ConnectorAlgorithm.HasArrow(Item, ParameterId.BeginArrowheadStyle), ConnectorAlgorithm.HasArrow(Item, ParameterId.EndArrowheadStyle))
        : default;

    /// <summary>Gets a value indicating whether only the text of the shape shows (<c>hideGeom</c>).</summary>
    internal bool HidesGeometry => Item.Instance.Shape!.HideGeometry;

    /// <summary>Gets a value indicating whether the text cannot be edited on the slide (<c>lkTxEntry</c>).</summary>
    internal bool LocksText => Item.Instance.Shape!.LockTextEntry;

    /// <summary>Gets a value indicating whether the shape is the place of the picture of its node (<c>blipPhldr</c>).</summary>
    internal bool IsPicturePlaceholder => Item.Instance.Shape!.PicturePlaceholder;

    /// <summary>Gets the relationship of the picture that the definition gives the shape (<c>r:blip</c>), or <see langword="null"/>.</summary>
    internal string? PictureRelationshipId => string.IsNullOrEmpty(Item.Instance.Shape!.BlipRelationshipId) ? null : Item.Instance.Shape.BlipRelationshipId;
}

/// <summary>Makes the output shapes of a layout, in z-order. Coordinates are rounded here and nowhere else (FR-SMA-185).</summary>
internal static class OutputShapeBuilder
{
    /// <summary>Builds the shapes.</summary>
    /// <param name="root">The root in its frame.</param>
    /// <param name="frameWidth">The width of the frame in millimeters.</param>
    /// <param name="frameHeight">The height of the frame.</param>
    /// <param name="text">Tells which items show text.</param>
    internal static List<OutputShape> Build(PlacedBlock root, double frameWidth, double frameHeight, TextMeasurer text)
    {
        var shapes = new List<OutputShape>();
        Add(root, 0, 0, 0, topFirst: false);
        return Order(shapes);

        // The depth is that of the presentation tree, which LayoutPass bounds.
        void Add(PlacedBlock placed, double originX, double originY, double turn, bool topFirst)
        {
            LayoutBlock block = placed.Block;
            (double shiftX, double shiftY) = CustomPlacementApplier.GetShift(placed, originX + placed.ContentLeft, originY + placed.ContentTop, frameWidth, frameHeight);
            double x = originX + placed.X + shiftX;
            double y = originY + placed.Y + shiftY;
            turn += placed.Rotation;

            // chOrder="t" draws what is in the item before it, the last first, and holds for the items in it too.
            topFirst |= block.Item.Instance.LayoutNode.ChildOrder == ChildOrder.Top;
            if (!topFirst && Create(block, x + block.X, y + block.Y, turn, text) is { } below)
            {
                shapes.Add(below);
            }

            for (int i = 0; i < block.Children.Count; i++)
            {
                bool isConnected = block.Item.Algorithm is AlgorithmType.Connector or AlgorithmType.Text;
                Add(block.Children[topFirst ? block.Children.Count - 1 - i : i], x, y, isConnected ? turn : 0, topFirst);
            }

            if (topFirst && Create(block, x + block.X, y + block.Y, turn, text) is { } above)
            {
                shapes.Add(above);
            }
        }
    }

    private static OutputShape? Create(LayoutBlock block, double left, double top, double turn, TextMeasurer text)
    {
        LayoutItem item = block.Item;
        if (!item.Instance.HasShape || (block.Geometry ?? OutputGeometry.Get(item, block.Adjustments)) is not { } geometry)
        {
            return null;
        }

        // A line is a shape too; a point is none.
        if (block.Width < 0 || block.Height < 0 || (block.Width == 0 && block.Height == 0) || (item.Instance.Shape!.HideGeometry && !ShowsNode(item) && !text.HasText(item)))
        {
            return null;
        }

        // PowerPoint draws only connectors of a transition of their own.
        if (item.Algorithm == AlgorithmType.Connector && !(item.Instance.Context.IsTransition && item.Instance.PresentationOf.Contains(item.Instance.Context)))
        {
            return null;
        }

        double own = item.Instance.Shape!.Rotation.Degrees;
        (double width, double height) = ShapeTurn.Fit(block.Width, block.Height, own);
        double x = left + ((block.Width - width) / 2);
        double y = top + ((block.Height - height) / 2);
        double degrees = turn + own + new Angle(item.Custom?.Angle ?? 0).Degrees;
        degrees = double.IsFinite(degrees) ? ((degrees % 360) + 360) % 360 : 0;
        var bounds = new Rect2D(LayoutUnits.ToLength(x), LayoutUnits.ToLength(y), LayoutUnits.ToLength(width), LayoutUnits.ToLength(height));
        IReadOnlyList<ShownParagraph> paragraphs = text.GetParagraphs(item);
        // Only the text algorithm fits text. What a container shows has the size of its constraints.
        (double primary, double secondary) = block.PrimaryPt > 0 || paragraphs.Count == 0 ? (block.PrimaryPt, block.SecondaryPt) : text.GetSizes(item);
        return new OutputShape(item, block, bounds, Angle.FromDegrees(degrees), geometry, paragraphs)
        {
            PrimaryPt = primary,
            SecondaryPt = secondary,
            TextFrame = paragraphs.Count == 0
                ? null
                : TextAlgorithm.Place(
                    item, bounds, degrees, text.GetRectangle(geometry, bounds.Width, bounds.Height), paragraphs.Any(static paragraph => paragraph.HasBullet), text.GetMargins(item)),
        };
    }

    // A hidden shape is there for the text of a node, also while the node has none.
    private static bool ShowsNode(LayoutItem item)
    {
        foreach (SmartArtPoint point in item.Instance.PresentationOf)
        {
            if (!point.IsTransition)
            {
                return item.Algorithm == AlgorithmType.Text;
            }
        }

        return false;
    }

    // As PowerPoint 16.0 build 20625 orders them: every shape has two places, one for itself and one for its text. The shapes move one after the other, each with
    // both of its places past zOrderOff places of the others, and the first place of a shape counts.
    private static List<OutputShape> Order(List<OutputShape> shapes)
    {
        if (shapes.TrueForAll(static shape => shape.Item.Instance.Shape!.ZOrderOffset == 0))
        {
            return shapes;
        }

        var places = new List<OutputShape>(shapes.Count * 2);
        foreach (OutputShape shape in shapes)
        {
            places.Add(shape);
            places.Add(shape);
        }

        foreach (OutputShape shape in shapes)
        {
            int offset = shape.Item.Instance.Shape!.ZOrderOffset;
            if (offset != 0)
            {
                int from = places.IndexOf(shape);
                places.RemoveAt(from);
                places.RemoveAt(places.IndexOf(shape, from));
                int to = (int)Math.Clamp((long)from + offset, 0, places.Count);
                places.Insert(to, shape);
                places.Insert(to, shape);
            }
        }

        return [.. places.Distinct(ReferenceEqualityComparer.Instance).Cast<OutputShape>()];
    }
}
