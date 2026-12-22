// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Values;

namespace PowerSharp.RichText;

/// <content>Language and proofing tags of a range (spec 11 FR-TXT-211 and FR-TXT-213).</content>
public readonly partial struct TextRange
{
    /// <summary>
    /// Sets the language of the runs, fields, line breaks and covered end-of-paragraph run properties of the range, splitting runs at its
    /// ends as <see cref="ApplyRunFormat"/> does. An empty range changes nothing.
    /// </summary>
    /// <param name="languageTag">A BCP 47 tag (<c>lang</c>).</param>
    /// <param name="alternate">A BCP 47 tag for <c>altLang</c>, or <see langword="null"/> to leave the alternate languages as they are.</param>
    /// <exception cref="ArgumentNullException"><paramref name="languageTag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A tag is not well-formed (RFC 5646); nothing changes.</exception>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    public void SetLanguage(string languageTag, string? alternate = null)
    {
        ArgumentNullException.ThrowIfNull(languageTag);
        RequireTag(languageTag, nameof(languageTag));
        if (alternate is not null)
        {
            RequireTag(alternate, nameof(alternate));
        }

        Format(properties =>
        {
            properties.Language = languageTag;
            properties.AlternateLanguage = alternate ?? properties.AlternateLanguage;
        });
    }

    /// <summary>Sets <c>noProof</c> on the range, in the places that <see cref="SetLanguage"/> names.</summary>
    /// <param name="noProof"><see langword="true"/> to leave the text out of proofing.</param>
    /// <exception cref="InvalidOperationException">The body changed after the range was made, or the range is the default value.</exception>
    public void SetNoProof(bool noProof = true)
    {
        Format(properties => properties.NoProof = noProof);
    }

    private static void RequireTag(string tag, string parameterName)
    {
        if (!LanguageTag.IsWellFormed(tag))
        {
            throw new ArgumentException("The value is not a well-formed BCP 47 language tag (RFC 5646), for example \"en-US\" or \"zh-Hans-CN\".", parameterName);
        }
    }
}
