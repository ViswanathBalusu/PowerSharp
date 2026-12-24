// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Inspection;

namespace PowerSharp.Sanitization;

/// <summary>One thing that <c>Sanitize</c> removed (spec 40 FR-ENH-082). It names elements and parts, never the data that was removed.</summary>
public sealed class SanitizeRemoval
{
    /// <summary>Creates a removal. The refs and part names are put in a canonical order without duplicates.</summary>
    /// <param name="category">The category that was selected.</param>
    /// <param name="refs">The refs that the removed elements had, or <see langword="null"/> for none.</param>
    /// <param name="partNames">The names of the removed or changed package parts, or <see langword="null"/> for none.</param>
    /// <param name="bytesFreed">The size of the removed parts in bytes; 0 when no part was removed.</param>
    /// <exception cref="ArgumentOutOfRangeException">The category is undefined or the size is negative.</exception>
    /// <exception cref="ArgumentException">A list has a <see langword="null"/> or empty entry.</exception>
    public SanitizeRemoval(SanitizeCategory category, IEnumerable<ElementRef>? refs = null, IEnumerable<string>? partNames = null, long bytesFreed = 0)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ArgumentOutOfRangeException(nameof(category), category, "The value is not a member of SanitizeCategory.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(bytesFreed);
        ElementRef[] refArray = refs is null ? [] : [.. refs];
        string[] partArray = partNames is null ? [] : [.. partNames];
        if (Array.IndexOf(refArray, null) >= 0)
        {
            throw new ArgumentException("The refs must not contain null.", nameof(refs));
        }

        if (Array.Exists(partArray, string.IsNullOrEmpty))
        {
            throw new ArgumentException("A part name must not be null or empty.", nameof(partNames));
        }

        Category = category;
        BytesFreed = bytesFreed;
        Refs = new ReadOnlyCollection<ElementRef>(InspectionOrder.SortDistinct(refArray, static r => r.ToString()));
        PartNames = new ReadOnlyCollection<string>(InspectionOrder.SortDistinct(partArray, static p => p));
    }

    /// <summary>Gets the category.</summary>
    public SanitizeCategory Category { get; }

    /// <summary>Gets the refs that the removed elements had.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the removed or changed package parts.</summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>Gets the size of the removed parts in bytes.</summary>
    public long BytesFreed { get; }

    /// <summary>Gets what the elements can no longer do without what was removed, in English, or <see langword="null"/> when nothing of that kind is to be said.</summary>
    public string? Note { get; internal init; }
}

/// <summary>Something of a selected category that a sanitize run could not remove. It says where and why, and nothing of what it holds.</summary>
public sealed class SanitizeRemainder
{
    internal SanitizeRemainder(SanitizeCategory category, string reason, IEnumerable<ElementRef>? refs = null, IEnumerable<string>? partNames = null)
    {
        Category = category;
        Reason = reason;
        Refs = Array.AsReadOnly(InspectionOrder.SortDistinct<ElementRef>(refs is null ? [] : [.. refs], static r => r.ToString()));
        PartNames = Array.AsReadOnly(InspectionOrder.SortDistinct<string>(partNames is null ? [] : [.. partNames], static p => p));
    }

    /// <summary>Gets the category that selected it.</summary>
    public SanitizeCategory Category { get; }

    /// <summary>Gets why it stays, in English.</summary>
    public string Reason { get; }

    /// <summary>Gets the refs of the elements concerned.</summary>
    public IReadOnlyList<ElementRef> Refs { get; }

    /// <summary>Gets the names of the parts concerned.</summary>
    public IReadOnlyList<string> PartNames { get; }
}

/// <summary>Every removal of one <c>Sanitize</c> call (spec 40 FR-ENH-082).</summary>
public sealed class SanitizeResult
{
    /// <summary>Creates a result. The removals are ordered by category, then by first ref and first part name.</summary>
    /// <param name="removals">The removals.</param>
    /// <exception cref="ArgumentNullException"><paramref name="removals"/> or one of its items is <see langword="null"/>.</exception>
    public SanitizeResult(IEnumerable<SanitizeRemoval> removals)
    {
        ArgumentNullException.ThrowIfNull(removals);
        SanitizeRemoval[] items = [.. removals];
        long total = 0;
        foreach (SanitizeRemoval item in items)
        {
            ArgumentNullException.ThrowIfNull(item, nameof(removals));
            total = checked(total + item.BytesFreed);
        }

        Array.Sort(items, static (left, right) =>
        {
            int result = left.Category.CompareTo(right.Category);
            result = result != 0 ? result : InspectionOrder.CompareLists(left.Refs.Count > 0 ? [left.Refs[0]] : [], right.Refs.Count > 0 ? [right.Refs[0]] : [], static (ElementRef a, ElementRef b) => InspectionOrder.CompareNatural(a.ToString(), b.ToString()));
            return result != 0 ? result : InspectionOrder.CompareNatural(left.PartNames.Count > 0 ? left.PartNames[0] : string.Empty, right.PartNames.Count > 0 ? right.PartNames[0] : string.Empty);
        });
        Removals = new ReadOnlyCollection<SanitizeRemoval>(items);
        BytesFreed = total;
    }

    internal SanitizeResult(IEnumerable<SanitizeRemoval> removals, IEnumerable<SanitizeRemainder> notRemoved)
        : this(removals)
    {
        NotRemoved = new ReadOnlyCollection<SanitizeRemainder>([.. notRemoved.OrderBy(static item => item.Category)]);
    }

    /// <summary>Gets what belongs to a selected category and could not be removed. The presentation is not free of a category that is listed here.</summary>
    public IReadOnlyList<SanitizeRemainder> NotRemoved { get; } = [];

    /// <summary>Gets the removals; empty when there was nothing to remove.</summary>
    public IReadOnlyList<SanitizeRemoval> Removals { get; }

    /// <summary>Gets the size of all removed parts in bytes.</summary>
    public long BytesFreed { get; }
}
