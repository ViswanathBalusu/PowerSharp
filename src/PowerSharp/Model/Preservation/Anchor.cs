// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp;

/// <summary>
/// The kinds of place at which a <see cref="PreservedPayload"/> sits inside the model node that carries it (spec 01
/// section 6.4, FR-ARC-020).
/// </summary>
public enum PreservedAnchorKind
{
    /// <summary>Before the known child at <see cref="PreservedAnchor.ChildIndex"/> of the node; an index equal to the child count means after all of them.</summary>
    BeforeChild,

    /// <summary>Directly after the known child at <see cref="PreservedAnchor.ChildIndex"/> of the node.</summary>
    AfterChild,

    /// <summary>Among the attributes of the node's element.</summary>
    Attributes,

    /// <summary>Inside the node's extension list (<c>extLst</c>).</summary>
    ExtensionList,

    /// <summary>On the part (or, for binary formats, the persist object) that the node represents, outside its element content.</summary>
    PartLevel,
}

/// <summary>
/// Where a <see cref="PreservedPayload"/> sits inside its owning node: one of the anchor kinds of spec 01 section 6.4 and,
/// for the two child-relative kinds, the position among the node's known children.
/// </summary>
/// <remarks>
/// <para>
/// Child indexes count the node's known children in the order its format writes them. An anchor is a position between two
/// children: <c>AfterChild(n)</c> and <c>BeforeChild(n + 1)</c> describe the same gap, but they differ in which child the
/// payload stays with when a known child is inserted into that gap or removed (see <c>ModelNode.Preserved</c>): a payload
/// stays with the child it names, so <c>AfterChild(n)</c> stays behind child <c>n</c> and <c>BeforeChild(n + 1)</c> stays in
/// front of child <c>n + 1</c>. A writer emits the payloads of a gap in the order <c>AfterChild(n)</c>, then
/// <c>BeforeChild(n + 1)</c>.
/// </para>
/// <para>The default value is <c>BeforeChild(0)</c>.</para>
/// </remarks>
public readonly record struct PreservedAnchor
{
    private readonly PreservedAnchorKind _kind;
    private readonly int _childIndex;

    private PreservedAnchor(PreservedAnchorKind kind, int childIndex)
    {
        _kind = kind;
        _childIndex = childIndex;
    }

    /// <summary>Gets the anchor for payloads among the attributes of the node's element.</summary>
    public static PreservedAnchor Attributes => new(PreservedAnchorKind.Attributes, 0);

    /// <summary>Gets the anchor for payloads inside the node's extension list.</summary>
    public static PreservedAnchor ExtensionList => new(PreservedAnchorKind.ExtensionList, 0);

    /// <summary>Gets the anchor for payloads that belong to the part or persist object of the node as a whole.</summary>
    public static PreservedAnchor PartLevel => new(PreservedAnchorKind.PartLevel, 0);

    /// <summary>Gets the kind of the anchor.</summary>
    public PreservedAnchorKind Kind => _kind;

    /// <summary>
    /// Gets the child position of <see cref="PreservedAnchorKind.BeforeChild"/> and <see cref="PreservedAnchorKind.AfterChild"/>
    /// anchors; 0 for the other kinds.
    /// </summary>
    public int ChildIndex => _childIndex;

    /// <summary>Gets a value indicating whether the anchor is relative to a known child (before or after).</summary>
    public bool IsChildRelative => _kind is PreservedAnchorKind.BeforeChild or PreservedAnchorKind.AfterChild;

    /// <summary>Creates an anchor in front of the known child at <paramref name="index"/>.</summary>
    /// <param name="index">The position of the child; the child count means after the last child.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public static PreservedAnchor BeforeChild(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new PreservedAnchor(PreservedAnchorKind.BeforeChild, index);
    }

    /// <summary>Creates an anchor directly after the known child at <paramref name="index"/>.</summary>
    /// <param name="index">The position of the child.</param>
    /// <returns>The anchor.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    public static PreservedAnchor AfterChild(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new PreservedAnchor(PreservedAnchorKind.AfterChild, index);
    }

    /// <summary>Returns a text such as <c>BeforeChild(2)</c> or <c>ExtensionList</c> for messages and tests.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return IsChildRelative
            ? _kind + "(" + _childIndex.ToString(CultureInfo.InvariantCulture) + ")"
            : _kind.ToString();
    }

    /// <summary>
    /// Returns the anchor after a known child was inserted at <paramref name="index"/>: an anchor stays with the child it
    /// names, so everything at or behind the insertion point moves up by one and an <c>AfterChild</c> of the child in front
    /// of the new one stays where it is.
    /// </summary>
    internal PreservedAnchor AfterChildInserted(int index)
    {
        if (!IsChildRelative || _childIndex < index)
        {
            return this;
        }

        return new PreservedAnchor(_kind, _childIndex + 1);
    }

    /// <summary>
    /// Returns the anchor after <paramref name="count"/> known children starting at <paramref name="start"/> were removed. An
    /// anchor behind the range moves down; one inside it, and an <c>AfterChild</c> of a removed child, fall to the gap where
    /// the range was and become <c>BeforeChild(start)</c>.
    /// </summary>
    internal PreservedAnchor AfterChildrenRemoved(int start, int count)
    {
        if (!IsChildRelative || count <= 0)
        {
            return this;
        }

        int end = start + count;
        if (_kind == PreservedAnchorKind.BeforeChild)
        {
            if (_childIndex <= start)
            {
                return this;
            }

            return new PreservedAnchor(_kind, _childIndex >= end ? _childIndex - count : start);
        }

        if (_childIndex < start)
        {
            return this;
        }

        if (_childIndex >= end)
        {
            return new PreservedAnchor(_kind, _childIndex - count);
        }

        // It followed a removed child: it now sits in the gap where the range was, in front of what follows the range. Writers
        // emit the payloads of a gap in list order within each anchor, so it stays behind the payloads that were in front of
        // the removed child (they share this anchor).
        return new PreservedAnchor(PreservedAnchorKind.BeforeChild, start);
    }
}
