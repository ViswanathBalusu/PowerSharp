// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// The interval structure of the dependency graph (spec 16 section 6.12.2, FR-CHM-320): the rectangles of one worksheet that formulas refer to,
/// each with the number of its owner, so that the owners of the rectangles that hold a cell, or that meet a range, are found without expanding a
/// rectangle into its cells. A whole-column reference such as <c>A:A</c> is one entry, not 1,048,576.
/// </summary>
/// <remarks>
/// <para>
/// A rectangle is kept in one of two interval trees: by its rows, with its columns checked on each hit, or by its columns, with its rows checked.
/// It goes to the tree of the dimension in which it covers the smaller share of the grid, so a whole column (one column of 16,384, every row) is
/// found by its column and a whole row by its row. Each tree is a treap ordered by the low end of the interval, with the highest high end of each
/// subtree, so a stabbing query visits O(log n + k) nodes, where k is the number of rectangles whose interval in the indexed dimension holds the
/// point. The priorities come from a fixed mixing function of the insertion count, so the shape of the trees, and the order in which a query
/// returns the owners, depend only on the sequence of edits.
/// </para>
/// <para>
/// An owner may hold several rectangles, and a rectangle is stored once per owner: adding a rectangle that the owner already holds is ignored.
/// Queries append owners in no promised order and may append one owner several times; callers sort and remove duplicates. The index is not safe
/// for concurrent use.
/// </para>
/// </remarks>
internal sealed class RangeIntervalIndex
{
    private readonly IntervalTree _byRows = new();
    private readonly IntervalTree _byColumns = new();

    /// <summary>Gets the number of rectangles in the index.</summary>
    internal int Count => _byRows.Count + _byColumns.Count;

    /// <summary>Adds a rectangle of an owner.</summary>
    /// <param name="range">The rectangle, inside the grid.</param>
    /// <param name="owner">The owner.</param>
    /// <returns><see langword="false"/> when the owner already held the rectangle.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is empty or outside the grid.</exception>
    internal bool Add(GridRange range, int owner)
    {
        Check(range);
        return ByColumns(range)
            ? _byColumns.Insert(range.FirstColumn, range.LastColumn, range.FirstRow, range.LastRow, owner)
            : _byRows.Insert(range.FirstRow, range.LastRow, range.FirstColumn, range.LastColumn, owner);
    }

    /// <summary>Removes a rectangle of an owner.</summary>
    /// <param name="range">The rectangle.</param>
    /// <param name="owner">The owner.</param>
    /// <returns><see langword="true"/> when the owner held the rectangle.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is empty or outside the grid.</exception>
    internal bool Remove(GridRange range, int owner)
    {
        Check(range);
        return ByColumns(range)
            ? _byColumns.Delete(range.FirstColumn, range.LastColumn, range.FirstRow, range.LastRow, owner)
            : _byRows.Delete(range.FirstRow, range.LastRow, range.FirstColumn, range.LastColumn, owner);
    }

    /// <summary>Appends the owners of every rectangle that holds a cell.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="owners">Receives the owners.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owners"/> is <see langword="null"/>.</exception>
    internal void FindContaining(int row, int column, List<int> owners)
    {
        ArgumentNullException.ThrowIfNull(owners);
        _byRows.FindOverlapping(row, row, column, column, owners);
        _byColumns.FindOverlapping(column, column, row, row, owners);
    }

    /// <summary>Appends the owners of every rectangle that shares at least one cell with a range.</summary>
    /// <param name="range">The range.</param>
    /// <param name="owners">Receives the owners.</param>
    /// <exception cref="ArgumentNullException"><paramref name="owners"/> is <see langword="null"/>.</exception>
    internal void FindOverlapping(GridRange range, List<int> owners)
    {
        ArgumentNullException.ThrowIfNull(owners);
        _byRows.FindOverlapping(range.FirstRow, range.LastRow, range.FirstColumn, range.LastColumn, owners);
        _byColumns.FindOverlapping(range.FirstColumn, range.LastColumn, range.FirstRow, range.LastRow, owners);
    }

    // The dimension in which the rectangle covers the smaller share of the grid: columns / 16,384 against rows / 1,048,576.
    private static bool ByColumns(GridRange range)
    {
        long columns = (long)range.LastColumn - range.FirstColumn + 1;
        long rows = (long)range.LastRow - range.FirstRow + 1;
        return columns * SpreadsheetGrid.MaxRows < rows * SpreadsheetGrid.MaxColumns;
    }

    private static void Check(GridRange range)
    {
        if (range.FirstRow < 0 || range.FirstColumn < 0 || range.LastRow < range.FirstRow || range.LastColumn < range.FirstColumn
            || range.LastRow >= SpreadsheetGrid.MaxRows || range.LastColumn >= SpreadsheetGrid.MaxColumns)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "The range must hold at least one cell and lie inside the grid.");
        }
    }

    /// <summary>
    /// A treap of intervals [Low, High] with a secondary interval and an owner each, ordered by (Low, High, SecondaryLow, SecondaryHigh, Owner) and
    /// augmented with the highest High of every subtree. Nodes live in parallel arrays and freed slots are reused.
    /// </summary>
    private sealed class IntervalTree
    {
        private const int None = -1;

        private int[] _low = [];
        private int[] _high = [];
        private int[] _secondLow = [];
        private int[] _secondHigh = [];
        private int[] _owner = [];
        private int[] _maxHigh = [];
        private int[] _left = [];
        private int[] _right = [];
        private uint[] _priority = [];
        private int _root = None;
        private int _used;
        private int _free = None;
        private ulong _sequence;

        internal int Count { get; private set; }

        internal bool Insert(int low, int high, int secondLow, int secondHigh, int owner)
        {
            if (Find(low, high, secondLow, secondHigh, owner))
            {
                return false;
            }

            int node = Allocate(low, high, secondLow, secondHigh, owner);
            _root = InsertAt(_root, node);
            Count++;
            return true;
        }

        internal bool Delete(int low, int high, int secondLow, int secondHigh, int owner)
        {
            if (!Find(low, high, secondLow, secondHigh, owner))
            {
                return false;
            }

            _root = DeleteAt(_root, low, high, secondLow, secondHigh, owner);
            Count--;
            return true;
        }

        // Every interval that meets [low, high] in the indexed dimension and [secondLow, secondHigh] in the other one. A subtree is skipped when its
        // highest High is below low; the right subtree is skipped when the node starts after high, since every Low there is at least as large.
        internal void FindOverlapping(int low, int high, int secondLow, int secondHigh, List<int> owners)
        {
            if (_root == None)
            {
                return;
            }

            var pending = new Stack<int>();
            pending.Push(_root);
            while (pending.Count > 0)
            {
                int node = pending.Pop();
                if (_maxHigh[node] < low)
                {
                    continue;
                }

                if (_left[node] != None)
                {
                    pending.Push(_left[node]);
                }

                if (_low[node] > high)
                {
                    continue;
                }

                if (_high[node] >= low && _secondLow[node] <= secondHigh && _secondHigh[node] >= secondLow)
                {
                    owners.Add(_owner[node]);
                }

                if (_right[node] != None)
                {
                    pending.Push(_right[node]);
                }
            }
        }

        // SplitMix64 of the insertion count: a fixed, well-spread sequence of priorities.
        private static uint NextPriority(ulong sequence)
        {
            ulong z = sequence + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (uint)((z ^ (z >> 31)) >> 32);
        }

        private int Compare(int node, int low, int high, int secondLow, int secondHigh, int owner)
        {
            int order = low.CompareTo(_low[node]);
            if (order == 0)
            {
                order = high.CompareTo(_high[node]);
            }

            if (order == 0)
            {
                order = secondLow.CompareTo(_secondLow[node]);
            }

            if (order == 0)
            {
                order = secondHigh.CompareTo(_secondHigh[node]);
            }

            return order != 0 ? order : owner.CompareTo(_owner[node]);
        }

        private bool Find(int low, int high, int secondLow, int secondHigh, int owner)
        {
            int node = _root;
            while (node != None)
            {
                int order = Compare(node, low, high, secondLow, secondHigh, owner);
                if (order == 0)
                {
                    return true;
                }

                node = order < 0 ? _left[node] : _right[node];
            }

            return false;
        }

        private int Allocate(int low, int high, int secondLow, int secondHigh, int owner)
        {
            int node;
            if (_free != None)
            {
                node = _free;
                _free = _left[node];
            }
            else
            {
                if (_used == _low.Length)
                {
                    Grow();
                }

                node = _used++;
            }

            _low[node] = low;
            _high[node] = high;
            _secondLow[node] = secondLow;
            _secondHigh[node] = secondHigh;
            _owner[node] = owner;
            _maxHigh[node] = high;
            _left[node] = None;
            _right[node] = None;
            _priority[node] = NextPriority(_sequence++);
            return node;
        }

        private void Release(int node)
        {
            _left[node] = _free;
            _right[node] = None;
            _free = node;
        }

        private void Grow()
        {
            int size = _low.Length == 0 ? 8 : _low.Length * 2;
            Array.Resize(ref _low, size);
            Array.Resize(ref _high, size);
            Array.Resize(ref _secondLow, size);
            Array.Resize(ref _secondHigh, size);
            Array.Resize(ref _owner, size);
            Array.Resize(ref _maxHigh, size);
            Array.Resize(ref _left, size);
            Array.Resize(ref _right, size);
            Array.Resize(ref _priority, size);
        }

        private void Update(int node)
        {
            int max = _high[node];
            if (_left[node] != None)
            {
                max = Math.Max(max, _maxHigh[_left[node]]);
            }

            if (_right[node] != None)
            {
                max = Math.Max(max, _maxHigh[_right[node]]);
            }

            _maxHigh[node] = max;
        }

        private int RotateRight(int node)
        {
            int pivot = _left[node];
            _left[node] = _right[pivot];
            _right[pivot] = node;
            Update(node);
            Update(pivot);
            return pivot;
        }

        private int RotateLeft(int node)
        {
            int pivot = _right[node];
            _right[node] = _left[pivot];
            _left[pivot] = node;
            Update(node);
            Update(pivot);
            return pivot;
        }

        // The depth of a treap is O(log n) with high probability, so the recursion is shallow.
        private int InsertAt(int root, int node)
        {
            if (root == None)
            {
                return node;
            }

            if (Compare(root, _low[node], _high[node], _secondLow[node], _secondHigh[node], _owner[node]) < 0)
            {
                _left[root] = InsertAt(_left[root], node);
                if (_priority[_left[root]] > _priority[root])
                {
                    return RotateRight(root);
                }
            }
            else
            {
                _right[root] = InsertAt(_right[root], node);
                if (_priority[_right[root]] > _priority[root])
                {
                    return RotateLeft(root);
                }
            }

            Update(root);
            return root;
        }

        private int DeleteAt(int root, int low, int high, int secondLow, int secondHigh, int owner)
        {
            int order = Compare(root, low, high, secondLow, secondHigh, owner);
            if (order < 0)
            {
                _left[root] = DeleteAt(_left[root], low, high, secondLow, secondHigh, owner);
                Update(root);
                return root;
            }

            if (order > 0)
            {
                _right[root] = DeleteAt(_right[root], low, high, secondLow, secondHigh, owner);
                Update(root);
                return root;
            }

            int left = _left[root];
            int right = _right[root];
            if (left == None || right == None)
            {
                Release(root);
                return left == None ? right : left;
            }

            // Rotate the higher-priority child up and keep deleting below it.
            int top;
            if (_priority[left] > _priority[right])
            {
                top = RotateRight(root);
                _right[top] = DeleteAt(_right[top], low, high, secondLow, secondHigh, owner);
            }
            else
            {
                top = RotateLeft(root);
                _left[top] = DeleteAt(_left[top], low, high, secondLow, secondHigh, owner);
            }

            Update(top);
            return top;
        }
    }
}
