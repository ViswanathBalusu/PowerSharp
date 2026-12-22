// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;

namespace PowerSharp.RichText;

/// <summary>How the text of a presentation is interpreted when the presentation itself does not say it (spec 11 section 3.4). Set it on <see cref="CreateOptions.Text"/> or <see cref="LoadOptions.Text"/>.</summary>
public sealed record TextOptions : OptionsBase
{
    /// <summary>Gets the options with the default values.</summary>
    public static TextOptions Default { get; } = new();

    /// <summary>
    /// Gets the BCP 47 tag of the language of text for which no level declares one; <c>en-US</c> by default. Only effective values use it; it is not written to the presentation.
    /// </summary>
    public string DefaultLanguage { get; init; } = TextDefaults.Language;

    /// <summary>Checks the options.</summary>
    /// <exception cref="System.ArgumentException"><see cref="DefaultLanguage"/> is not a well-formed BCP 47 language tag.</exception>
    public override void Validate()
    {
        if (!LanguageTag.IsWellFormed(DefaultLanguage))
        {
            ThrowInvalid(nameof(DefaultLanguage), "The default language must be a well-formed BCP 47 language tag such as \"en-US\".");
        }
    }
}
