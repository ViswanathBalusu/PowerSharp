// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Disclosure;
using PowerSharp.Primitives;

namespace PowerSharp.Inspection;

/// <summary>
/// The options of a document inspection (spec 40 FR-ENH-080): the categories to inspect and the thresholds of the text detectors.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. <see cref="Validate"/> checks the values. Two options are equal when
/// they select the same categories (in any order) and have the same thresholds.
/// </remarks>
public sealed record InspectionOptions : OptionsBase
{
    /// <summary>The default of <see cref="MinimumTextOpacity"/>: 10 percent.</summary>
    public static readonly Ratio DefaultMinimumTextOpacity = Ratio.FromPercent(10);

    private static readonly InspectionCategory[] s_all = [.. InspectionCategoryExtensions.All];

    private static readonly InspectionCategory[] s_default = Array.FindAll(s_all, static c => c != InspectionCategory.AiContentWithoutDisclosure);

    /// <summary>Gets every inspection category, in the order of the enum.</summary>
    public static IReadOnlyList<InspectionCategory> AllCategories { get; } = new ReadOnlyCollection<InspectionCategory>(s_all);

    /// <summary>
    /// Gets the categories that are inspected when <see cref="Categories"/> is not set: every category except
    /// <see cref="InspectionCategory.AiContentWithoutDisclosure"/>, which a disclosure policy turns on (FR-ENH-165, FR-ENH-914).
    /// </summary>
    public static IReadOnlyList<InspectionCategory> DefaultCategories { get; } = new ReadOnlyCollection<InspectionCategory>(s_default);

    /// <summary>The default of <see cref="MinimumTextSize"/>: 4 points.</summary>
    public static Length DefaultMinimumTextSize { get; } = Length.FromPoints(4);

    /// <summary>Gets the options with every default.</summary>
    public static InspectionOptions Default { get; } = new();

    /// <summary>
    /// Gets the categories to inspect. The default is <see cref="DefaultCategories"/>. The list must not be empty, must have members of
    /// <see cref="InspectionCategory"/> only, and may repeat a category; the order does not matter.
    /// </summary>
    public IReadOnlyList<InspectionCategory> Categories { get; init; } = DefaultCategories;

    /// <summary>
    /// Gets the effective text size below which text is reported as tiny (<see cref="InspectionCategory.TinyOrTransparentText"/>). Text of exactly
    /// this size is not reported. The default is <see cref="DefaultMinimumTextSize"/>, 4 points. The value must not be negative; zero reports no
    /// text as tiny.
    /// </summary>
    public Length MinimumTextSize { get; init; } = DefaultMinimumTextSize;

    /// <summary>
    /// Gets the text opacity below which text is reported as transparent (<see cref="InspectionCategory.TinyOrTransparentText"/>). Text of exactly
    /// this opacity is not reported. The default is <see cref="DefaultMinimumTextOpacity"/>, 10 percent. The value must be from 0 to 100
    /// percent; zero reports no text as transparent.
    /// </summary>
    public Ratio MinimumTextOpacity { get; init; } = DefaultMinimumTextOpacity;

    /// <summary>
    /// Gets the disclosure whose absence <see cref="InspectionCategory.AiContentWithoutDisclosure"/> reports. The default is <see cref="AiDisclosurePolicy.VisibleTextOrManifest"/>;
    /// the category itself is inspected only when <see cref="Categories"/> has it.
    /// </summary>
    public AiDisclosurePolicy AiDisclosure { get; init; } = AiDisclosurePolicy.VisibleTextOrManifest;

    /// <summary>Tells whether two options are equal: the same set of categories (in any order), the same thresholds and the same disclosure.</summary>
    /// <param name="other">The other options, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(InspectionOptions? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (MinimumTextSize == other.MinimumTextSize
                    && MinimumTextOpacity == other.MinimumTextOpacity
                    && AiDisclosure == other.AiDisclosure
                    && Normalize(Categories).AsSpan().SequenceEqual(Normalize(other.Categories))));
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(MinimumTextSize);
        hash.Add(MinimumTextOpacity);
        foreach (InspectionCategory category in Normalize(Categories))
        {
            hash.Add(category);
        }

        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="Categories"/> is <see langword="null"/>, empty or has a value that is no member of <see cref="InspectionCategory"/>;
    /// <see cref="MinimumTextSize"/> is negative; or <see cref="MinimumTextOpacity"/> is outside 0 to 100 percent.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(Categories, nameof(Categories));
        if (Categories.Count == 0)
        {
            ThrowInvalid(nameof(Categories), "The list must select at least one category.");
        }

        foreach (InspectionCategory category in Categories)
        {
            if (!Enum.IsDefined(category))
            {
                ThrowInvalid(nameof(Categories), FormattableString.Invariant($"The value {(int)category} is not a member of InspectionCategory."));
            }
        }

        if (MinimumTextSize < Length.Zero)
        {
            ThrowInvalid(nameof(MinimumTextSize), "The value must not be negative.");
        }

        if (MinimumTextOpacity < Ratio.Zero || MinimumTextOpacity > Ratio.One)
        {
            ThrowInvalid(nameof(MinimumTextOpacity), "The value must be from 0 to 100 percent.");
        }

        if (!Enum.IsDefined(AiDisclosure))
        {
            ThrowInvalid(nameof(AiDisclosure), "The disclosure policy is not defined.");
        }
    }

    private static InspectionCategory[] Normalize(IReadOnlyList<InspectionCategory>? categories)
    {
        if (categories is null)
        {
            return [];
        }

        var set = new HashSet<InspectionCategory>(categories);
        InspectionCategory[] sorted = [.. set];
        Array.Sort(sorted);
        return sorted;
    }
}
