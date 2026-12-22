// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Themes;
using ChildResult = PowerSharp.Formats.Pptx.SmartArt.DiagramContentReader.ChildResult;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Reads <c>dsp:drawing</c> (SR-SMA-100 to SR-SMA-106, [MS-ODRAWXML]). A group is kept as it is, and the model has its shapes as well, in the coordinates of the frame.
/// </summary>
internal sealed class DrawingPartReader
{
    private const string Dsp = DataModelExtensions.Dsp;

    // ST_Coordinate.
    private const long MaxCoordinate = 27_273_042_316_900;

    private readonly List<SmartArtDrawingShape> _shapes = [];

    // The number of shapes in front of each child of dsp:spTree. A group stands for all its shapes.
    private readonly List<int> _before = [];
    private readonly DiagramContentReader.Holder _root = new();
    private readonly DiagramContentReader.Holder _tree = new();
    private readonly DiagramContentReader.Holder _group = new();
    private readonly DiagramContentReader _content;
    private readonly long _maxShapes;

    // The outermost group that is being read.
    private PreservedPayload? _outerGroup;

    private DrawingPartReader(DiagramContentReader content)
    {
        _content = content;
        _maxShapes = content.Context.Scope.Limits.MaxShapesPerSlide;
    }

    /// <summary>Reads the element that the reader is on.</summary>
    /// <param name="content">The reader.</param>
    /// <param name="limit">The limit that the part exceeds, or <see langword="null"/>.</param>
    /// <returns>The drawing.</returns>
    public static SmartArtDrawing Read(DiagramContentReader content, out DiagramLimit? limit)
    {
        var reader = new DrawingPartReader(content);
        bool hasTree = false;
        content.ReadElement(reader._root, static (_, _) => false, (namespaceUri, name) =>
        {
            if (hasTree || namespaceUri != Dsp || name != "spTree")
            {
                return ChildResult.Unread;
            }

            hasTree = true;
            reader.ReadTree();
            return ChildResult.Read;
        });
        limit = reader._shapes.Count > reader._maxShapes ? new DiagramLimit(nameof(ResourceLimits.MaxShapesPerSlide), reader._maxShapes) : null;
        var drawing = new SmartArtDrawing(reader._shapes);
        ShapeFormat.CopyPreserved(reader._root, drawing.RootNode);
        ShapeFormat.CopyPreserved(reader._tree, drawing);
        ShapeFormat.CopyPreserved(reader._group, drawing.GroupPropertiesNode);
        return drawing;
    }

    private void ReadTree()
    {
        bool hasExtensions = false;
        _content.ReadElement(
            _tree,
            static (_, _) => false,
            (namespaceUri, name) =>
            {
                _before.Add(_shapes.Count);
                if (namespaceUri != Dsp)
                {
                    return ChildResult.Unread;
                }

                switch (name)
                {
                    case "nvGrpSpPr" or "grpSpPr":
                        _group.Preserved.Add(_content.RecordDetached());
                        return ChildResult.Uncounted;
                    case "sp":
                        ReadShape(_content, null);
                        return ChildResult.Read;
                    case "grpSp":
                        DiagnosticLocation location = _content.Reader.CurrentLocation();
                        PreservedPayload group = _content.RecordDetached().WithAnchor(PreservedAnchor.BeforeChild(_shapes.Count));
                        _tree.Preserved.Add(group);
                        _outerGroup = group;
                        _content.ReadAgain(group, location, content => ReadGroup(content, null));
                        _outerGroup = null;
                        return ChildResult.Uncounted;
                    case "extLst" when !hasExtensions:
                        hasExtensions = true;
                        _content.ReadExtensions(_tree, Dsp, "spTree");
                        return ChildResult.Uncounted;
                    default:
                        return ChildResult.Unread;
                }
            },
            index => index < _before.Count ? _before[index] : _shapes.Count);
    }

    private void ReadGroup(DiagramContentReader content, GroupPlacement? parent)
    {
        GroupPlacement? placement = parent;
        content.ReadElement(new DiagramContentReader.Holder(), static (_, _) => true, (namespaceUri, name) =>
        {
            switch (namespaceUri == Dsp ? name : null)
            {
                case "grpSpPr":
                    placement = ReadPlacement(content, parent);
                    return ChildResult.Read;
                case "sp":
                    ReadShape(content, placement);
                    return ChildResult.Read;
                case "grpSp":
                    ReadGroup(content, placement);
                    return ChildResult.Read;
                default:
                    return ChildResult.Uncounted;
            }
        });
    }

    private static GroupPlacement? ReadPlacement(DiagramContentReader content, GroupPlacement? parent)
    {
        GroupPlacement? placement = parent;
        content.ReadElement(new DiagramContentReader.Holder(), static (_, _) => true, (namespaceUri, name) =>
        {
            if (namespaceUri == PptxNames.DrawingMl && name == "xfrm")
            {
                placement = GroupPlacement.Create(TransformReader.ReadGroupTransform(content.Context, content.Reader).Transform, parent);
            }

            return ChildResult.Uncounted;
        });
        return placement;
    }

    private void ReadShape(DiagramContentReader content, GroupPlacement? placement)
    {
        if (_shapes.Count > _maxShapes)
        {
            return;
        }

        var kept = new DiagramContentReader.Holder();
        DiagramAttributes values = content.GetAttributes();
        string modelId = values.RequiredString("modelId");
        PreservedPayload? nonVisual = null;
        Hyperlink? click = null;
        SmartArtShapeProperties? properties = null;
        ShapeStyleReference? style = null;
        TextBody? text = null;
        TextBodyReadResult? textDetails = null;
        DeclaredTransform? textTransform = null;
        SmartArtShapeProperties? textPlacement = null;
        bool hasExtensions = false;
        content.ReadElement(kept, values.IsRead, (namespaceUri, name) =>
        {
            switch (namespaceUri == Dsp ? name : null)
            {
                case "nvSpPr" when nonVisual is null:
                    DiagnosticLocation location = content.Reader.CurrentLocation();
                    nonVisual = content.RecordDetached();
                    if (nonVisual.RelationshipReferences.Count > 0)
                    {
                        content.ReadAgain(nonVisual, location, again => click = ReadClickAction(again));
                    }

                    return ChildResult.Read;
                case "spPr" when properties is null:
                    properties = content.ReadShapeProperties();
                    return ChildResult.Read;
                case "style" when style is null:
                    style = content.ReadStyle();
                    return ChildResult.Read;
                case "txBody" when text is null:
                    text = content.ReadText(out textDetails);
                    return ChildResult.Read;
                case "txXfrm" when textTransform is null:
                    textPlacement = content.ReadTransform();
                    textTransform = textPlacement.Transform;
                    return ChildResult.Read;
                case "extLst" when !hasExtensions:
                    hasExtensions = true;
                    content.ReadExtensions(kept, Dsp, "sp");
                    return ChildResult.Uncounted;
                default:
                    return ChildResult.Unread;
            }
        });
        if (placement is not null)
        {
            textTransform = placement.Apply(textTransform);
            if (properties is not null)
            {
                properties.Transform = placement.Apply(properties.Transform);
            }
        }

        string shapeName = nonVisual is null ? string.Empty : RawShapeIds.Find(nonVisual).Select(static id => id.Name).FirstOrDefault() ?? string.Empty;
        var shape = new SmartArtDrawingShape(modelId, shapeName, properties, style, text, textTransform) 
        {
            NonVisualProperties = nonVisual,
            ClickAction = click,
            Group = _outerGroup,
            TextDetails = textDetails,
            TextPlacement = textPlacement,
        };
        ShapeFormat.CopyPreserved(kept, shape);
        _shapes.Add(shape);
    }

    // a:hlinkClick of dsp:cNvPr.
    private static Hyperlink? ReadClickAction(DiagramContentReader content)
    {
        Hyperlink? link = null;
        content.ReadElement(new DiagramContentReader.Holder(), static (_, _) => true, (namespaceUri, name) =>
        {
            if (namespaceUri != Dsp || name != "cNvPr")
            {
                return ChildResult.Uncounted;
            }

            content.ReadElement(new DiagramContentReader.Holder(), static (_, _) => true, (childNamespace, child) =>
            {
                if (link is not null || childNamespace != PptxNames.DrawingMl || child != "hlinkClick")
                {
                    return ChildResult.Uncounted;
                }

                link = content.ReadHyperlink();
                return ChildResult.Read;
            });
            return ChildResult.Read;
        });
        return link;
    }

    // Where a group puts its shapes. Orientation follows ShapePose: a mirrored group turns its shapes the other way.
    private sealed record GroupPlacement(ShapeTransform Matrix, Rect2D ChildSpace, Angle Rotation, bool FlipHorizontal, bool FlipVertical)
    {
        public static GroupPlacement? Create(DeclaredGroupTransform transform, GroupPlacement? parent)
        {
            var own = new DeclaredTransform(transform.Offset, transform.Extent, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical);
            if (GetFrame(own) is not { } frame)
            {
                return parent;
            }

            var space = new Rect2D(transform.ChildOffset ?? frame.Offset, transform.ChildExtent ?? frame.Extent);
            if (parent is null)
            {
                return new GroupPlacement(TransformComposer.Place(frame), space, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical);
            }

            (Angle rotation, bool flipHorizontal, bool flipVertical) = parent.Orient(frame);
            return new GroupPlacement(TransformComposer.PlaceChild(parent.Matrix, parent.ChildSpace, frame, null, null), space, rotation, flipHorizontal, flipVertical);
        }

        public DeclaredTransform? Apply(DeclaredTransform? transform)
        {
            if (transform is null || GetFrame(transform) is not { } frame)
            {
                return transform;
            }

            ShapeTransform matrix = TransformComposer.PlaceChild(Matrix, ChildSpace, frame, null, null);
            (double x, double y) = matrix.TransformPoint(matrix.LocalWidth / 2.0, matrix.LocalHeight / 2.0);
            (Angle rotation, bool flipHorizontal, bool flipVertical) = Orient(frame);
            return new DeclaredTransform(
                new Point2D(ToLength(x - (matrix.LocalWidth / 2.0), -MaxCoordinate), ToLength(y - (matrix.LocalHeight / 2.0), -MaxCoordinate)),
                new Size2D(ToLength(matrix.LocalWidth, 0), ToLength(matrix.LocalHeight, 0)),
                rotation == Angle.Zero ? null : rotation,
                flipHorizontal ? true : null,
                flipVertical ? true : null);
        }

        private static ShapeFrame? GetFrame(DeclaredTransform transform)
        {
            return transform is { Offset: { } offset, Extent: { } extent }
                ? new ShapeFrame(offset.X, offset.Y, extent.Width, extent.Height, transform.Rotation ?? Angle.Zero, transform.FlipHorizontal ?? false, transform.FlipVertical ?? false)
                : null;
        }

        private static Length ToLength(double value, long min)
        {
            return new Length((long)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), min, MaxCoordinate));
        }

        private (Angle Rotation, bool FlipHorizontal, bool FlipVertical) Orient(ShapeFrame frame)
        {
            Angle rotation = (FlipHorizontal != FlipVertical ? Rotation - frame.Rotation : Rotation + frame.Rotation).Normalize();
            return (rotation, FlipHorizontal ^ frame.FlipHorizontal, FlipVertical ^ frame.FlipVertical);
        }
    }
}
