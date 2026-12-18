// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Localization;

/// <summary>The XLIFF 2.1 entry points of a presentation (spec 40 section 3, EN-08).</summary>
public static class XliffExtensions
{
    /// <summary>
    /// Writes the text of a deck as an XLIFF 2.1 document (FR-ENH-140): one unit per paragraph (or per shape, see
    /// <see cref="XliffOptions.Granularity"/>) under an ID that stays the same while the deck does not change (FR-ENH-145), inline codes
    /// for runs with distinct formatting, hyperlinks, fields and line breaks, and the notes, comments, alternative texts and chart texts
    /// as optional groups.
    /// </summary>
    /// <param name="presentation">The presentation to export.</param>
    /// <param name="xliff">The stream that receives the document, UTF-8 without a byte order mark. It is not closed.</param>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="xliff"/> cannot be written, or <see cref="XliffOptions.SourceLanguage"/> or <see cref="XliffOptions.TargetLanguage"/>
    /// is not a well-formed BCP 47 tag.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The deck has more units than <see cref="EnhancementLimits.MaxXliffUnits"/>, or inline codes nest deeper than
    /// <see cref="EnhancementLimits.MaxXliffInlineNestingDepth"/> (PS0511). Nothing is written then.
    /// </exception>
    /// <remarks>
    /// <c>srcLang</c> is the source language of the options, or the language tag that most exported characters declare, or the language
    /// of the core properties, or <c>en</c>. The output is deterministic: two exports of the same deck are byte-identical. The document
    /// has no <c>target</c>; <see cref="XliffOptions.TargetLanguage"/> only sets <c>trgLang</c>. A deck without text gives a <c>file</c>
    /// without units, which the XLIFF schema does not allow. The notes of the slides are exported once the model links a slide to its
    /// notes page.
    /// </remarks>
    public static void ExportXliff(this Presentation presentation, Stream xliff, XliffOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(xliff);
        ArgumentNullException.ThrowIfNull(options);
        XliffWriter.Write(presentation, xliff, options);
    }
}
