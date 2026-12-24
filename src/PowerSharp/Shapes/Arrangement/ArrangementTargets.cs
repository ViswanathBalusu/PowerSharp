// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Shapes.Arrangement;

/// <summary>
/// The shapes of one alignment or distribution, which share a parent, measured in the coordinate space of that parent: the page for top-level shapes and
/// the child space of the group for the shapes inside one (FR-SHP-236). Moving a shape therefore changes its declared offset by the same amount.
/// </summary>
internal sealed class ArrangementTargets
{
    private readonly ShapeTree _tree;
    private readonly GroupShape? _group;
    private readonly BoundsKind _kind;
    private Dictionary<Shape, int>? _positions;

    // The transform from the slide into the child space of the group; unused for top-level shapes.
    private readonly ShapeTransform _toParent;

    private ArrangementTargets(ShapeTree tree, GroupShape? group, BoundsKind kind)
    {
        _tree = tree;
        _group = group;
        _kind = kind;
        _toParent = group is null ? default : SlideToChildSpace(group);
    }

    /// <summary>Checks the shapes and prepares their measurement.</summary>
    /// <returns>The targets, or <see langword="null"/> when the list is empty.</returns>
    /// <exception cref="ArgumentNullException">The list or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A shape is not in the tree, is listed twice or has another parent than the first.</exception>
    public static ArrangementTargets? Create(ShapeTree tree, IReadOnlyList<Shape> shapes, BoundsKind? bounds)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        BoundsKind kind = ArrangementBounds.Resolve(bounds);
        var seen = new HashSet<Shape>(shapes.Count, ReferenceEqualityComparer.Instance);
        ModelNode? parent = null;
        for (int i = 0; i < shapes.Count; i++)
        {
            Shape shape = shapes[i] ?? throw new ArgumentNullException(nameof(shapes), "The list holds a null shape.");
            if (!seen.Add(shape))
            {
                throw new ArgumentException("The list holds the same shape twice: " + shape.DiagnosticName + ".", nameof(shapes));
            }

            if (!ReferenceEquals(shape.Tree, tree))
            {
                throw new ArgumentException(shape.DiagnosticName + " is not in " + tree.DiagnosticName + ".", nameof(shapes));
            }

            parent ??= shape.Parent;
            if (!ReferenceEquals(shape.Parent, parent))
            {
                throw new ArgumentException("The shapes have different parents: " + shape.DiagnosticName + " is elsewhere than the first one.", nameof(shapes));
            }
        }

        return parent is null ? null : new ArrangementTargets(tree, parent as GroupShape, kind);
    }

    /// <summary>Returns the position of a shape in its parent: its z-order.</summary>
    public int ZIndex(Shape shape)
    {
        if (_positions is null)
        {
            ShapeCollection shapes = _group?.Shapes ?? _tree.Shapes;
            _positions = new Dictionary<Shape, int>(shapes.Count, ReferenceEqualityComparer.Instance);
            for (int i = 0; i < shapes.Count; i++)
            {
                _positions.Add(shapes[i], i);
            }
        }

        return _positions.GetValueOrDefault(shape, -1);
    }

    /// <summary>Measures a shape in the space of the parent.</summary>
    public Rect2D Measure(Shape shape)
    {
        if (_group is null)
        {
            return ArrangementBounds.Measure(shape, _kind);
        }

        ShapeFrame frame = shape.GetEffectiveFrame().Value;
        if (_kind == BoundsKind.Frame)
        {
            return frame.Bounds;
        }

        IReadOnlyList<IVisualExtentProvider> providers = shape.Presentation?.VisualExtentProviders ?? [];
        return _kind == BoundsKind.Visual && providers.Count > 0
            ? ShapeBounds.GetVisual(shape, shape.GetLocalToSlideTransform().Then(_toParent), providers)
            : RotationSupport.GetRenderedFrame(shape, frame).RotatedBounds;
    }

    /// <summary>Returns the page rectangle in the space of the parent: the upright bounds of its image for a turned group.</summary>
    /// <exception cref="InvalidOperationException">The tree is not part of a presentation.</exception>
    public Rect2D MeasurePage()
    {
        Presentation presentation = _tree.Presentation
            ?? throw new InvalidOperationException(_tree.DiagnosticName + " is not part of a presentation, so it has no slide size.");
        Size2D size = _tree.Parent is NotesSlide or NotesMaster or HandoutMaster
            ? presentation.NotesSize
            : new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height);
        if (_group is null)
        {
            return new Rect2D(default, size);
        }

        (double X, double Y) a = _toParent.TransformPoint(0, 0);
        (double X, double Y) b = _toParent.TransformPoint(size.Width.Emu, 0);
        (double X, double Y) c = _toParent.TransformPoint(0, size.Height.Emu);
        (double X, double Y) d = _toParent.TransformPoint(size.Width.Emu, size.Height.Emu);
        return Rect2D.FromEdges(
            Round(Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X))),
            Round(Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y))),
            Round(Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X))),
            Round(Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y))));
    }

    /// <summary>
    /// Moves shapes by translations in the space of the parent, as one change of the presentation. A translation of zero writes nothing. Every new
    /// offset is checked before the first shape changes.
    /// </summary>
    public void Move(IReadOnlyList<(Shape Shape, Length X, Length Y)> translations)
    {
        var moves = new List<(Shape Shape, DeclaredTransform Transform)>(translations.Count);
        foreach ((Shape shape, Length x, Length y) in translations)
        {
            if (x.Emu == 0 && y.Emu == 0)
            {
                continue;
            }

            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            var offset = new Point2D(new Length(frame.X.Emu + x.Emu), new Length(frame.Y.Emu + y.Emu));
            moves.Add((shape, new DeclaredTransform(offset, null, null, null, null)));
        }

        if (moves.Count == 0)
        {
            return;
        }

        if (moves.Count == 1)
        {
            moves[0].Shape.Transform = moves[0].Transform;
            return;
        }

        using var batch = ChangeBatch.Begin((ModelNode?)_group ?? _tree);
        foreach ((Shape shape, DeclaredTransform transform) in moves)
        {
            shape.Transform = transform;
        }
    }

    /// <summary>Rounds to the nearest EMU, ties away from zero.</summary>
    public static Length Round(double value)
    {
        return new Length((long)Math.Round(value, MidpointRounding.AwayFromZero));
    }

    // The inverse of the mapping of TransformComposer: a child point is scaled by the group and placed with its rigid matrix. An axis without scale
    // (no child extent, or a group without width or height) uses 1.
    private static ShapeTransform SlideToChildSpace(GroupShape group)
    {
        ShapeTransform g = group.GetLocalToSlideTransform();
        Rect2D child = EffectiveFrameResolver.Default.GetChildSpace(group);
        double sx = child.Width.Emu == 0 || g.LocalWidth == 0 ? 1.0 : g.LocalWidth / child.Width.Emu;
        double sy = child.Height.Emu == 0 || g.LocalHeight == 0 ? 1.0 : g.LocalHeight / child.Height.Emu;
        return new ShapeTransform(
            g.M11 / sx,
            g.M21 / sy,
            g.M12 / sx,
            g.M22 / sy,
            child.X.Emu - (((g.M31 * g.M11) + (g.M32 * g.M12)) / sx),
            child.Y.Emu - (((g.M31 * g.M21) + (g.M32 * g.M22)) / sy),
            0,
            0);
    }
}
