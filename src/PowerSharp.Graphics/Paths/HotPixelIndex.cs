// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Finds the hot pixels of <see cref="SweepLine"/> that a segment passes through. The points are kept in the order of a Z curve under a tree of bounding boxes, so
/// a query looks at the boxes along the segment only, also when it is long and slanted.
/// </summary>
internal sealed class HotPixelIndex
{
    private const int LeafSize = 8;
    private const int Fanout = 4;

    private readonly List<int> _levels = [];
    private GridPoint[] _points = [];
    private int[] _degrees = [];
    private int[] _order = [];
    private ulong[] _codes = [];
    private Box[] _boxes = [];
    private int _count;

    /// <summary>Gets the number of places in the tables, for the decision to keep them.</summary>
    public int Capacity => _points.Length;

    /// <summary>Gets the points in the order of x, then y; the position of a point is its number.</summary>
    public ReadOnlySpan<GridPoint> Points => _points.AsSpan(0, _count);

    /// <summary>Gets the number of segments that end at each point. A point without one is not hot.</summary>
    public Span<int> Degrees => _degrees.AsSpan(0, _count);

    /// <summary>Builds the index; every point is hot.</summary>
    /// <param name="points">The points in the order of x, then y, each one once.</param>
    public void Build(ReadOnlySpan<GridPoint> points)
    {
        _count = points.Length;
        if (_points.Length < _count)
        {
            int size = Math.Max(_count, Math.Min(2 * _points.Length, Array.MaxLength));
            _points = new GridPoint[size];
            _degrees = new int[size];
            _order = new int[size];
            _codes = new ulong[size];
        }

        points.CopyTo(_points);
        Degrees.Fill(1);
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        foreach (GridPoint point in points)
        {
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
        }

        for (int i = 0; i < _count; i++)
        {
            _codes[i] = Spread((uint)(points[i].X - minX)) | (Spread((uint)(points[i].Y - minY)) << 1);
            _order[i] = i;
        }

        _codes.AsSpan(0, _count).Sort(_order.AsSpan(0, _count));

        // Level 0 has a box for every LeafSize points, each next level one for every Fanout boxes, up to one box.
        _levels.Clear();
        int total = 0;
        int length = (_count + LeafSize - 1) / LeafSize;
        while (true)
        {
            _levels.Add(total);
            total += length;
            if (length <= 1)
            {
                break;
            }

            length = (length + Fanout - 1) / Fanout;
        }

        _levels.Add(total);
        if (_boxes.Length < total)
        {
            _boxes = new Box[Math.Max(total, 2 * _boxes.Length)];
        }

        _boxes.AsSpan(0, total).Fill(Box.Empty);
        for (int i = 0; i < _count; i++)
        {
            GridPoint point = _points[_order[i]];
            _boxes[i / LeafSize].Add(new Box(point.X, point.Y, point.X, point.Y));
        }

        for (int level = 1; level < _levels.Count - 1; level++)
        {
            for (int i = _levels[level - 1]; i < _levels[level]; i++)
            {
                _boxes[_levels[level] + ((i - _levels[level - 1]) / Fanout)].Add(_boxes[i]);
            }
        }
    }

    /// <summary>Gets the number of a point.</summary>
    public int IndexOf(GridPoint point)
    {
        int lo = 0;
        int hi = _count - 1;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            GridPoint at = _points[mid];
            if (at.X < point.X || (at.X == point.X && at.Y < point.Y))
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>Finds the hot pixels that the segment between two points meets, other than those of its ends, in the order in which it meets them.</summary>
    /// <param name="from">The number of the start, the smaller one.</param>
    /// <param name="to">The number of the end.</param>
    /// <param name="touched">Receives the pixels with their places along the segment.</param>
    public void Find(int from, int to, List<Touch> touched)
    {
        touched.Clear();
        var query = new Query(_points[from], _points[to]);
        Visit(_levels.Count - 2, 0, in query, from, to, touched);
        if (touched.Count > 1)
        {
            touched.Sort(static (a, b) => a.Along != b.Along ? a.Along.CompareTo(b.Along) : a.Point.CompareTo(b.Point));
        }
    }

    private void Visit(int level, int index, in Query query, int from, int to, List<Touch> touched)
    {
        if (!query.MayMeet(in _boxes[_levels[level] + index]))
        {
            return;
        }

        if (level > 0)
        {
            int end = Math.Min((index + 1) * Fanout, _levels[level] - _levels[level - 1]);
            for (int child = index * Fanout; child < end; child++)
            {
                Visit(level - 1, child, in query, from, to, touched);
            }

            return;
        }

        int last = Math.Min((index + 1) * LeafSize, _count);
        for (int i = index * LeafSize; i < last; i++)
        {
            int point = _order[i];
            if (point != from && point != to && _degrees[point] > 0 && query.Meets(_points[point], out long along))
            {
                touched.Add(new Touch(along, point));
            }
        }
    }

    // Puts a zero between the bits of a number.
    private static ulong Spread(uint value)
    {
        ulong x = value;
        x = (x | (x << 16)) & 0x0000_FFFF_0000_FFFF;
        x = (x | (x << 8)) & 0x00FF_00FF_00FF_00FF;
        x = (x | (x << 4)) & 0x0F0F_0F0F_0F0F_0F0F;
        x = (x | (x << 2)) & 0x3333_3333_3333_3333;
        return (x | (x << 1)) & 0x5555_5555_5555_5555;
    }

    /// <summary>A hot pixel that a segment meets.</summary>
    /// <param name="Along">The projection of its center on the direction of the segment.</param>
    /// <param name="Point">The number of the point.</param>
    internal readonly record struct Touch(long Along, int Point);

    private struct Box(int minX, int minY, int maxX, int maxY)
    {
        public static readonly Box Empty = new(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);

        public int MinX = minX;
        public int MinY = minY;
        public int MaxX = maxX;
        public int MaxY = maxY;

        public void Add(Box other)
        {
            MinX = Math.Min(MinX, other.MinX);
            MinY = Math.Min(MinY, other.MinY);
            MaxX = Math.Max(MaxX, other.MaxX);
            MaxY = Math.Max(MaxY, other.MaxY);
        }
    }

    private readonly struct Query
    {
        private readonly long _x0;
        private readonly long _y0;
        private readonly long _dx;
        private readonly long _dy;
        private readonly long _reach;
        private readonly int _minX;
        private readonly int _maxX;
        private readonly int _minY;
        private readonly int _maxY;

        public Query(GridPoint from, GridPoint to)
        {
            _x0 = from.X;
            _y0 = from.Y;
            _dx = (long)to.X - from.X;
            _dy = (long)to.Y - from.Y;
            _reach = _dx + Math.Abs(_dy);
            _minX = from.X;
            _maxX = to.X;
            _minY = Math.Min(from.Y, to.Y);
            _maxY = Math.Max(from.Y, to.Y);
        }

        // Whether a pixel with its center in a box can meet the segment: false when all of them lie on one side of it.
        public bool MayMeet(in Box box)
        {
            if (box.MinX > _maxX || box.MaxX < _minX || box.MinY > _maxY || box.MaxY < _minY)
            {
                return false;
            }

            long left = _dy * (box.MinX - _x0);
            long right = _dy * (box.MaxX - _x0);
            long least = (_dx * (box.MinY - _y0)) - Math.Max(left, right);
            long most = (_dx * (box.MaxY - _y0)) - Math.Min(left, right);
            return 2 * least <= _reach && 2 * most >= -_reach;
        }

        public bool Meets(GridPoint c, out long along)
        {
            // A cell of side 1 around a whole center meets the segment only when the center lies in the box of the segment.
            along = 0;
            if (c.X < _minX || c.X > _maxX || c.Y < _minY || c.Y > _maxY)
            {
                return false;
            }

            // Twice the orientation at the corner c + (ox, oy)/2 of the closed cell is 2·side + dx·oy − dy·ox, so the corners lie strictly
            // on both sides of the segment's line when |2·side| < |dx| + |dy| (dx >= 0). The segment's bounding box overlaps the cell, so
            // by separating axes the segment then crosses the cell's interior. When |2·side| equals |dx| + |dy|, which needs dx and dy
            // both nonzero (end points are on the grid, cell edges halfway between), the segment meets the closed cell at one corner
            // only: the half-open cell keeps its corner (−½, −½), which is the touching corner when 2·side is positive and dy negative.
            long x = c.X - _x0;
            long y = c.Y - _y0;
            long twiceSide = 2 * ((_dx * y) - (_dy * x));
            if (Math.Abs(twiceSide) < _reach || (twiceSide == _reach && _dy < 0))
            {
                along = (x * _dx) + (y * _dy);
                return true;
            }

            return false;
        }
    }
}
