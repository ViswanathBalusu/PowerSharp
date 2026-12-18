// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Sanitization;

namespace PowerSharp.Inspection;

/// <summary>
/// One finding of a document inspection (spec 40 FR-ENH-081): the <see cref="Category"/> of hidden data, where it is (<see cref="Refs"/>,
/// <see cref="PartNames"/>), how much of it there is (<see cref="Count"/>, <see cref="Bytes"/>) and the <see cref="SanitizeCategory"/> that
/// removes it.
/// </summary>
/// <remarks>
/// <para>
/// A finding is immutable and validated when it is created. The refs address elements of the inspected deck (spec 38 section 4); a finding
/// about the document as a whole uses <see cref="ElementRef.Deck"/> or no ref. The part names are the names of the package parts that hold the
/// data, as the package layer reports them (for example <c>/docProps/thumbnail.jpeg</c>). <see cref="Bytes"/> is taken from the package
/// directory and never from reading a payload (NFR-ENH-003).
/// </para>
/// <para>
/// The refs and the part names are put in a canonical order and exact duplicates are dropped when the finding is created, so the same data
/// always gives the same finding (FR-ENH-008 style determinism). The order is ordinal, except that runs of digits compare by value, so
/// <c>slide:9</c> comes before <c>slide:10</c>. Two findings are equal when all members are equal.
/// </para>
/// <para>
/// Findings that reach agents carry no values of personal data: <see cref="Detail"/> states counts, never the text of an author name or a
/// property.
/// </para>
/// </remarks>
public sealed class InspectionFinding : IEquatable<InspectionFinding>
{
    private readonly ElementRef[] _refs;

    private readonly string[] _partNames;

    private ReadOnlyCollection<ElementRef>? _refsView;

    private ReadOnlyCollection<string>? _partNamesView;

    /// <summary>Creates a finding.</summary>
    /// <param name="category">The kind of hidden data.</param>
    /// <param name="count">How many items the finding stands for (for example the number of comments); at least 1.</param>
    /// <param name="refs">The refs of the elements that hold the data, or <see langword="null"/> for none.</param>
    /// <param name="partNames">The names of the package parts that hold the data, or <see langword="null"/> for none.</param>
    /// <param name="bytes">The size of the data in bytes, taken from the package directory, or <see langword="null"/> when it has no size of its own.</param>
    /// <param name="detail">A short summary such as <c>12 comments by 3 authors</c>, or <see langword="null"/>. It never contains personal data itself.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="category"/> is not a member of <see cref="InspectionCategory"/>, <paramref name="count"/> is less than 1 or
    /// <paramref name="bytes"/> is negative.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="refs"/> or <paramref name="partNames"/> has a <see langword="null"/> or empty entry, or <paramref name="detail"/> is empty
    /// or only whitespace.
    /// </exception>
    public InspectionFinding(
        InspectionCategory category,
        long count,
        IEnumerable<ElementRef>? refs = null,
        IEnumerable<string>? partNames = null,
        long? bytes = null,
        string? detail = null)
    {
        // GetSanitizeCategory rejects an undefined category.
        SanitizeCategory = category.GetSanitizeCategory();
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1L);
        if (bytes is long size)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(size, nameof(bytes));
        }

        if (detail is not null && string.IsNullOrWhiteSpace(detail))
        {
            throw new ArgumentException("The detail must not be empty or whitespace; use null for none.", nameof(detail));
        }

        ElementRef[] refArray = refs is null ? [] : [.. refs];
        for (int i = 0; i < refArray.Length; i++)
        {
            if (refArray[i] is null)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The ref at index {i} is null."), nameof(refs));
            }
        }

        string[] partArray = partNames is null ? [] : [.. partNames];
        for (int i = 0; i < partArray.Length; i++)
        {
            if (string.IsNullOrEmpty(partArray[i]))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The part name at index {i} is null or empty."), nameof(partNames));
            }
        }

        Category = category;
        Count = count;
        Bytes = bytes;
        Detail = detail;
        _refs = InspectionOrder.SortDistinct(refArray, static r => r.ToString());
        _partNames = InspectionOrder.SortDistinct(partArray, static p => p);
    }

    /// <summary>Gets the kind of hidden data.</summary>
    public InspectionCategory Category { get; }

    /// <summary>Gets the sanitize option that removes the data (FR-ENH-081): <see cref="InspectionCategoryExtensions.GetSanitizeCategory(InspectionCategory)"/> of the category.</summary>
    public SanitizeCategory SanitizeCategory { get; }

    /// <summary>Gets how many items the finding stands for, for example the number of comments. It is at least 1.</summary>
    public long Count { get; }

    /// <summary>Gets the size of the data in bytes, from the package directory; <see langword="null"/> when the data has no size of its own (a hidden slide, for example).</summary>
    public long? Bytes { get; }

    /// <summary>Gets a short summary such as <c>12 comments by 3 authors</c>; <see langword="null"/> for none.</summary>
    public string? Detail { get; }

    /// <summary>Gets the refs of the elements that hold the data, in canonical order and without duplicates; empty for none.</summary>
    public IReadOnlyList<ElementRef> Refs => _refsView ??= new ReadOnlyCollection<ElementRef>(_refs);

    /// <summary>Gets the names of the package parts that hold the data, in canonical order and without duplicates; empty for none.</summary>
    public IReadOnlyList<string> PartNames => _partNamesView ??= new ReadOnlyCollection<string>(_partNames);

    /// <summary>Tells whether two findings are equal.</summary>
    /// <param name="left">The left finding, or <see langword="null"/>.</param>
    /// <param name="right">The right finding, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or all members are equal.</returns>
    public static bool operator ==(InspectionFinding? left, InspectionFinding? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two findings differ.</summary>
    /// <param name="left">The left finding, or <see langword="null"/>.</param>
    /// <param name="right">The right finding, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are not equal.</returns>
    public static bool operator !=(InspectionFinding? left, InspectionFinding? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether this finding equals another: every member is equal.</summary>
    /// <param name="other">The other finding, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals([NotNullWhen(true)] InspectionFinding? other)
    {
        return other is not null
            && (ReferenceEquals(this, other) || Compare(this, other) == 0);
    }

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return Equals(obj as InspectionFinding);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Category);
        hash.Add(Count);
        hash.Add(Bytes);
        hash.Add(Detail, StringComparer.Ordinal);
        foreach (ElementRef reference in _refs)
        {
            hash.Add(reference);
        }

        foreach (string name in _partNames)
        {
            hash.Add(name, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns a short description for logs and test output, for example <c>Comments x12 slide:257</c>.</summary>
    /// <returns>The text: the category, the count and the first ref or part name.</returns>
    public override string ToString()
    {
        string where = _refs.Length > 0 ? _refs[0].ToString() : _partNames.Length > 0 ? _partNames[0] : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{Category} x{Count} {where}").TrimEnd();
    }

    /// <summary>
    /// Orders two findings: by category, then by refs, part names, count, size and detail. The order is total and agrees with equality, so a
    /// sorted list of findings is the same for the same findings in any input order.
    /// </summary>
    /// <param name="left">The left finding.</param>
    /// <param name="right">The right finding.</param>
    /// <returns>A negative number when <paramref name="left"/> comes first, zero when they are equal, a positive number otherwise.</returns>
    internal static int Compare(InspectionFinding left, InspectionFinding right)
    {
        int result = left.Category.CompareTo(right.Category);
        if (result != 0)
        {
            return result;
        }

        result = InspectionOrder.CompareLists(left._refs, right._refs, static (a, b) => InspectionOrder.CompareNatural(a.ToString(), b.ToString()));
        if (result != 0)
        {
            return result;
        }

        result = InspectionOrder.CompareLists(left._partNames, right._partNames, InspectionOrder.CompareNatural);
        if (result != 0)
        {
            return result;
        }

        result = left.Count.CompareTo(right.Count);
        if (result != 0)
        {
            return result;
        }

        result = Comparer<long?>.Default.Compare(left.Bytes, right.Bytes);
        return result != 0 ? result : string.CompareOrdinal(left.Detail, right.Detail);
    }
}
