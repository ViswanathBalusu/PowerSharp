// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Conversion;

/// <summary>
/// The text of one slide as <see cref="PresentationText.Extract(Presentation, TextExtractionOptions?)"/> returns it (spec 34
/// section 4.7, FR-LOW-121).
/// </summary>
/// <remarks>
/// <para>
/// All texts use LF as the only line break, have no white space at the end of a line, never contain a trailing LF, and are never
/// <see langword="null"/>: a part that is not extracted (the option is off, the slide has none) is the empty string. They are in
/// Unicode NFC when <see cref="TextExtractionOptions.NormalizeToNfc"/> was set (FR-LOW-129).
/// </para>
/// <para>
/// <b>What is filled today.</b> <see cref="Text"/> follows the document-order rules of spec 34 section 6.5 rules 1, 2 and 5
/// (T34.07.01). <see cref="MasterText"/>, <see cref="LayoutText"/>, <see cref="NotesText"/> and <see cref="CommentsText"/> are filled
/// by T34.07.03 (FR-LOW-124, FR-LOW-125) unless the options switch them off; tables, SmartArt, chart text and alternative text join
/// <see cref="Text"/> with T34.07.04.
/// </para>
/// </remarks>
/// <param name="Index">The zero-based position of the slide in <see cref="Presentation.Slides"/>.</param>
/// <param name="Number">The number of the slide (<see cref="Slide.Number"/>): the first slide number plus <paramref name="Index"/>.</param>
/// <param name="SlideId">The ID of the slide (<see cref="Slide.Id"/>).</param>
/// <param name="Hidden">Whether the slide is hidden (<see cref="Slide.Hidden"/>).</param>
/// <param name="Text">The text of the slide's own shapes in document order (spec 34 section 6.5).</param>
/// <param name="MasterText">The text of the non-placeholder shapes of the master that are drawn on the slide.</param>
/// <param name="LayoutText">The text of the non-placeholder shapes of the layout that are drawn on the slide.</param>
/// <param name="NotesText">The body text of the notes slide.</param>
/// <param name="CommentsText">The comments, one line per comment as <c>Author: text</c>, replies indented by two spaces.</param>
/// <param name="ContentHash">
/// A SHA-256 digest, as 64 lowercase hexadecimal digits, that changes whenever any text of the slide changes. Today it is the digest of
/// the UTF-8 bytes of the five texts joined by U+001F; T34.07.07 redefines it as the digest of the slide's prompt block.
/// </param>
public sealed record SlideText(
    int Index,
    int Number,
    uint SlideId,
    bool Hidden,
    string Text,
    string MasterText,
    string LayoutText,
    string NotesText,
    string CommentsText,
    string ContentHash)
{
    /// <summary>Computes the <see cref="ContentHash"/> of the five texts of a slide.</summary>
    internal static string ComputeContentHash(string text, string masterText, string layoutText, string notesText, string commentsText)
    {
        const string Separator = "\u001F";
        string joined = string.Concat(text, Separator, masterText, Separator, layoutText, Separator, notesText, Separator, commentsText);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(joined)));
    }
}
