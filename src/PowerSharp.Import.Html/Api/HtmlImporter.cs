// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.RichText;

namespace PowerSharp.Import.Html;

/// <summary>Imports HTML as formatted text or as slides (spec 31 section 3.6).</summary>
/// <remarks>
/// <para>
/// The document is untrusted. It is read by the rules of WHATWG HTML in the subset of spec 31 section 6.12 and limited by <see cref="HtmlImportLimits"/>. No script runs and no address is opened;
/// images come only from <c>data:</c> URLs and from <see cref="HtmlImportOptions.Resources"/>. A text that a clipboard gives, with the header of the HTML format or the comments around the fragment, is
/// imported as its fragment.
/// </para>
/// <para>
/// An import is atomic: when it throws, the presentation is as before. The same document, options and target give the same result. What cannot be shown is reported as PS31xx diagnostics and
/// counted in the report.
/// </para>
/// </remarks>
public static class HtmlImporter
{
    // The overloads with optional options are those of spec 31 section 3.6. Their second parameters differ in type, so no call is ambiguous.
#pragma warning disable RS0026

    /// <summary>Imports a document into a text body.</summary>
    /// <param name="target">The text body, in a presentation.</param>
    /// <param name="html">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The new paragraphs and the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="html"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the options cannot be used.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="HtmlImportOptions.InsertAtParagraph"/> is no position in the text body.</exception>
    /// <exception cref="InvalidOperationException">The text body is in no presentation.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The document has more characters or paragraphs than the limits allow.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static HtmlImportResult ImportParagraphs(TextBody target, string html, HtmlImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        return HtmlImportRun.IntoText(target, options, _ => html, cancellationToken);
    }

    /// <summary>Imports a document into a text body.</summary>
    /// <param name="target">The text body, in a presentation.</param>
    /// <param name="html">What reads the document; it is read to its end and not disposed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The new paragraphs and the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="html"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the options cannot be used.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="HtmlImportOptions.InsertAtParagraph"/> is no position in the text body.</exception>
    /// <exception cref="InvalidOperationException">The text body is in no presentation.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The document has more characters or paragraphs than the limits allow.</exception>
    /// <exception cref="IOException">The reader failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static HtmlImportResult ImportParagraphs(TextBody target, TextReader html, HtmlImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        return HtmlImportRun.IntoText(target, options, run => Read(html, run), cancellationToken);
    }

    /// <summary>Imports a document into a text body. Its encoding is that of its byte order mark, else the one that it declares, else <see cref="HtmlImportOptions.FallbackEncoding"/>.</summary>
    /// <param name="target">The text body, in a presentation.</param>
    /// <param name="html">The bytes of the document; the stream is read from its position to its end and not disposed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The new paragraphs and the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="html"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="html"/> cannot be read, or a value of the options cannot be used.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="HtmlImportOptions.InsertAtParagraph"/> is no position in the text body.</exception>
    /// <exception cref="InvalidOperationException">The text body is in no presentation.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The document has more characters or paragraphs than the limits allow.</exception>
    /// <exception cref="IOException">The stream failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static HtmlImportResult ImportParagraphs(TextBody target, Stream html, HtmlImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        RequireReadable(html);
        return HtmlImportRun.IntoText(target, options, run => Read(html, run), cancellationToken);
    }

    /// <summary>Imports a document as slides: headings start slides, and content that is too much for one goes on on the next (spec 31 section 6.10).</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="html">The document.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The slides and the report. A document without content gives no slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="html"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the options cannot be used with the presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="HtmlSlideImportOptions.InsertAt"/> is no position in the presentation.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no layout.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The document has more characters, paragraphs or slides than the limits allow.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static HtmlSlidesImportResult ImportSlides(Presentation target, string html, HtmlSlideImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        return HtmlImportRun.IntoSlides(target, options, _ => html, cancellationToken);
    }

    /// <summary>Imports a document as slides: headings start slides, and content that is too much for one goes on on the next (spec 31 section 6.10).</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="html">What reads the document; it is read to its end and not disposed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The slides and the report. A document without content gives no slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="html"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A value of the options cannot be used with the presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="HtmlSlideImportOptions.InsertAt"/> is no position in the presentation.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no layout.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The document has more characters, paragraphs or slides than the limits allow.</exception>
    /// <exception cref="IOException">The reader failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static HtmlSlidesImportResult ImportSlides(Presentation target, TextReader html, HtmlSlideImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(html);
        return HtmlImportRun.IntoSlides(target, options, run => Read(html, run), cancellationToken);
    }

    /// <summary>Imports a document as slides. Its encoding is that of its byte order mark, else the one that it declares, else <see cref="HtmlImportOptions.FallbackEncoding"/>.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="html">The bytes of the document; the stream is read from its position to its end and not disposed.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the import.</param>
    /// <returns>The slides and the report. A document without content gives no slide.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="html"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="html"/> cannot be read, or a value of the options cannot be used with the presentation.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="HtmlSlideImportOptions.InsertAt"/> is no position in the presentation.</exception>
    /// <exception cref="InvalidOperationException">The presentation has no layout.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The document has more characters, paragraphs or slides than the limits allow.</exception>
    /// <exception cref="IOException">The stream failed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static HtmlSlidesImportResult ImportSlides(Presentation target, Stream html, HtmlSlideImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        RequireReadable(html);
        return HtmlImportRun.IntoSlides(target, options, run => Read(html, run), cancellationToken);
    }

#pragma warning restore RS0026

    private static void RequireReadable(Stream html)
    {
        ArgumentNullException.ThrowIfNull(html);
        if (!html.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(html));
        }
    }

    // Reads one block at a time and stops at the limit, so that an endless source does not fill the memory.
    private static string Read(TextReader html, HtmlImportRun run)
    {
        char[] buffer = ArrayPool<char>.Shared.Rent(16 * 1024);
        try
        {
            var text = new StringBuilder();
            for (int read = html.Read(buffer, 0, buffer.Length); read > 0; read = html.Read(buffer, 0, buffer.Length))
            {
                _ = run.Guard.Check(run.Limits[HtmlLimitKind.MaxInputChars], (long)text.Length + read);
                text.Append(buffer, 0, read);
            }

            return text.ToString();
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private static string Read(Stream html, HtmlImportRun run)
    {
        // No encoding has more than four bytes for a UTF-16 unit, apart from the escape sequences of ISO-2022-JP, which add at most three before and after one.
        long most = 8L * run.Limits.MaxInputChars;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            using var bytes = new MemoryStream();
            for (int read = html.Read(buffer, 0, buffer.Length); read > 0; read = html.Read(buffer, 0, buffer.Length))
            {
                if (bytes.Length + read > most)
                {
                    _ = run.Guard.Check(run.Limits[HtmlLimitKind.MaxInputChars], Math.Max((bytes.Length + read) / 8, run.Limits.MaxInputChars + 1L));
                }

                run.Guard.ThrowIfCancellationRequested();
                bytes.Write(buffer, 0, read);
            }

            return EncodingSniffer.Decode(bytes.GetBuffer().AsSpan(0, (int)bytes.Length), run.Options.FallbackEncoding, run.Limits, run.Guard, run.Diagnostics).Text;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
