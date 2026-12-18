// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// What the reader of text bodies (<see cref="TextBodyReader"/>) holds for one load: the text limits of spec 11 section 8.2 it enforces, and the running
/// total of the text of the presentation (FR-TXT-340), plus the guarantees that make the text of a document data and nothing else (FR-TXT-343, FR-TXT-344).
/// </summary>
/// <remarks>
/// <para>
/// <b>Limits.</b> <see cref="MaxParagraphsPerBody"/>, <see cref="MaxItemsPerParagraph"/>, <see cref="MaxRunLength"/> and <see cref="MaxTotalLength"/> start at
/// the defaults of <see cref="TextLimits"/>. A failed check reports PS1111 with the limit and the place in the part and throws
/// <see cref="ResourceLimitExceededException"/>, so that no body is returned and no partial model is left behind (FR-TXT-340). The total is counted per load:
/// <see cref="For"/> gives every reader of the same <see cref="PptxReadContext"/> the same instance, whichever part it reads, and <see cref="Use"/> replaces it,
/// which tests and hosts with their own bounds do before the first body is read. The limit of the characters of one body (<c>MaxTextLength</c> of
/// <see cref="PowerSharp.Primitives.Limits.ResourceLimits"/>) is the reader's own check, which comes with the limits of the operation.
/// </para>
/// <para>
/// <b>Text is data (FR-TXT-343, AI8).</b> The reader keeps text, field types and hyperlink targets as the strings that the document holds. It never
/// evaluates a field (a field keeps its cached text and its type token, known or not), never opens, fetches or checks the target of a hyperlink (an
/// external target is a string in a relationship, a slide target is looked up in the presentation that is being loaded), and never starts anything for an
/// action token such as <c>ppaction://program</c>. The reader of a text part is given the XML of the part and the host that looks up relationships by
/// identifier, and nothing that reaches a file, the network or a process. Resolving a link is the business of the caller that opens it, through the
/// sandboxed resolver of chapter 05.
/// </para>
/// <para>
/// <b>Characters (FR-TXT-344).</b> A numeric character reference to a character that XML 1.0 forbids (<c>&amp;#1;</c>) is handled by the XML reader policy of
/// chapter 06: a tolerant load (<c>SafeXmlReaderOptions.RecoverInvalidCharacters</c>, the default) reads the part again with the character replaced by U+FFFD and
/// reports PS0692 with the count, and a part that cannot be read again fails. What still arrives at the text reader (a reader stack without that recovery hands
/// the references on as they are) becomes U+FFFD with PS1103 in <see cref="TextBodyReader"/>, which never lets a character that the text model refuses into a run.
/// </para>
/// </remarks>
internal sealed class TextReaderSettings
{
    private static readonly ConditionalWeakTable<PptxReadContext, TextReaderSettings> s_byContext = new();

    private long _totalLength;

    /// <summary>Gets the most paragraphs of one body; the default is <see cref="TextLimits.MaxParagraphsPerBody"/>.</summary>
    internal int MaxParagraphsPerBody { get; init; } = TextLimits.MaxParagraphsPerBody;

    /// <summary>Gets the most inline items of one paragraph; the default is <see cref="TextLimits.MaxItemsPerParagraph"/>.</summary>
    internal int MaxItemsPerParagraph { get; init; } = TextLimits.MaxItemsPerParagraph;

    /// <summary>Gets the longest text of one <c>a:t</c>, in UTF-16 units; the default is <see cref="TextLimits.MaxRunLength"/>.</summary>
    internal int MaxRunLength { get; init; } = TextLimits.MaxRunLength;

    /// <summary>Gets the most UTF-16 units of text that the readers of one load may read; the default is <see cref="TextLimits.MaxTotalLength"/>.</summary>
    internal long MaxTotalLength { get; init; } = TextLimits.MaxTotalLength;

    /// <summary>Gets the units of text read so far by the load that holds this instance.</summary>
    internal long TotalLength => Interlocked.Read(ref _totalLength);

    /// <summary>Gets the settings of a load: the instance that <see cref="Use"/> set, or one with the defaults, created on first use.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <returns>The settings, the same instance for every call with the same context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal static TextReaderSettings For(PptxReadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return s_byContext.GetValue(context, static _ => new TextReaderSettings());
    }

    /// <summary>Replaces the settings of a load, and with them the running total, which starts at zero. Call it before the first body of the load is read.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="settings">The settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not greater than zero.</exception>
    internal static void Use(PptxReadContext context, TextReaderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.MaxParagraphsPerBody, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.MaxItemsPerParagraph, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.MaxRunLength, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(settings.MaxTotalLength, 0);
        s_byContext.AddOrUpdate(context, settings);
    }

    /// <summary>Requires that a body holds the given number of paragraphs (<c>Text.MaxParagraphsPerBody</c>), before the paragraph that makes it that many is read.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element that is about to be read.</param>
    /// <param name="paragraphs">The number of paragraphs the body would hold.</param>
    /// <exception cref="ResourceLimitExceededException">The count is above the limit; PS1111 was reported.</exception>
    internal void RequireParagraphs(PptxReadContext context, PptxPartReader reader, int paragraphs)
    {
        if (paragraphs > MaxParagraphsPerBody)
        {
            TextLimits.Require(context.Scope.Diagnostics, TextLimits.ParagraphsPerBodyId, MaxParagraphsPerBody, paragraphs, reader.CurrentLocation());
        }
    }

    /// <summary>Requires that a paragraph holds the given number of inline items (<c>Text.MaxItemsPerParagraph</c>).</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on the element that was read or is being read.</param>
    /// <param name="items">The number of items the paragraph holds or would hold.</param>
    /// <exception cref="ResourceLimitExceededException">The count is above the limit; PS1111 was reported.</exception>
    internal void RequireItems(PptxReadContext context, PptxPartReader reader, int items)
    {
        if (items > MaxItemsPerParagraph)
        {
            TextLimits.Require(context.Scope.Diagnostics, TextLimits.ItemsPerParagraphId, MaxItemsPerParagraph, items, reader.CurrentLocation());
        }
    }

    /// <summary>
    /// Counts text that an <c>a:t</c> has read so far against <c>Text.MaxRunLength</c> (the units of that one element) and against
    /// <c>Text.MaxTotalLength</c> (the units of the load), before the text is kept.
    /// </summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, inside the element.</param>
    /// <param name="elementLength">The units of the element, including the ones that are added.</param>
    /// <param name="added">The units that are added now to the total of the load.</param>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded; PS1111 was reported.</exception>
    internal void CountText(PptxReadContext context, PptxPartReader reader, long elementLength, int added)
    {
        if (elementLength > MaxRunLength)
        {
            TextLimits.Require(context.Scope.Diagnostics, TextLimits.RunLengthId, MaxRunLength, elementLength, reader.CurrentLocation());
        }

        long total = Interlocked.Add(ref _totalLength, added);
        if (total > MaxTotalLength)
        {
            TextLimits.Require(context.Scope.Diagnostics, TextLimits.TotalLengthId, MaxTotalLength, total, reader.CurrentLocation());
        }
    }
}
