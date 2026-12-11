// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The links and colors of the sibling tree of one storage, by position in the sorted list of its entries: the result of
/// <see cref="CfbTreeBuilder"/>. A link is the position of another sibling, or <see cref="None"/>.
/// </summary>
internal sealed class CfbSiblingTree
{
    /// <summary>The link that stands for "no sibling" (the writer stores it as <c>NOSTREAM</c>).</summary>
    public const int None = -1;

    private readonly int[] _left;
    private readonly int[] _right;
    private readonly CfbNodeColor[] _colors;

    internal CfbSiblingTree(int root, int[] left, int[] right, CfbNodeColor[] colors, int height)
    {
        Root = root;
        _left = left;
        _right = right;
        _colors = colors;
        Height = height;
    }

    /// <summary>Gets the position of the root of the tree, which the storage entry stores as its child; <see cref="None"/> when there are no siblings.</summary>
    public int Root { get; }

    /// <summary>Gets the number of nodes.</summary>
    public int Count => _colors.Length;

    /// <summary>Gets the number of levels of the tree: 0 for no node, 1 for a single node.</summary>
    public int Height { get; }

    /// <summary>Gets the position of the left child of a node, the node with the smaller name, or <see cref="None"/>.</summary>
    /// <param name="position">The position of the node in the sorted list.</param>
    /// <returns>The position of the left child.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not a node.</exception>
    public int GetLeft(int position)
    {
        return _left[position];
    }

    /// <summary>Gets the position of the right child of a node, the node with the larger name, or <see cref="None"/>.</summary>
    /// <param name="position">The position of the node in the sorted list.</param>
    /// <returns>The position of the right child.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not a node.</exception>
    public int GetRight(int position)
    {
        return _right[position];
    }

    /// <summary>Gets the color of a node.</summary>
    /// <param name="position">The position of the node in the sorted list.</param>
    /// <returns>The color.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not a node.</exception>
    public CfbNodeColor GetColor(int position)
    {
        return _colors[position];
    }
}

/// <summary>
/// Links the sorted entries of a storage into a balanced binary search tree with valid red-black colors, the way a writer has to store
/// them ([MS-CFB] section 2.6.4, spec 06 FR-PKG-362 and section 6.11).
/// </summary>
/// <remarks>
/// <para>
/// The entries of a storage are in the order of <see cref="CfbNameComparer"/>; entry <c>i</c> of <c>n</c> is a node whose left subtree
/// holds the entries before it and whose right subtree holds the entries after it. The shape is a function of <c>n</c> alone: the
/// root of a range is its upper middle entry, so that the left subtree has the same number of nodes as the right one or one more.
/// Every level is full except possibly the last, which is what makes the tree balanced, and its height is the smallest one that
/// holds <c>n</c> nodes.
/// </para>
/// <para>
/// The colors follow from the shape. When the tree is perfect (<c>n + 1</c> is a power of two) every node is black. Otherwise the
/// nodes of the last level are red and all the others black: every path from the root to a missing child then passes the same number
/// of black nodes (the number of full levels), the root is black, and a red node has no children and therefore no red child. The
/// result depends only on the number of entries, so identical input always gives identical bytes (FR-PKG-365).
/// </para>
/// <para>
/// The builder builds the tree with an explicit stack and arrays of one entry each, and nothing else: it neither sorts nor reads the
/// names of the entries (the overload that takes names only verifies the order), and it keeps no state.
/// </para>
/// </remarks>
internal static class CfbTreeBuilder
{
    /// <summary>Builds the tree of <paramref name="count"/> sorted siblings.</summary>
    /// <param name="count">The number of siblings; 0 gives an empty tree.</param>
    /// <returns>The links and colors by position.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public static CfbSiblingTree Build(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            return new CfbSiblingTree(CfbSiblingTree.None, [], [], [], 0);
        }

        int[] left = new int[count];
        int[] right = new int[count];
        var colors = new CfbNodeColor[count];

        // The last level is full when count + 1 is a power of two; then there is nothing to color red.
        int lastLevel = BitOperations.Log2((uint)count);
        bool perfect = (count & (count + 1)) == 0;

        int root = CfbSiblingTree.None;
        var pending = new Stack<Pending>();
        pending.Push(new Pending(0, count - 1, 0, CfbSiblingTree.None, IsLeft: false));
        while (pending.Count > 0)
        {
            Pending range = pending.Pop();
            int middle = range.Low + ((range.High - range.Low + 1) / 2);
            colors[middle] = range.Depth == lastLevel && !perfect ? CfbNodeColor.Red : CfbNodeColor.Black;
            left[middle] = CfbSiblingTree.None;
            right[middle] = CfbSiblingTree.None;
            if (range.Parent == CfbSiblingTree.None)
            {
                root = middle;
            }
            else if (range.IsLeft)
            {
                left[range.Parent] = middle;
            }
            else
            {
                right[range.Parent] = middle;
            }

            if (range.Low < middle)
            {
                pending.Push(new Pending(range.Low, middle - 1, range.Depth + 1, middle, IsLeft: true));
            }

            if (middle < range.High)
            {
                pending.Push(new Pending(middle + 1, range.High, range.Depth + 1, middle, IsLeft: false));
            }
        }

        return new CfbSiblingTree(root, left, right, colors, lastLevel + 1);
    }

    /// <summary>Builds the tree of siblings whose names are given in order, after checking the order.</summary>
    /// <param name="sortedNames">The names, strictly ascending under <see cref="CfbNameComparer"/>; equal names are not allowed.</param>
    /// <returns>The links and colors by position in <paramref name="sortedNames"/>.</returns>
    /// <exception cref="ArgumentException">Two neighbouring names are not in strictly ascending order, which includes a duplicate.</exception>
    public static CfbSiblingTree Build(ReadOnlySpan<string> sortedNames)
    {
        for (int index = 1; index < sortedNames.Length; index++)
        {
            if (CfbNameComparer.CompareNames(sortedNames[index - 1], sortedNames[index]) >= 0)
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The names at positions {index - 1} and {index} are not in strictly ascending CFB order."),
                    nameof(sortedNames));
            }
        }

        return Build(sortedNames.Length);
    }

    // A range of positions that still has to get its root, with the node it hangs from.
    private readonly record struct Pending(int Low, int High, int Depth, int Parent, bool IsLeft);
}
