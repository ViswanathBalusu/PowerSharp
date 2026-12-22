// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The texts that the placeholders of the default master and layouts show until they are filled, for <see cref="CreateOptions.PromptTexts"/> (spec 07 FR-DOM-323). A text that is
/// <see langword="null"/> keeps the English one.
/// </summary>
public sealed record PlaceholderPromptTexts
{
    /// <summary>Gets the prompt of the title of every layout, or <see langword="null"/>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the prompt of the subtitle of the title slide layout, or <see langword="null"/>.</summary>
    public string? Subtitle { get; init; }

    /// <summary>Gets the prompt of the text placeholders of the layouts, or <see langword="null"/>.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the prompt of the placeholders of the layouts that take text, a table, a chart or a picture, or <see langword="null"/>.</summary>
    public string? Content { get; init; }

    /// <summary>Gets the prompt of the picture placeholder of a layout, or <see langword="null"/>.</summary>
    public string? Picture { get; init; }

    /// <summary>Gets the sample text of the title of the master, or <see langword="null"/>.</summary>
    public string? MasterTitle { get; init; }

    /// <summary>Gets the sample texts of the levels of the body of the master, from the first level on; levels beyond the end of the list keep their English text. The master has five.</summary>
    public IReadOnlyList<string> MasterTextLevels { get; init; } = [];
}
