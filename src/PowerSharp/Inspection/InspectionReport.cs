// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Inspection;

/// <summary>
/// The result of inspecting a deck (spec 40 FR-ENH-080, FR-ENH-081): the categories that were inspected and the
/// <see cref="InspectionFinding"/> entries that were found in them.
/// </summary>
/// <remarks>
/// <para>
/// A report is immutable. It copies what it is given, puts the findings in canonical order (category, then refs, part names, count, size and
/// detail; see <see cref="InspectionFinding"/>) and keeps the inspected categories sorted and without duplicates, so the same findings always
/// give the same report whatever order the detectors produced them in. Knowing the inspected categories lets a reader tell "nothing found"
/// from "not looked at". Every finding belongs to an inspected category.
/// </para>
/// <para>
/// Two reports are equal when they inspected the same categories and have the same findings in the same order.
/// </para>
/// </remarks>
public sealed class InspectionReport : IEquatable<InspectionReport>
{
    private readonly InspectionCategory[] _inspected;

    private readonly InspectionFinding[] _findings;

    private ReadOnlyCollection<InspectionCategory>? _inspectedView;

    private ReadOnlyCollection<InspectionFinding>? _findingsView;

    /// <summary>Creates a report.</summary>
    /// <param name="inspectedCategories">The categories that were inspected; duplicates are ignored.</param>
    /// <param name="findings">The findings, in any order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inspectedCategories"/> or <paramref name="findings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="inspectedCategories"/> has a value that is not a member of <see cref="InspectionCategory"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="findings"/> has a <see langword="null"/> entry or a finding whose category is not among <paramref name="inspectedCategories"/>.
    /// </exception>
    public InspectionReport(IEnumerable<InspectionCategory> inspectedCategories, IEnumerable<InspectionFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(inspectedCategories);
        ArgumentNullException.ThrowIfNull(findings);

        var seen = new HashSet<InspectionCategory>();
        foreach (InspectionCategory category in inspectedCategories)
        {
            if (!Enum.IsDefined(category))
            {
                throw new ArgumentOutOfRangeException(nameof(inspectedCategories), category, "The value is not a member of InspectionCategory.");
            }

            seen.Add(category);
        }

        _inspected = [.. seen];
        Array.Sort(_inspected);

        _findings = [.. findings];
        for (int i = 0; i < _findings.Length; i++)
        {
            InspectionFinding finding = _findings[i];
            if (finding is null)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The finding at index {i} is null."), nameof(findings));
            }

            if (!seen.Contains(finding.Category))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The finding at index {i} has the category {finding.Category}, which was not inspected."),
                    nameof(findings));
            }
        }

        Array.Sort(_findings, InspectionFinding.Compare);
    }

    /// <summary>Gets the categories that were inspected, in the order of the enum and without duplicates.</summary>
    public IReadOnlyList<InspectionCategory> InspectedCategories => _inspectedView ??= new ReadOnlyCollection<InspectionCategory>(_inspected);

    /// <summary>Gets the findings in canonical order: by category, then by refs, part names, count, size and detail.</summary>
    public IReadOnlyList<InspectionFinding> Findings => _findingsView ??= new ReadOnlyCollection<InspectionFinding>(_findings);

    /// <summary>Gets the number of findings.</summary>
    public int Count => _findings.Length;

    /// <summary>Gets whether the report has no finding.</summary>
    public bool IsEmpty => _findings.Length == 0;

    /// <summary>Tells whether two reports are equal.</summary>
    /// <param name="left">The left report, or <see langword="null"/>.</param>
    /// <param name="right">The right report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or they inspected the same categories and have the same findings.</returns>
    public static bool operator ==(InspectionReport? left, InspectionReport? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two reports differ.</summary>
    /// <param name="left">The left report, or <see langword="null"/>.</param>
    /// <param name="right">The right report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are not equal.</returns>
    public static bool operator !=(InspectionReport? left, InspectionReport? right)
    {
        return !(left == right);
    }

    /// <summary>Returns the findings of one category, in the order of <see cref="Findings"/>.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The findings; empty when there are none or the category was not inspected.</returns>
    public IReadOnlyList<InspectionFinding> GetFindings(InspectionCategory category)
    {
        var result = new List<InspectionFinding>();
        foreach (InspectionFinding finding in _findings)
        {
            if (finding.Category == category)
            {
                result.Add(finding);
            }
        }

        return result;
    }

    /// <summary>
    /// Returns the total of <see cref="InspectionFinding.Count"/> over the findings of one category, the number that a summary of counts per
    /// category (FR-ENH-908) reports.
    /// </summary>
    /// <param name="category">The category.</param>
    /// <returns>The total; 0 when there are no findings. The sum saturates at <see cref="long.MaxValue"/>.</returns>
    public long GetTotalCount(InspectionCategory category)
    {
        long total = 0;
        foreach (InspectionFinding finding in _findings)
        {
            if (finding.Category == category)
            {
                total = finding.Count > long.MaxValue - total ? long.MaxValue : total + finding.Count;
            }
        }

        return total;
    }

    /// <summary>Tells whether this report equals another: the same inspected categories and the same findings in the same order.</summary>
    /// <param name="other">The other report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals([NotNullWhen(true)] InspectionReport? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (_inspected.AsSpan().SequenceEqual(other._inspected) && _findings.AsSpan().SequenceEqual(other._findings)));
    }

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return Equals(obj as InspectionReport);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (InspectionCategory category in _inspected)
        {
            hash.Add(category);
        }

        foreach (InspectionFinding finding in _findings)
        {
            hash.Add(finding);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns a short description, for example <c>InspectionReport: 3 findings</c>.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"InspectionReport: {_findings.Length} finding{(_findings.Length == 1 ? string.Empty : "s")}");
    }
}
