// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Graphics.Tags;

/// <summary>
/// A logical structure element of a page: its <see cref="Role"/>, the attributes that exporters write for accessibility, and associated
/// content such as the MathML of a formula (spec 03 section 4.8, FR-DLS-101). It is the resource that a <c>BeginTag</c> command refers to
/// by its <c>TagId</c>.
/// </summary>
/// <remarks>
/// <para>
/// Every attribute is optional and absence is not the empty string: an empty <see cref="AlternateText"/> says that the element needs no
/// alternate text (decorative content), while <see langword="null"/> says that none was given. <see cref="BoundingBox"/> is in page
/// space, in points.
/// </para>
/// <para>
/// <see cref="AssociatedContent"/> holds zero or more payloads, in order. PDF 2.0 export writes each as an associated file of the structure
/// element and HTML export inlines MathML; a backend that does not declare <c>StructureTags</c> ignores them. The display-list builder
/// checks the size of the payloads against the limits when the tag is added (<c>DisplayListBuilder.AddTag</c>).
/// </para>
/// <para>
/// <see cref="ReadingOrder"/> is an optional non-negative index (FR-DLS-104). Among the structure elements that have the same parent, the
/// indices that are present are unique; exporters order sibling structure elements by them and fall back to drawing order for the siblings
/// without an index. A single tag does not know its siblings, so <see cref="RequireUniqueReadingOrder"/> checks a set of siblings and
/// <see cref="OrderSiblings"/> checks it and returns the reading sequence.
/// </para>
/// <para>
/// <see cref="HeaderScope"/>, <see cref="RowSpan"/> and <see cref="ColumnSpan"/> are for the cells of tables and <see cref="ListNumbering"/> is for lists;
/// exporters ignore them on other roles.
/// </para>
/// <para>
/// A tag is immutable and compares by value; strings compare ordinally and floating-point fields by their bit pattern. Equal tags have
/// equal hash codes.
/// </para>
/// </remarks>
public sealed class StructureTag : IEquatable<StructureTag>
{
    /// <summary>Creates a structure tag.</summary>
    /// <param name="role">The role of the structure element.</param>
    /// <param name="alternateText">The alternate text, which may be empty, or <see langword="null"/> for none.</param>
    /// <param name="actualText">The actual text that the element stands for, which may be empty, or <see langword="null"/> for none.</param>
    /// <param name="language">The BCP 47 language tag of the element, or <see langword="null"/> for none.</param>
    /// <param name="title">The title of the element, which may be empty, or <see langword="null"/> for none.</param>
    /// <param name="boundingBox">The bounding box in page space (points), finite with a size that is not negative, or <see langword="null"/> for none.</param>
    /// <param name="associatedContent">The associated content items in order, or <see langword="null"/> for none; the sequence is copied.</param>
    /// <param name="readingOrder">The reading-order index among the sibling structure elements, zero or more, or <see langword="null"/> for none (FR-DLS-104).</param>
    /// <param name="headerScope">Which cells a header cell describes, or <see langword="null"/> when that is not given.</param>
    /// <param name="rowSpan">The number of rows that a cell takes, one or more, or <see langword="null"/> when that is not given, which means one.</param>
    /// <param name="columnSpan">The number of columns that a cell takes, one or more, or <see langword="null"/> when that is not given, which means one.</param>
    /// <param name="listNumbering">What the labels of a list are, or <see langword="null"/> when that is not given.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="role"/>, <paramref name="headerScope"/> or <paramref name="listNumbering"/> is not a defined value, <paramref name="boundingBox"/> is not
    /// finite or has a negative size, <paramref name="readingOrder"/> is negative, or <paramref name="rowSpan"/> or <paramref name="columnSpan"/> is below 1.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is not a well-formed BCP 47 tag, or <paramref name="associatedContent"/> holds a <see langword="null"/> item.</exception>
    public StructureTag(
        StructureRole role,
        string? alternateText = null,
        string? actualText = null,
        string? language = null,
        string? title = null,
        RectangleF? boundingBox = null,
        IEnumerable<AssociatedContent>? associatedContent = null,
        int? readingOrder = null,
        TableHeaderScope? headerScope = null,
        int? rowSpan = null,
        int? columnSpan = null,
        ListNumbering? listNumbering = null)
    {
        if ((uint)role > (uint)StructureRole.Annot)
        {
            throw new ArgumentOutOfRangeException(nameof(role), (int)role, "The value is not a defined StructureRole.");
        }

        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"'{language}' is not a well-formed BCP 47 language tag; pass null when the language is unknown."),
                nameof(language));
        }

        if (boundingBox is { } box)
        {
            PaintChecks.RequireRectangle(box, nameof(boundingBox), positiveSize: false);
        }

        if (readingOrder is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(readingOrder), readingOrder, "The reading-order index must not be negative; pass null for none.");
        }

        if (headerScope is { } scope && (uint)scope > (uint)TableHeaderScope.Both)
        {
            throw new ArgumentOutOfRangeException(nameof(headerScope), (int)scope, "The value is not a defined TableHeaderScope.");
        }

        if (listNumbering is { } numbering && (uint)numbering > (uint)Tags.ListNumbering.LowerAlpha)
        {
            throw new ArgumentOutOfRangeException(nameof(listNumbering), (int)numbering, "The value is not a defined ListNumbering.");
        }

        if (rowSpan is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(rowSpan), rowSpan, "A cell takes at least one row; pass null when the span is not given.");
        }

        if (columnSpan is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(columnSpan), columnSpan, "A cell takes at least one column; pass null when the span is not given.");
        }

        ImmutableArray<AssociatedContent> items = associatedContent is null ? [] : [.. associatedContent];
        long bytes = 0;
        foreach (AssociatedContent item in items)
        {
            if (item is null)
            {
                throw new ArgumentException("The associated content must not hold a null item.", nameof(associatedContent));
            }

            bytes += item.Length;
        }

        Role = role;
        AlternateText = alternateText;
        ActualText = actualText;
        Language = language;
        Title = title;
        BoundingBox = boundingBox;
        AssociatedContent = items;
        AssociatedContentBytes = bytes;
        ReadingOrder = readingOrder;
        HeaderScope = headerScope;
        RowSpan = rowSpan;
        ColumnSpan = columnSpan;
        ListNumbering = listNumbering;
    }

    /// <summary>Gets the role of the structure element.</summary>
    public StructureRole Role { get; }

    /// <summary>Gets the alternate text, which may be empty, or <see langword="null"/> when none was given.</summary>
    public string? AlternateText { get; }

    /// <summary>Gets the actual text that the element stands for, which may be empty, or <see langword="null"/> when none was given.</summary>
    public string? ActualText { get; }

    /// <summary>Gets the BCP 47 language tag of the element as given, or <see langword="null"/> when none was given.</summary>
    public string? Language { get; }

    /// <summary>Gets the title of the element, which may be empty, or <see langword="null"/> when none was given.</summary>
    public string? Title { get; }

    /// <summary>Gets the bounding box of the element in page space (points), or <see langword="null"/> when none was given.</summary>
    public RectangleF? BoundingBox { get; }

    /// <summary>Gets the associated content items in order; empty when there are none (FR-DLS-101).</summary>
    public ImmutableArray<AssociatedContent> AssociatedContent { get; }

    /// <summary>
    /// Gets the reading-order index among the sibling structure elements, or <see langword="null"/> when none was given; never negative
    /// (FR-DLS-104). Exporters order siblings by it and use drawing order for the siblings that have none.
    /// </summary>
    public int? ReadingOrder { get; }

    /// <summary>Gets which cells a header cell of a table describes, or <see langword="null"/> when that is not given.</summary>
    public TableHeaderScope? HeaderScope { get; }

    /// <summary>Gets the number of rows that a cell of a table takes, or <see langword="null"/> when that is not given, which means one.</summary>
    public int? RowSpan { get; }

    /// <summary>Gets the number of columns that a cell of a table takes, or <see langword="null"/> when that is not given, which means one.</summary>
    public int? ColumnSpan { get; }

    /// <summary>Gets what the labels of a list are, or <see langword="null"/> when that is not given.</summary>
    public ListNumbering? ListNumbering { get; }

    /// <summary>Gets whether the tag has an attribute that version 1.2 of the binary form added.</summary>
    internal bool HasTableOrListAttributes => HeaderScope is not null || RowSpan is not null || ColumnSpan is not null || ListNumbering is not null;

    /// <summary>Gets the number of bytes of all associated content items together.</summary>
    internal long AssociatedContentBytes { get; }

    /// <summary>
    /// Checks that the reading-order indices that are present among a set of sibling structure elements are unique (FR-DLS-104).
    /// Siblings without an index are not compared.
    /// </summary>
    /// <param name="siblings">The tags of the structure elements that have the same parent, in drawing order.</param>
    /// <exception cref="ArgumentException"><paramref name="siblings"/> holds a <see langword="null"/> item, or two siblings have the same reading-order index.</exception>
    public static void RequireUniqueReadingOrder(ReadOnlySpan<StructureTag> siblings)
    {
        _ = OrderSiblings(siblings);
    }

    /// <summary>
    /// Gives the order in which exporters write a set of sibling structure elements (FR-DLS-104): the siblings that have a reading-order
    /// index first, by ascending index, then the siblings without an index in drawing order. When no sibling has an index the result is
    /// the drawing order. Indices need not be consecutive.
    /// </summary>
    /// <param name="siblings">The tags of the structure elements that have the same parent, in drawing order.</param>
    /// <returns>The zero-based positions in <paramref name="siblings"/> in reading order; every position occurs once.</returns>
    /// <exception cref="ArgumentException"><paramref name="siblings"/> holds a <see langword="null"/> item, or two siblings have the same reading-order index.</exception>
    public static ImmutableArray<int> OrderSiblings(ReadOnlySpan<StructureTag> siblings)
    {
        int indexed = 0;
        for (int i = 0; i < siblings.Length; i++)
        {
            if (siblings[i] is null)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The sibling at position {i} is null."),
                    nameof(siblings));
            }

            if (siblings[i].ReadingOrder is not null)
            {
                indexed++;
            }
        }

        // The key holds the index in the high 32 bits and the drawing position in the low 32 bits; both are non-negative, so sorting the
        // keys sorts by index and the position only breaks ties, which are rejected below.
        long[] keys = new long[indexed];
        int[] result = new int[siblings.Length];
        int key = 0;
        int next = indexed;
        for (int i = 0; i < siblings.Length; i++)
        {
            if (siblings[i].ReadingOrder is { } order)
            {
                keys[key++] = ((long)order << 32) | (uint)i;
            }
            else
            {
                result[next++] = i;
            }
        }

        Array.Sort(keys);
        for (int k = 0; k < keys.Length; k++)
        {
            if (k > 0 && (keys[k] >> 32) == (keys[k - 1] >> 32))
            {
                throw new ArgumentException(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The siblings at positions {(int)keys[k - 1]} and {(int)keys[k]} have the same reading-order index {(int)(keys[k] >> 32)}; the indices of siblings must be unique."),
                    nameof(siblings));
            }

            result[k] = (int)keys[k];
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(result);
    }

    /// <summary>Tells whether two tags are equal.</summary>
    /// <param name="left">The first tag, or <see langword="null"/>.</param>
    /// <param name="right">The second tag, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or equal.</returns>
    public static bool operator ==(StructureTag? left, StructureTag? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two tags differ.</summary>
    /// <param name="left">The first tag, or <see langword="null"/>.</param>
    /// <param name="right">The second tag, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the tags are not equal.</returns>
    public static bool operator !=(StructureTag? left, StructureTag? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether another tag has the same role, attributes and associated content, comparing text ordinally and floating-point values bit by bit.</summary>
    /// <param name="other">The other tag, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the tags are equal.</returns>
    public bool Equals(StructureTag? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (Role != other.Role
            || !string.Equals(AlternateText, other.AlternateText, StringComparison.Ordinal)
            || !string.Equals(ActualText, other.ActualText, StringComparison.Ordinal)
            || !string.Equals(Language, other.Language, StringComparison.Ordinal)
            || !string.Equals(Title, other.Title, StringComparison.Ordinal)
            || !SameBox(BoundingBox, other.BoundingBox)
            || ReadingOrder != other.ReadingOrder
            || HeaderScope != other.HeaderScope
            || RowSpan != other.RowSpan
            || ColumnSpan != other.ColumnSpan
            || ListNumbering != other.ListNumbering
            || AssociatedContent.Length != other.AssociatedContent.Length)
        {
            return false;
        }

        for (int i = 0; i < AssociatedContent.Length; i++)
        {
            if (!AssociatedContent[i].Equals(other.AssociatedContent[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is StructureTag other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Role);
        hash.Add(AlternateText, StringComparer.Ordinal);
        hash.Add(ActualText, StringComparer.Ordinal);
        hash.Add(Language, StringComparer.Ordinal);
        hash.Add(Title, StringComparer.Ordinal);
        if (BoundingBox is { } box)
        {
            hash.Add(BitConverter.SingleToInt32Bits(box.X));
            hash.Add(BitConverter.SingleToInt32Bits(box.Y));
            hash.Add(BitConverter.SingleToInt32Bits(box.Width));
            hash.Add(BitConverter.SingleToInt32Bits(box.Height));
        }

        hash.Add(ReadingOrder);
        hash.Add(HeaderScope);
        hash.Add(RowSpan);
        hash.Add(ColumnSpan);
        hash.Add(ListNumbering);
        foreach (AssociatedContent item in AssociatedContent)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the role, the reading-order index and the number of associated content items with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>StructureTag Formula, 1 associated content</c> or <c>StructureTag Link, order 3</c>.</returns>
    public override string ToString()
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"StructureTag {Role}");
        if (ReadingOrder is { } order)
        {
            text = string.Create(CultureInfo.InvariantCulture, $"{text}, order {order}");
        }

        return AssociatedContent.Length == 0
            ? text
            : string.Create(CultureInfo.InvariantCulture, $"{text}, {AssociatedContent.Length} associated content");
    }

    private static bool SameBox(RectangleF? left, RectangleF? right)
    {
        if (left is not { } a)
        {
            return right is null;
        }

        return right is { } b
            && BitConverter.SingleToInt32Bits(a.X) == BitConverter.SingleToInt32Bits(b.X)
            && BitConverter.SingleToInt32Bits(a.Y) == BitConverter.SingleToInt32Bits(b.Y)
            && BitConverter.SingleToInt32Bits(a.Width) == BitConverter.SingleToInt32Bits(b.Width)
            && BitConverter.SingleToInt32Bits(a.Height) == BitConverter.SingleToInt32Bits(b.Height);
    }
}
