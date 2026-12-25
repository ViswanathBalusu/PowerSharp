// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Ai;

/// <summary>What the options of several features have in common.</summary>
internal static class FeatureSettings
{
    /// <summary>The setting of a prompt when the caller names no language.</summary>
    internal const string DeckLanguage = "the language of the text in the content";

    /// <summary>Checks a language.</summary>
    /// <param name="language">The language, or <see langword="null"/>.</param>
    /// <param name="fail">Throws for the option.</param>
    internal static void RequireLanguage(string? language, Action<string> fail)
    {
        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            fail("The language is not a well-formed BCP 47 tag, such as de-DE.");
        }
    }

    /// <summary>Reads the refs of slides that a model gives as its sources. Those that name no slide the model was given are left out (FR-AIS-190).</summary>
    /// <param name="refs">The texts of the refs. A ref of an element counts as its slide.</param>
    /// <param name="slides">The slides that the model was given.</param>
    /// <returns>The slides, each once.</returns>
    internal static IReadOnlyList<ElementRef> ReadSlides(IEnumerable<string?> refs, IReadOnlySet<ElementRef> slides)
    {
        return [.. refs.Select(static text => ElementRef.TryParse(text?.Trim(), out ElementRef? reference) ? new ElementRef(reference.Scope) : null).OfType<ElementRef>().Where(slides.Contains).Distinct()];
    }

    /// <summary>Leaves out the control characters that a text of a presentation cannot hold; a model can write them as escapes.</summary>
    internal static string WithoutControls(string text)
    {
        return string.Concat(text.EnumerateRunes().Where(static rune => (!Rune.IsControl(rune) || rune.Value is '\t' or '\n' or '\r') && rune.Value is not (0xFFFE or 0xFFFF)));
    }

    /// <summary>Writes a number for a prompt.</summary>
    internal static string Number(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }
}
