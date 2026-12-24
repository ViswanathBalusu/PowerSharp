// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The segments that the sweep line of <see cref="SweepLine"/> meets, in their order along it from below: a balanced search tree (a treap whose priorities are a
/// fixed sequence, so that a run repeats) that also links every segment with its neighbors and sums the weights of each subtree.
/// </summary>
internal sealed class SweepOrder
{
    private const int None = -1;

    private Node[] _nodes = [];
    private int[] _nodeOf = [];
    private int _count;
    private int _free = None;
    private int _root = None;
    private uint _seed;

    /// <summary>Gets the number of places in the tables, for the decision to keep them.</summary>
    public int Capacity => Math.Max(_nodes.Length, _nodeOf.Length);

    /// <summary>Empties the order for segments with the indices below a number.</summary>
    public void Reset(int segments)
    {
        if (_nodeOf.Length < segments)
        {
            _nodeOf = new int[Math.Max(segments, Math.Min(2 * _nodeOf.Length, Array.MaxLength))];
        }

        _count = 0;
        _free = None;
        _root = None;
        _seed = 0;
    }

    /// <summary>Inserts a segment by the place of its start point; of segments through that point, the flatter one is below, and of those on one line the one with the smaller index.</summary>
    /// <param name="segments">All segments; none of those in the order is vertical.</param>
    /// <param name="segment">The index of the new segment.</param>
    public void Insert(ReadOnlySpan<SweepSegment> segments, int segment)
    {
        ref readonly SweepSegment s = ref segments[segment];
        int parent = None;
        int below = None;
        int above = None;
        int at = _root;
        while (at != None)
        {
            ref Node node = ref _nodes[at];
            node.Sum += s.Weight;
            parent = at;
            if (IsBelow(segments, in s, segment, node.Segment))
            {
                above = at;
                at = node.Left;
            }
            else
            {
                below = at;
                at = node.Right;
            }
        }

        int added = Allocate();
        _nodes[added] = new Node { Segment = segment, Sum = s.Weight, Weight = s.Weight, Left = None, Right = None, Parent = parent, Below = below, Above = above, Priority = NextPriority() };
        _nodeOf[segment] = added;
        if (below != None)
        {
            _nodes[below].Above = added;
        }

        if (above != None)
        {
            _nodes[above].Below = added;
        }

        if (parent == None)
        {
            _root = added;
            return;
        }

        // The last step went left exactly when the parent is the neighbor above.
        if (parent == above)
        {
            _nodes[parent].Left = added;
        }
        else
        {
            _nodes[parent].Right = added;
        }

        while (_nodes[added].Parent != None && _nodes[_nodes[added].Parent].Priority < _nodes[added].Priority)
        {
            RotateUp(added);
        }
    }

    /// <summary>Removes a segment.</summary>
    public void Remove(int segment)
    {
        int at = _nodeOf[segment];
        while (_nodes[at].Left != None && _nodes[at].Right != None)
        {
            int left = _nodes[at].Left;
            int right = _nodes[at].Right;
            RotateUp(_nodes[left].Priority > _nodes[right].Priority ? left : right);
        }

        Node node = _nodes[at];
        int child = node.Left != None ? node.Left : node.Right;
        if (child != None)
        {
            _nodes[child].Parent = node.Parent;
        }

        Replace(node.Parent, at, child);
        for (int up = node.Parent; up != None; up = _nodes[up].Parent)
        {
            _nodes[up].Sum -= node.Weight;
        }

        if (node.Below != None)
        {
            _nodes[node.Below].Above = node.Above;
        }

        if (node.Above != None)
        {
            _nodes[node.Above].Below = node.Below;
        }

        _nodes[at].Parent = _free;
        _free = at;
    }

    /// <summary>Exchanges two neighbors.</summary>
    /// <param name="lower">The lower segment, which becomes the upper one.</param>
    /// <param name="upper">The segment next above it. Both have weights that nobody reads until the order is reset.</param>
    public void Swap(int lower, int upper)
    {
        int a = _nodeOf[lower];
        int b = _nodeOf[upper];
        _nodes[a].Segment = upper;
        _nodes[b].Segment = lower;
        _nodeOf[lower] = b;
        _nodeOf[upper] = a;
    }

    /// <summary>Gets the segment next below another, or −1.</summary>
    public int Below(int segment)
    {
        int node = _nodes[_nodeOf[segment]].Below;
        return node == None ? None : _nodes[node].Segment;
    }

    /// <summary>Gets the segment next above another, or −1.</summary>
    public int Above(int segment)
    {
        int node = _nodes[_nodeOf[segment]].Above;
        return node == None ? None : _nodes[node].Segment;
    }

    /// <summary>Gets the lowest segment that passes above a point, or −1.</summary>
    public int FirstAbove(ReadOnlySpan<SweepSegment> segments, int x, int y)
    {
        int found = None;
        int at = _root;
        while (at != None)
        {
            ref readonly Node node = ref _nodes[at];
            if (segments[node.Segment].Side(x, y) < 0)
            {
                found = node.Segment;
                at = node.Left;
            }
            else
            {
                at = node.Right;
            }
        }

        return found;
    }

    /// <summary>Sums the weights of the segments below one.</summary>
    public int WeightBelow(int segment)
    {
        int at = _nodeOf[segment];
        int sum = SumOf(_nodes[at].Left);
        while (_nodes[at].Parent is int parent and not None)
        {
            if (_nodes[parent].Right == at)
            {
                sum += SumOf(_nodes[parent].Left) + _nodes[parent].Weight;
            }

            at = parent;
        }

        return sum;
    }

    /// <summary>Sums the weights of the segments that pass below a point.</summary>
    /// <param name="segments">All segments.</param>
    /// <param name="x">The x coordinate.</param>
    /// <param name="twiceY">Twice the y coordinate, which may lie halfway between two whole numbers.</param>
    public int WeightBelow(ReadOnlySpan<SweepSegment> segments, int x, long twiceY)
    {
        int sum = 0;
        int at = _root;
        while (at != None)
        {
            ref readonly Node node = ref _nodes[at];
            SweepSegment f = segments[node.Segment];
            long side = (((long)f.X1 - f.X0) * (twiceY - (2L * f.Y0))) - (((long)f.Y1 - f.Y0) * (2 * ((long)x - f.X0)));
            if (side > 0)
            {
                sum += SumOf(node.Left) + node.Weight;
                at = node.Right;
            }
            else
            {
                at = node.Left;
            }
        }

        return sum;
    }

    private static bool IsBelow(ReadOnlySpan<SweepSegment> segments, in SweepSegment s, int index, int other)
    {
        ref readonly SweepSegment t = ref segments[other];
        long side = t.Side(s.X0, s.Y0);
        if (side != 0)
        {
            return side < 0;
        }

        long turn = (((long)t.X1 - t.X0) * ((long)s.Y1 - s.Y0)) - (((long)t.Y1 - t.Y0) * ((long)s.X1 - s.X0));
        return turn != 0 ? turn < 0 : index < other;
    }

    private int SumOf(int node)
    {
        return node == None ? 0 : _nodes[node].Sum;
    }

    // Lifts a node over its parent and keeps the order.
    private void RotateUp(int at)
    {
        ref Node node = ref _nodes[at];
        int parent = node.Parent;
        ref Node up = ref _nodes[parent];
        int moved;
        if (up.Left == at)
        {
            moved = node.Right;
            up.Left = moved;
            node.Right = parent;
        }
        else
        {
            moved = node.Left;
            up.Right = moved;
            node.Left = parent;
        }

        if (moved != None)
        {
            _nodes[moved].Parent = parent;
        }

        int top = up.Parent;
        node.Parent = top;
        up.Parent = at;
        Replace(top, parent, at);
        node.Sum = up.Sum;
        up.Sum = SumOf(up.Left) + SumOf(up.Right) + up.Weight;
    }

    private void Replace(int parent, int child, int next)
    {
        if (parent == None)
        {
            _root = next;
        }
        else if (_nodes[parent].Left == child)
        {
            _nodes[parent].Left = next;
        }
        else
        {
            _nodes[parent].Right = next;
        }
    }

    private int Allocate()
    {
        if (_free != None)
        {
            int free = _free;
            _free = _nodes[free].Parent;
            return free;
        }

        if (_count == _nodes.Length)
        {
            Array.Resize(ref _nodes, Math.Max(16, 2 * _count));
        }

        return _count++;
    }

    // SplitMix32 (Steele, Lea and Flood): well spread, and the same in every run.
    private uint NextPriority()
    {
        _seed += 0x9E37_79B9;
        uint z = _seed;
        z = (z ^ (z >> 16)) * 0x85EB_CA6B;
        z = (z ^ (z >> 13)) * 0xC2B2_AE35;
        return z ^ (z >> 16);
    }

    private struct Node
    {
        public int Segment;
        public int Weight;
        public int Sum;
        public int Left;
        public int Right;
        public int Parent;
        public int Below;
        public int Above;
        public uint Priority;
    }
}
