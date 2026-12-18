// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;

namespace PowerSharp.Localization;

/// <summary>How XLIFF export divides the text of a shape into translation units (spec 40 FR-ENH-140).</summary>
public enum XliffGranularity
{
    /// <summary>One unit per paragraph that has text. The default.</summary>
    Paragraph = 0,

    /// <summary>One unit per shape (or table cell) that has text; its paragraphs are joined in the unit.</summary>
    Shape = 1,
}

/// <summary>
/// The options of XLIFF export (spec 40 section 3, FR-ENH-140): the languages, the unit granularity and the kinds of content that
/// form the optional groups.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. Every value is validated when it is set, so an instance
/// that exists is valid.
/// </remarks>
public sealed record XliffOptions
{
    /// <summary>Gets the options with every default.</summary>
    public static XliffOptions Default { get; } = new();

    /// <summary>
    /// Gets the source language tag (BCP 47) that the file declares, or <see langword="null"/> to derive it from the deck's dominant
    /// language tag. The segmentation does not read it; the writer does.
    /// </summary>
    /// <exception cref="ArgumentException">The value set is empty or white space.</exception>
    public string? SourceLanguage
    {
        get;
        init
        {
            ThrowIfBlank(value, nameof(SourceLanguage));
            field = value;
        }
    }

    /// <summary>Gets the target language tag (BCP 47) that the file declares, or <see langword="null"/> for a file without targets.</summary>
    /// <exception cref="ArgumentException">The value set is empty or white space.</exception>
    public string? TargetLanguage
    {
        get;
        init
        {
            ThrowIfBlank(value, nameof(TargetLanguage));
            field = value;
        }
    }

    /// <summary>Gets how the text of a shape is divided into units. The default is <see cref="XliffGranularity.Paragraph"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a defined <see cref="XliffGranularity"/>.</exception>
    public XliffGranularity Granularity
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Granularity), value, "The value must be a defined XliffGranularity.");
            }

            field = value;
        }
    } = XliffGranularity.Paragraph;

    /// <summary>Gets whether the text of the notes pages forms a group. The default is <see langword="true"/>.</summary>
    public bool IncludeNotes { get; init; } = true;

    /// <summary>Gets whether the comments and their replies form a group. The default is <see langword="true"/>.</summary>
    public bool IncludeComments { get; init; } = true;

    /// <summary>Gets whether the alternative text and its title form a group. The default is <see langword="true"/>.</summary>
    public bool IncludeAltText { get; init; } = true;

    /// <summary>Gets whether the text of charts (titles, axis titles, series names and categories) forms a group. The default is <see langword="true"/>.</summary>
    public bool IncludeChartText { get; init; } = true;

    /// <summary>
    /// Gets the limits of the export, of which the segmentation reads <see cref="EnhancementLimits.MaxXliffUnits"/> (FR-ENH-407). The
    /// default is <see cref="EnhancementLimits.Default"/>.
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
    } = EnhancementLimits.Default;

    private static void ThrowIfBlank(string? value, string name)
    {
        if (value is not null && string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A language tag is not empty or white space; use null for none.", name);
        }
    }
}
