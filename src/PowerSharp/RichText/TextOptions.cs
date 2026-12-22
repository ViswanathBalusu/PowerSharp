// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;

namespace PowerSharp.RichText;

/// <summary>Which fields get their current value as cached text when a presentation is saved (FR-TXT-168).</summary>
public enum FieldCacheUpdate
{
    /// <summary>None: the cached texts are written as they are.</summary>
    None = 0,

    /// <summary>The slide numbers, which depend on the presentation alone.</summary>
    SlideNumbers = 1,

    /// <summary>The fields of every known type: slide numbers, dates and times, headers and footers. The dates and times come from <see cref="SaveOptions.TimeProvider"/>.</summary>
    All = 2,
}

/// <summary>How the text of a presentation is interpreted when the presentation itself does not say it (spec 11 section 3.4). Set it on <see cref="CreateOptions.Text"/> or <see cref="LoadOptions.Text"/>.</summary>
public sealed record TextOptions : OptionsBase
{
    /// <summary>Gets the options with the default values.</summary>
    public static TextOptions Default { get; } = new();

    /// <summary>
    /// Gets the BCP 47 tag of the language of text for which no level declares one; <c>en-US</c> by default. Only effective values use it; it is not written to the presentation.
    /// </summary>
    public string DefaultLanguage { get; init; } = TextDefaults.Language;

    /// <summary>
    /// Gets which fields get their current value as cached text when the presentation is saved; <see cref="FieldCacheUpdate.SlideNumbers"/> by default. The text of the fields in the model does not change.
    /// </summary>
    public FieldCacheUpdate FieldCache { get; init; } = FieldCacheUpdate.SlideNumbers;

    /// <summary>Checks the options.</summary>
    /// <exception cref="System.ArgumentException"><see cref="DefaultLanguage"/> is not a well-formed BCP 47 language tag, or <see cref="FieldCache"/> is not a member of its type.</exception>
    public override void Validate()
    {
        if (!LanguageTag.IsWellFormed(DefaultLanguage))
        {
            ThrowInvalid(nameof(DefaultLanguage), "The default language must be a well-formed BCP 47 language tag such as \"en-US\".");
        }

        if (!System.Enum.IsDefined(FieldCache))
        {
            ThrowInvalid(nameof(FieldCache), "The field cache update must be a member of FieldCacheUpdate.");
        }
    }
}
