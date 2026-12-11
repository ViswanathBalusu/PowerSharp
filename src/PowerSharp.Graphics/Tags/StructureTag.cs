// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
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
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is not a defined value, or <paramref name="boundingBox"/> is not finite or has a negative size.</exception>
    /// <exception cref="ArgumentException"><paramref name="language"/> is not a well-formed BCP 47 tag, or <paramref name="associatedContent"/> holds a <see langword="null"/> item.</exception>
    public StructureTag(
        StructureRole role,
        string? alternateText = null,
        string? actualText = null,
        string? language = null,
        string? title = null,
        RectangleF? boundingBox = null,
        IEnumerable<AssociatedContent>? associatedContent = null)
    {
        if ((uint)role > (uint)StructureRole.Note)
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

    /// <summary>Gets the number of bytes of all associated content items together.</summary>
    internal long AssociatedContentBytes { get; }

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

        foreach (AssociatedContent item in AssociatedContent)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the role and the number of associated content items with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>StructureTag Formula, 1 associated content</c>.</returns>
    public override string ToString()
    {
        return AssociatedContent.Length == 0
            ? string.Create(CultureInfo.InvariantCulture, $"StructureTag {Role}")
            : string.Create(CultureInfo.InvariantCulture, $"StructureTag {Role}, {AssociatedContent.Length} associated content");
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
