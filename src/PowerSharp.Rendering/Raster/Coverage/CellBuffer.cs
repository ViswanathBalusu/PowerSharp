// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Coverage;

/// <summary>
/// One cell (pixel) of the coverage walk: the signed vertical extent of the edge pieces inside it and their signed area term, both
/// accumulated in 1/256 pixel units (spec 25 section 6.3 step 3, FR-RAS-041, T25.01.03).
/// </summary>
/// <param name="Column">The column of the pixel.</param>
/// <param name="Cover">The sum of the signed heights dy of the pieces in the cell, in 1/256 pixel units, positive downward.</param>
/// <param name="Area">The sum of dy × (x_entry + x_exit) of the pieces in the cell, with x measured from the left side of the cell in 1/256 pixel units.</param>
internal readonly record struct Cell(int Column, int Cover, int Area);

/// <summary>
/// The cells of one path, stored per row in buffers rented from the memory budget of the render (spec 25 section 6.3 step 3, FR-RAS-041,
/// T25.01.03). <see cref="CellAccumulator"/> fills it; the row sweep of T25.01.04 reads it row by row, each row's cells in increasing
/// column order.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The cells of all rows live in one array of nodes; each row is a singly linked list through that array, kept sorted by
/// column, whose head is in a second array indexed by row. Adding to a cell that exists sums into it, so every (row, column) has at most
/// one cell. The last cell that was touched is remembered: an edge walks its cells in order, so consecutive pieces in the same cell, and
/// the next cell to the right in the same row, are found without searching the row. Nothing is allocated per cell; both arrays come from
/// the <see cref="BudgetedBufferPool"/> of the <see cref="ResourceBudget"/>, count against <c>MemoryBudgetBytes</c> (PS0511 when they
/// do not fit) and are kept from path to path by <see cref="Reset"/>, so that no managed memory is allocated per path once they have
/// grown to the largest one (NFR-RAS-003). <see cref="Dispose"/> returns them.
/// </para>
/// <para>
/// <b>Wide rows.</b> An edge that starts left of the last cell is searched for from the head of its row, which takes long in a row of thousands of cells. When the searches
/// of a path have passed <see cref="WalkLimit"/> cells, the buffer makes an index: for every block of columns of a row its first cell, from which a search goes on. Small paths
/// never have one, so they pay nothing for it.
/// </para>
/// <para>
/// <b>The box.</b> <see cref="Reset"/> sets the columns <c>[Left, Right)</c> and rows <c>[Top, Bottom)</c> that the buffer holds. A
/// contribution to a row outside them, or to a column at or right of <see cref="Right"/>, is dropped: it cannot change a pixel of the
/// box (the edge clipper leaves a piece that ends on the right side of the clip at x = <c>Right</c> × 256, and column <c>Right</c> is
/// outside). A contribution to a column left of <see cref="Left"/> lies completely left of the box, so it covers every pixel of the box
/// to its right by its whole height: it is added to column <see cref="Left"/> as cover with an area of 0.
/// </para>
/// <para>
/// <b>Arithmetic.</b> <c>Cover</c> and <c>Area</c> are <see cref="int"/> sums with wrap-around (unchecked) addition. Integer addition
/// modulo 2^32 is associative and commutative, so the result does not depend on the order of the edges, and it is exact whenever the
/// true value of C × 512 − area that the sweep forms is within the range of <see cref="int"/>: winding numbers up to 16,383 per pixel.
/// Every RID computes the same bits (RR-RAS-011).
/// </para>
/// <para>A buffer belongs to one render on one thread.</para>
/// </remarks>
internal sealed class CellBuffer : IDisposable
{
    // The size of the first node buffer: 1,024 cells, 16 KiB.
    private const int InitialCapacity = 1024;

    // The end of a row's list.
    private const int None = -1;

    // The cells that the searches of one path pass before the index is made; about the time that making it takes.
    private const int WalkLimit = 1 << 16;

    // The most blocks of the index, 4 MiB, and the fewest columns of a block as a power of two.
    private const long MaxBlocks = 1L << 20;
    private const int MinBlockShift = 4;

    private readonly ResourceBudget _budget;
    private RentedBuffer<Node>? _nodes;
    private RentedBuffer<int>? _heads;

    // The index: the first cell of each block of 1 << _blockShift columns, _blocks of them for each row. _blocks is 0 while there is no index.
    private RentedBuffer<int>? _firsts;
    private int _blocks;
    private int _blockShift;
    private long _walked;
    private int _count;
    private int _left;
    private int _top;
    private int _right;
    private int _bottom;

    // The last cell that was added to or created, and its row; None when there is none.
    private int _lastIndex = None;
    private int _lastRow;

    /// <summary>Initializes an empty buffer with an empty box.</summary>
    /// <param name="budget">The budget whose buffer pool the arrays are rented from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="budget"/> is <see langword="null"/>.</exception>
    internal CellBuffer(ResourceBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        _budget = budget;
    }

    /// <summary>Gets the first column of the box.</summary>
    internal int Left => _left;

    /// <summary>Gets the first row of the box.</summary>
    internal int Top => _top;

    /// <summary>Gets the column after the last column of the box; it and the columns right of it are outside.</summary>
    internal int Right => _right;

    /// <summary>Gets the row after the last row of the box.</summary>
    internal int Bottom => _bottom;

    /// <summary>Gets the number of cells in all rows.</summary>
    internal int Count => _count;

    /// <summary>Removes every cell and sets the box that the next cells belong to; the buffers stay rented.</summary>
    /// <param name="left">The first column.</param>
    /// <param name="top">The first row.</param>
    /// <param name="right">The column after the last; at least <paramref name="left"/>.</param>
    /// <param name="bottom">The row after the last; at least <paramref name="top"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="right"/> is less than <paramref name="left"/> or <paramref name="bottom"/> is less than <paramref name="top"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The row heads do not fit in the memory budget (PS0511 is reported first).</exception>
    internal void Reset(int left, int top, int right, int bottom)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(right, left);
        ArgumentOutOfRangeException.ThrowIfLessThan(bottom, top);
        long rows = (long)bottom - top;
        if (rows > Array.MaxLength)
        {
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, rows);
        }

        _count = 0;
        _blocks = 0;
        _walked = 0;
        _lastIndex = None;
        _left = left;
        _top = top;
        _right = right;
        _bottom = bottom;
        if (rows == 0)
        {
            return;
        }

        if (_heads is null || _heads.Length < rows)
        {
            _heads?.Dispose();
            _heads = null;
            _heads = _budget.Buffers.Rent<int>((int)rows);
        }

        _heads.Array.AsSpan(0, (int)rows).Fill(None);
    }

    /// <summary>
    /// Adds a contribution to the cell at (<paramref name="column"/>, <paramref name="row"/>), creating the cell when it does not exist.
    /// A row outside the box and a column at or right of <see cref="Right"/> are ignored; a column left of <see cref="Left"/> adds its cover
    /// to column <see cref="Left"/> with no area.
    /// </summary>
    /// <param name="column">The column.</param>
    /// <param name="row">The row.</param>
    /// <param name="cover">The signed height to add, in 1/256 pixel units.</param>
    /// <param name="area">The signed area term to add, dy × (x_entry + x_exit).</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The cells do not fit in the memory budget (PS0511 is reported first).</exception>
    internal void Add(int column, int row, int cover, int area)
    {
        if (row < _top || row >= _bottom || column >= _right)
        {
            return;
        }

        if (column < _left)
        {
            column = _left;
            area = 0;
        }

        Node[]? nodes = _nodes?.Array;
        int previous = None;
        int current = _heads!.Array[row - _top];
        if (_lastIndex != None && _lastRow == row)
        {
            ref Node last = ref nodes![_lastIndex];
            if (last.Column == column)
            {
                last.Cover = unchecked(last.Cover + cover);
                last.Area = unchecked(last.Area + area);
                return;
            }

            if (last.Column < column)
            {
                previous = _lastIndex;
                current = last.Next;
            }
        }

        if (_blocks != 0 && (previous == None || column - nodes![previous].Column > 1 << _blockShift))
        {
            FindInIndex(nodes!, column, row, ref previous, ref current);
        }

        int walked = 0;
        while (current != None && nodes![current].Column < column)
        {
            previous = current;
            current = nodes[current].Next;
            walked++;
        }

        _walked += walked;
        if (_blocks == 0 && _walked > WalkLimit)
        {
            MakeIndex(nodes!);
        }

        if (current != None && nodes![current].Column == column)
        {
            ref Node found = ref nodes[current];
            found.Cover = unchecked(found.Cover + cover);
            found.Area = unchecked(found.Area + area);
            _lastIndex = current;
            _lastRow = row;
            return;
        }

        nodes = _nodes is not null && _count < _nodes.Length ? nodes! : Grow();
        int index = _count++;
        nodes[index] = new Node(column, cover, area, current);
        if (previous == None)
        {
            _heads.Array[row - _top] = index;
        }
        else
        {
            nodes[previous].Next = index;
        }

        _lastIndex = index;
        _lastRow = row;
        if (_blocks != 0)
        {
            AddToIndex(nodes, index, row);
        }
    }

    /// <summary>Gets the cells of a row in increasing column order; a row outside the box has none.</summary>
    /// <param name="row">The row.</param>
    /// <returns>An enumerator over the cells.</returns>
    internal RowEnumerator GetRow(int row)
    {
        if (row < _top || row >= _bottom || _count == 0)
        {
            return new RowEnumerator(default, None);
        }

        return new RowEnumerator(_nodes!.Array.AsSpan(0, _count), _heads!.Array[row - _top]);
    }

    /// <summary>Returns the buffers to the pool. Later calls do nothing; using the buffer afterwards rents new ones.</summary>
    public void Dispose()
    {
        _nodes?.Dispose();
        _nodes = null;
        _heads?.Dispose();
        _heads = null;
        _firsts?.Dispose();
        _firsts = null;
        _blocks = 0;
        _walked = 0;
        _count = 0;
        _lastIndex = None;
        _left = 0;
        _top = 0;
        _right = 0;
        _bottom = 0;
    }

    // Moves a search to the last cell that the index knows in front of the column, or to the cell of the column. What the index does not know better stays.
    private void FindInIndex(Node[] nodes, int column, int row, ref int previous, ref int current)
    {
        ReadOnlySpan<int> firsts = _firsts!.Array.AsSpan((row - _top) * _blocks, _blocks);
        int block = (column - _left) >> _blockShift;
        int first = firsts[block];
        if (first != None && nodes[first].Column == column)
        {
            current = first;
            return;
        }

        if (first == None || nodes[first].Column > column)
        {
            int filled = firsts[..block].LastIndexOfAnyExcept(None);
            if (filled < 0)
            {
                return;
            }

            first = firsts[filled];
        }

        previous = first;
        current = nodes[first].Next;
    }

    private void AddToIndex(Node[] nodes, int index, int row)
    {
        ref int first = ref _firsts!.Array[((row - _top) * _blocks) + ((nodes[index].Column - _left) >> _blockShift)];
        if (first == None || nodes[first].Column > nodes[index].Column)
        {
            first = index;
        }
    }

    // Makes the index of the cells that there are. Its blocks are as narrow as its greatest size allows; for a box of so many rows that one block for each is too much, there is none.
    private void MakeIndex(Node[] nodes)
    {
        long rows = (long)_bottom - _top;
        long columns = (long)_right - _left;
        _walked = 0;
        if (rows > MaxBlocks)
        {
            return;
        }

        int shift = MinBlockShift;
        while ((((columns - 1) >> shift) + 1) * rows > MaxBlocks)
        {
            shift++;
        }

        int blocks = (int)((columns - 1) >> shift) + 1;
        int size = blocks * (int)rows;
        if (_firsts is null || _firsts.Length < size)
        {
            _firsts?.Dispose();
            _firsts = null;
            _firsts = _budget.Buffers.Rent<int>(size);
        }

        _firsts.Array.AsSpan(0, size).Fill(None);
        _blockShift = shift;
        _blocks = blocks;
        for (int row = _top; row < _bottom; row++)
        {
            for (int index = _heads!.Array[row - _top]; index != None; index = nodes[index].Next)
            {
                AddToIndex(nodes, index, row);
            }
        }
    }

    private Node[] Grow()
    {
        int capacity = _nodes is null ? InitialCapacity : _nodes.Length;
        long wanted = _nodes is null ? capacity : 2L * capacity;
        if (wanted > Array.MaxLength)
        {
            // No array can hold the cells, so the budget cannot either, whatever it is configured to.
            long configured = Math.Min(_budget.Limits.MemoryBudgetBytes, Array.MaxLength);
            _budget.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, configured, wanted);
        }

        RentedBuffer<Node> bigger = _budget.Buffers.Rent<Node>((int)wanted);
        if (_nodes is not null)
        {
            Array.Copy(_nodes.Array, bigger.Array, _count);
            _nodes.Dispose();
        }

        _nodes = bigger;
        return bigger.Array;
    }

    /// <summary>Walks the cells of one row in increasing column order.</summary>
    internal ref struct RowEnumerator
    {
        private readonly ReadOnlySpan<Node> _nodes;
        private int _next;
        private Cell _current;

        internal RowEnumerator(ReadOnlySpan<Node> nodes, int head)
        {
            _nodes = nodes;
            _next = head;
            _current = default;
        }

        /// <summary>Gets the current cell.</summary>
        public readonly Cell Current => _current;

        /// <summary>Returns this enumerator, so that a row can be walked with <see langword="foreach"/>.</summary>
        /// <returns>This enumerator.</returns>
        public readonly RowEnumerator GetEnumerator()
        {
            return this;
        }

        /// <summary>Moves to the next cell of the row.</summary>
        /// <returns><see langword="false"/> after the last cell.</returns>
        public bool MoveNext()
        {
            if (_next == None)
            {
                return false;
            }

            Node node = _nodes[_next];
            _current = new Cell(node.Column, node.Cover, node.Area);
            _next = node.Next;
            return true;
        }
    }

    // One cell and the index of the next cell of its row (None at the end).
    internal struct Node
    {
        internal int Column;
        internal int Cover;
        internal int Area;
        internal int Next;

        internal Node(int column, int cover, int area, int next)
        {
            Column = column;
            Cover = cover;
            Area = area;
            Next = next;
        }
    }
}
