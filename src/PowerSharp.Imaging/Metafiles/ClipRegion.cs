// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>How two regions are combined.</summary>
internal enum RegionOperation
{
    And,
    Or,
    Xor,

    /// <summary>The first region without the second.</summary>
    Exclude,
}

/// <summary>
/// A region in device space (spec 14 section 6.7.5): unbounded, a set of rectangles, the inside of a path, or a combination of two
/// regions. Regions are immutable, so a saved device context keeps its clip by reference.
/// </summary>
/// <remarks>
/// Rectangles are combined with exact arithmetic. Any other combination is kept as a tree: an intersection opens one clip after the other, an
/// even-odd path is subtracted by clipping to a large rectangle plus the path, and everything else becomes a luminosity mask, whose
/// content paints the left operand white on black and then combines the right one with it: painted white for a union, black for a
/// difference, and white with the difference blend for a symmetric difference.
/// </remarks>
internal sealed class ClipRegion
{
    /// <summary>The most nodes of a region; a combination beyond it is refused.</summary>
    internal const int MaxNodes = 256;

    /// <summary>The most rectangles that rectangle arithmetic produces before the operands are kept as they are.</summary>
    internal const int MaxRectangles = 1024;

    /// <summary>The half size of the rectangle that stands for the whole plane.</summary>
    internal const float Extent = 1_000_000f;

    private const int MaxDepth = 12;

    private static readonly SolidPaint s_white = new(new ColorF(1, 1, 1, 1));
    private static readonly SolidPaint s_black = new(new ColorF(0, 0, 0, 1));

    private readonly RectangleF[]? _rectangles;
    private readonly Path? _path;
    private readonly FillRule _rule;
    private readonly RegionOperation _operation;
    private readonly ClipRegion? _left;
    private readonly ClipRegion? _right;
    private readonly int _nodes = 1;

    // The number of groups that the mask of this region nests.
    private readonly int _depth;

    private ClipRegion()
    {
    }

    private ClipRegion(RectangleF[] rectangles)
    {
        _rectangles = rectangles;
    }

    private ClipRegion(Path path, FillRule rule)
    {
        _path = path;
        _rule = rule;
    }

    private ClipRegion(RegionOperation operation, ClipRegion left, ClipRegion right)
    {
        _operation = operation;
        _left = left;
        _right = right;
        _nodes = left._nodes + right._nodes + 1;
        _depth = Math.Max(left._depth, right.IsShape && operation != RegionOperation.And ? 0 : right._depth + 1);
    }

    internal static ClipRegion Unbounded { get; } = new();

    internal static ClipRegion Empty { get; } = new([]);

    internal static RectangleF Universe { get; } = new(-Extent, -Extent, 2 * Extent, 2 * Extent);

    internal bool IsUnbounded => _rectangles is null && _path is null && _left is null;

    internal bool IsEmpty => _rectangles is { Length: 0 };

    /// <summary>Gets the rectangles of a region that has nothing else, or <see langword="null"/>.</summary>
    internal IReadOnlyList<RectangleF>? Rectangles => _rectangles;

    private bool IsShape => _rectangles is not null || _path is not null;

    /// <summary>Creates a region of rectangles, which may overlap.</summary>
    internal static ClipRegion FromRectangles(ReadOnlySpan<RectangleF> rectangles)
    {
        var result = new List<RectangleF>();
        foreach (RectangleF rectangle in rectangles)
        {
            if (rectangle.IsEmpty)
            {
                continue;
            }

            // The parts of the new rectangle that no earlier one covers.
            if (!TrySubtract([rectangle], result, out List<RectangleF>? added) || result.Count + added.Count > MaxRectangles)
            {
                return new ClipRegion(BuildPath(rectangles), FillRule.NonZero);
            }

            result.AddRange(added);
        }

        return result.Count == 0 ? Empty : new ClipRegion([.. result]);
    }

    /// <summary>Creates the region inside a path. An axis-aligned rectangle becomes a rectangle.</summary>
    internal static ClipRegion FromPath(Path path, FillRule rule)
    {
        if (path.IsEmpty)
        {
            return Empty;
        }

        return TryGetRectangle(path, out RectangleF rectangle) ? FromRectangles([rectangle]) : new ClipRegion(path, rule);
    }

    /// <summary>Combines two regions.</summary>
    /// <returns>The region, or <see langword="null"/> when it would be too complex.</returns>
    internal static ClipRegion? Combine(ClipRegion left, ClipRegion right, RegionOperation operation)
    {
        switch (operation)
        {
            case RegionOperation.And when left.IsUnbounded:
                return right;
            case RegionOperation.And when right.IsUnbounded || ReferenceEquals(left, right):
                return left;
            case RegionOperation.And when left.IsEmpty || right.IsEmpty:
                return Empty;
            case RegionOperation.Or when left.IsUnbounded || right.IsUnbounded:
                return Unbounded;
            case RegionOperation.Or or RegionOperation.Xor when left.IsEmpty:
                return right;
            case RegionOperation.Or or RegionOperation.Xor or RegionOperation.Exclude when right.IsEmpty:
                return left;
            case RegionOperation.Exclude when right.IsUnbounded || left.IsEmpty:
                return Empty;
            default:
                break;
        }

        if (left._rectangles is { } a && right._rectangles is { } b && TryCombine(a, b, operation, out ClipRegion? exact))
        {
            return exact;
        }

        // One set of rectangles is kept in front of the other operands of an intersection.
        if (operation == RegionOperation.And && right._rectangles is not null)
        {
            if (left._operation == RegionOperation.And && left._left is { _rectangles: not null } front)
            {
                ClipRegion? narrowed = Combine(front, right, RegionOperation.And);
                return narrowed is null ? null : Combine(narrowed, left._right!, RegionOperation.And);
            }

            if (left._rectangles is null)
            {
                (left, right) = (right, left);
            }
        }

        // The whole plane is a rectangle from here on.
        ClipRegion first = left.IsUnbounded ? new ClipRegion([Universe]) : left;
        ClipRegion second = right.IsUnbounded ? new ClipRegion([Universe]) : right;
        var result = new ClipRegion(operation, first, second);
        return result._nodes > MaxNodes || result._depth > MaxDepth ? null : result;
    }

    /// <summary>Gets the region moved by an offset in device units.</summary>
    internal ClipRegion Offset(Vector2 offset)
    {
        if (IsUnbounded || offset == Vector2.Zero)
        {
            return this;
        }

        if (_rectangles is not null)
        {
            return new ClipRegion(Array.ConvertAll(_rectangles, r => r.Offset(offset.X, offset.Y)));
        }

        return _path is not null
            ? new ClipRegion(PathTransform.Transform(_path, Matrix3x2.CreateTranslation(offset)), _rule)
            : new ClipRegion(_operation, _left!.Offset(offset), _right!.Offset(offset));
    }

    /// <summary>Opens the clip scopes of the region on a builder whose user space is the device space.</summary>
    internal void Open(DisplayListBuilder builder)
    {
        if (IsUnbounded)
        {
            return;
        }

        if (IsShape)
        {
            builder.PushClip(builder.AddPath(ShapePath()), ShapeRule);
            return;
        }

        if (_operation == RegionOperation.And)
        {
            _left!.Open(builder);
            _right!.Open(builder);
            return;
        }

        if (_operation == RegionOperation.Exclude && _right is { IsShape: true, ShapeRule: FillRule.EvenOdd })
        {
            _left!.Open(builder);
            builder.PushClip(builder.AddPath(WithUniverse(_right.ShapePath())), FillRule.EvenOdd);
            return;
        }

        DisplayListBuilder mask = builder.BeginSubList();
        FillUniverse(mask, s_black);
        Paint(mask);
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateLuminosity(mask.EndSubList(), new ColorF(0, 0, 0, 1))));
    }

    /// <summary>Gets the path of a region that is one shape, to be painted, or <see langword="null"/> for any other.</summary>
    internal Path? TryGetPath(out FillRule rule)
    {
        rule = FillRule.EvenOdd;
        if (IsUnbounded)
        {
            return BuildPath([Universe]);
        }

        if (!IsShape)
        {
            return null;
        }

        rule = ShapeRule;
        return ShapePath();
    }

    private FillRule ShapeRule => _path is null ? FillRule.EvenOdd : _rule;

    private static void FillUniverse(DisplayListBuilder builder, SolidPaint paint)
    {
        builder.FillPath(builder.AddPath(BuildPath([Universe])), builder.AddPaint(paint));
    }

    // Paints the region white onto a black group.
    private void Paint(DisplayListBuilder mask)
    {
        if (IsShape)
        {
            mask.FillPath(mask.AddPath(ShapePath()), mask.AddPaint(s_white), ShapeRule);
            return;
        }

        _left!.Paint(mask);
        if (_right!.IsShape && _operation == RegionOperation.Or)
        {
            _right.Paint(mask);
            return;
        }

        if (_right.IsShape && _operation == RegionOperation.Exclude)
        {
            mask.FillPath(mask.AddPath(_right.ShapePath()), mask.AddPaint(s_black), _right.ShapeRule);
            return;
        }

        BlendMode blend = _operation switch
        {
            RegionOperation.Or => BlendMode.Lighten,
            RegionOperation.Xor => BlendMode.Difference,
            _ => BlendMode.Multiply,
        };
        mask.PushLayer(new LayerParams(1f, blend, isolated: true));
        FillUniverse(mask, s_black);
        _right.Paint(mask);
        if (_operation == RegionOperation.Exclude)
        {
            // Black and white change places, so the product keeps what the right operand does not cover.
            mask.PushLayer(new LayerParams(1f, BlendMode.Difference));
            FillUniverse(mask, s_white);
            mask.PopLayer();
        }

        mask.PopLayer();
    }

    private Path ShapePath()
    {
        return _path ?? BuildPath(_rectangles);
    }

    private static Path WithUniverse(Path path)
    {
        var builder = new PathBuilder();
        AddRectangle(builder, Universe);
        PathBracket.Append(builder, path);
        return builder.ToPath();
    }

    internal static Path BuildPath(ReadOnlySpan<RectangleF> rectangles)
    {
        var builder = new PathBuilder();
        foreach (RectangleF rectangle in rectangles)
        {
            AddRectangle(builder, rectangle);
        }

        return builder.ToPath();
    }

    private static void AddRectangle(PathBuilder builder, RectangleF r)
    {
        _ = builder.MoveTo(new Vector2(r.Left, r.Top)).LineTo(new Vector2(r.Right, r.Top))
            .LineTo(new Vector2(r.Right, r.Bottom)).LineTo(new Vector2(r.Left, r.Bottom)).Close();
    }

    /// <summary>Gets the rectangle that a path is, when its sides are parallel to the axes.</summary>
    internal static bool TryGetRectangle(Path path, out RectangleF rectangle)
    {
        rectangle = default;
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        ReadOnlySpan<Vector2> p = path.Points;
        if (p.Length is not (4 or 5) || verbs.Length is not (4 or 5 or 6) || verbs[0] != PathVerb.MoveTo || (p.Length == 5 && p[4] != p[0]))
        {
            return false;
        }

        for (int i = 1; i < verbs.Length; i++)
        {
            if (verbs[i] != PathVerb.LineTo && !(verbs[i] == PathVerb.Close && i == verbs.Length - 1))
            {
                return false;
            }
        }

        bool horizontalFirst = p[0].Y == p[1].Y && p[1].X == p[2].X && p[2].Y == p[3].Y && p[3].X == p[0].X;
        bool verticalFirst = p[0].X == p[1].X && p[1].Y == p[2].Y && p[2].X == p[3].X && p[3].Y == p[0].Y;
        if (!horizontalFirst && !verticalFirst)
        {
            return false;
        }

        rectangle = RectangleF.FromEdges(
            Math.Min(p[0].X, p[2].X), Math.Min(p[0].Y, p[2].Y), Math.Max(p[0].X, p[2].X), Math.Max(p[0].Y, p[2].Y));
        return true;
    }

    private static bool TryCombine(RectangleF[] a, RectangleF[] b, RegionOperation operation, out ClipRegion? result)
    {
        result = null;
        List<RectangleF>? rectangles;
        switch (operation)
        {
            case RegionOperation.And:
                if ((long)a.Length * b.Length > MaxRectangles * 16L)
                {
                    return false;
                }

                rectangles = [];
                foreach (RectangleF x in a)
                {
                    foreach (RectangleF y in b)
                    {
                        if (RectangleF.Intersect(x, y) is { IsEmpty: false } common)
                        {
                            rectangles.Add(common);
                        }
                    }
                }

                break;
            case RegionOperation.Exclude:
                if (!TrySubtract(a, b, out rectangles))
                {
                    return false;
                }

                break;
            case RegionOperation.Or:
                if (!TrySubtract(b, a, out rectangles))
                {
                    return false;
                }

                rectangles.InsertRange(0, a);
                break;
            default:
                if (!TrySubtract(a, b, out rectangles) || !TrySubtract(b, a, out List<RectangleF>? others))
                {
                    return false;
                }

                rectangles.AddRange(others);
                break;
        }

        if (rectangles.Count > MaxRectangles)
        {
            return false;
        }

        result = rectangles.Count == 0 ? Empty : new ClipRegion([.. rectangles]);
        return true;
    }

    // Splits every rectangle around the ones to take away: above, below, left and right of the common part.
    private static bool TrySubtract(IReadOnlyList<RectangleF> from, IReadOnlyList<RectangleF> holes, out List<RectangleF> result)
    {
        result = [.. from];
        long work = 0;
        foreach (RectangleF hole in holes)
        {
            work += result.Count;
            if (result.Count > MaxRectangles || work > MaxRectangles * 64L)
            {
                return false;
            }

            var next = new List<RectangleF>(result.Count + 4);
            foreach (RectangleF r in result)
            {
                if (RectangleF.Intersect(r, hole) is not { IsEmpty: false } common)
                {
                    next.Add(r);
                    continue;
                }

                AddEdges(next, r.Left, r.Top, r.Right, common.Top);
                AddEdges(next, r.Left, common.Top, common.Left, common.Bottom);
                AddEdges(next, common.Right, common.Top, r.Right, common.Bottom);
                AddEdges(next, r.Left, common.Bottom, r.Right, r.Bottom);
            }

            result = next;
        }

        return true;
    }

    private static void AddEdges(List<RectangleF> list, float left, float top, float right, float bottom)
    {
        if (right > left && bottom > top)
        {
            list.Add(RectangleF.FromEdges(left, top, right, bottom));
        }
    }
}
