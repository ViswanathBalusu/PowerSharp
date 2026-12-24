// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Diffing;

/// <summary>
/// The options of a deck diff (spec 40 FR-ENH-010): the compared scopes, the similarity threshold of content matching (FR-ENH-002), how text
/// is compared and whether formatting-only changes are reported.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. Every value is validated when it is set, so an instance that exists
/// is valid: a value outside its range throws <see cref="ArgumentOutOfRangeException"/> from the initializer.
/// </remarks>
public sealed record DiffOptions
{
    /// <summary>The default similarity threshold, 0.8.</summary>
    public const double DefaultSimilarityThreshold = 0.8;

    /// <summary>Gets the options with every default.</summary>
    public static DiffOptions Default { get; } = new();

    /// <summary>Gets the compared scopes. The default is <see cref="DiffScopes.All"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is <see cref="DiffScopes.None"/> or has a bit that is no scope.</exception>
    public DiffScopes Scopes
    {
        get;
        init
        {
            if (value == DiffScopes.None || (value & ~DiffScopes.All) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(Scopes), value, "The value must select at least one scope and only scopes of DiffScopes.");
            }

            field = value;
        }
    } = DiffScopes.All;

    /// <summary>
    /// Gets the least similarity, from 0 to 1, at which two slides or shapes that no ID matched are taken to be the same element. The default
    /// is 0.8 (<see cref="DefaultSimilarityThreshold"/>). A pair at the threshold is accepted.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a number from 0 to 1.</exception>
    public double SimilarityThreshold
    {
        get;
        init
        {
            if (!(value >= 0.0 && value <= 1.0))
            {
                throw new ArgumentOutOfRangeException(nameof(SimilarityThreshold), value, "The value must be a number from 0 to 1.");
            }

            field = value;
        }
    } = DefaultSimilarityThreshold;

    /// <summary>
    /// Gets whether text that differs only in letter case is a change. The default is <see langword="true"/>. When <see langword="false"/>,
    /// text is compared with the ordinal, culture-invariant case folding.
    /// </summary>
    public bool CaseSensitive { get; init; } = true;

    /// <summary>
    /// Gets whether text that differs only in whitespace is a change. The default is <see langword="true"/>. When <see langword="false"/>,
    /// a run of whitespace counts as one space and leading and trailing whitespace of a paragraph is ignored.
    /// </summary>
    public bool WhitespaceSensitive { get; init; } = true;

    /// <summary>
    /// Gets whether formatting-only changes (a changed fill, line, font, size or color over unchanged content) are reported. The default is
    /// <see langword="true"/>. Formatting changes are separate <see cref="DiffChange"/> entries, so turning this off never hides a content change.
    /// </summary>
    public bool IncludeFormatting { get; init; } = true;

    /// <summary>
    /// Gets the limits of the operation, of which <see cref="EnhancementLimits.MaxDiffSlides"/>, <see cref="EnhancementLimits.MaxDiffShapesPerSlidePair"/> and
    /// <see cref="EnhancementLimits.MaxDiffSimilarityCells"/> apply here. Beyond one of them, slides and shapes are matched by ID only and <c>PS4001</c> is reported.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public EnhancementLimits Limits
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Limits));
            field = value;
        }
    } = new();

    /// <summary>Gets where the diff reports its warnings, or <see langword="null"/> for the place where the after deck reports those of its edits.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
