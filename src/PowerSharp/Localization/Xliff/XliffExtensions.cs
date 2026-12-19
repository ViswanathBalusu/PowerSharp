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

    /// <summary>
    /// Writes the translations of an XLIFF 2.x document back into the deck it was exported from (FR-ENH-141). The units are matched by ID,
    /// each target becomes runs with the formatting, links, fields and breaks that its inline codes stand for, the new runs get the target
    /// language, and the paragraphs get right-to-left direction when the language asks for it (<see cref="XliffImportOptions.SetRtlDirection"/>).
    /// </summary>
    /// <param name="presentation">The presentation to change.</param>
    /// <param name="xliff">The stream that holds the document. It is read from its current position and is not closed.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="XliffImportOptions.Default"/>.</param>
    /// <returns>How many units were applied, and every unit that was not, with the reason.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="xliff"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xliff"/> cannot be read.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="presentation"/> was disposed.</exception>
    /// <exception cref="CorruptDocumentException">
    /// The document is not a well-formed XLIFF 2 document, has a document type declaration or an entity (FR-ENH-404), or has targets without a
    /// well-formed <c>trgLang</c> (PSA4008). The deck is unchanged.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The document or the deck has more units than <see cref="EnhancementLimits.MaxXliffUnits"/>, inline codes nest deeper than
    /// <see cref="EnhancementLimits.MaxXliffInlineNestingDepth"/>, or another limit was exceeded (PS0511). The deck is unchanged.
    /// </exception>
    /// <remarks>
    /// <para>
    /// A unit with any problem leaves its text completely unchanged and is listed in <see cref="XliffImportResult.Issues"/>; the other units are
    /// still applied. Problems are a missing target, an ID that the deck does not have, a source that is no longer what the deck holds, and
    /// inline codes that are unknown, repeated, not closed, or deleted or moved against their <c>canDelete</c> and <c>canReorder</c>. Spans and
    /// links may be moved and dropped, as the export allows. A text of the deck that the document leaves out is listed too.
    /// </para>
    /// <para>The whole import is one change set: one undo takes all of it back, and an exception leaves the deck as it was.</para>
    /// </remarks>
    public static XliffImportResult ImportXliff(this Presentation presentation, Stream xliff, XliffImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(xliff);
        return XliffImporter.Import(presentation, xliff, options ?? XliffImportOptions.Default);
    }
}
