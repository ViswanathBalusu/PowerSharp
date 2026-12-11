// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Graphics;

/// <summary>
/// Describes the page a <see cref="DisplayList"/> draws: its kind, zero-based index, label, language and the element it was
/// built from (IR-DLS-005).
/// </summary>
/// <remarks>
/// <para>
/// The value is immutable and compares by value; strings compare ordinally. The default value is the first slide with an
/// empty label, no language and no source element; it equals <c>new PageInfo(PageKind.Slide, 0, "")</c>.
/// </para>
/// <para>
/// <see cref="SourceElementRef"/> is the canonical element ref of spec 38 section 4 as text (for example <c>slide:257</c>),
/// which vision marks, hit testing and render diffs use to name what they show (spec 38 section 8). The graphics layer stores
/// it as given and does not parse it; the element-ref grammar belongs to the presentation model.
/// </para>
/// </remarks>
public readonly record struct PageInfo
{
    private readonly string? _label;

    /// <summary>Creates the description of a page.</summary>
    /// <param name="kind">The kind of page.</param>
    /// <param name="index">The zero-based index of the page among the pages of its kind, for example the slide position.</param>
    /// <param name="label">The human-readable label of the page, for example <c>Slide 3</c>; empty when there is none.</param>
    /// <param name="language">The BCP 47 language tag of the page content, or <see langword="null"/> when it is unknown.</param>
    /// <param name="sourceElementRef">The canonical element ref of the element the page was built from, or <see langword="null"/> when there is none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value, or <paramref name="index"/> is negative.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="language"/> is not a well-formed BCP 47 tag, or <paramref name="sourceElementRef"/> is empty.
    /// </exception>
    public PageInfo(PageKind kind, int index, string label, string? language = null, string? sourceElementRef = null)
    {
        if (kind is not (PageKind.Slide or PageKind.NotesPage or PageKind.HandoutPage or PageKind.ShapeThumbnail or PageKind.Other))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The page kind is not defined.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentNullException.ThrowIfNull(label);
        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"'{language}' is not a well-formed BCP 47 language tag; pass null when the language is unknown."),
                nameof(language));
        }

        if (sourceElementRef is not null && sourceElementRef.Length == 0)
        {
            throw new ArgumentException("The source element ref is empty; pass null when the page has no source element.", nameof(sourceElementRef));
        }

        Kind = kind;
        Index = index;
        _label = label;
        Language = language;
        SourceElementRef = sourceElementRef;
    }

    /// <summary>Gets the kind of page.</summary>
    public PageKind Kind { get; }

    /// <summary>Gets the zero-based index of the page among the pages of its kind.</summary>
    public int Index { get; }

    /// <summary>Gets the human-readable label of the page; empty when there is none.</summary>
    public string Label => _label ?? string.Empty;

    /// <summary>Gets the BCP 47 language tag of the page content as given, or <see langword="null"/> when it is unknown.</summary>
    public string? Language { get; }

    /// <summary>Gets the canonical element ref (spec 38 section 4) of the element the page was built from, or <see langword="null"/>.</summary>
    public string? SourceElementRef { get; }

    /// <summary>Tells whether two page descriptions have the same kind, index, label, language and source element ref.</summary>
    /// <param name="other">The description to compare with.</param>
    /// <returns><see langword="true"/> when every field is equal; strings compare ordinally.</returns>
    public bool Equals(PageInfo other)
    {
        return Kind == other.Kind
            && Index == other.Index
            && string.Equals(Label, other.Label, StringComparison.Ordinal)
            && string.Equals(Language, other.Language, StringComparison.Ordinal)
            && string.Equals(SourceElementRef, other.SourceElementRef, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(
            Kind,
            Index,
            StringComparer.Ordinal.GetHashCode(Label),
            Language is null ? 0 : StringComparer.Ordinal.GetHashCode(Language),
            SourceElementRef is null ? 0 : StringComparer.Ordinal.GetHashCode(SourceElementRef));
    }

    /// <summary>Formats the description with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>Slide 2 "Slide 3" lang=en-US ref=slide:258</c>; absent fields are left out.</returns>
    public override string ToString()
    {
        string language = Language is null ? string.Empty : " lang=" + Language;
        string source = SourceElementRef is null ? string.Empty : " ref=" + SourceElementRef;
        return string.Create(CultureInfo.InvariantCulture, $"{Kind} {Index} \"{Label}\"{language}{source}");
    }
}
