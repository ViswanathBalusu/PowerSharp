// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

public static partial class TextLayoutExtensions
{
    extension(TextBody body)
    {
        /// <summary>
        /// Explains the layout of the body (FR-LYT-314): the fonts in place of the requested ones, the lines and why they end, what does not fit, what the autofit tried
        /// and what looks like a defect. <see cref="LayoutExplanation.ToJson"/> gives the form of chapter 12 section 6.16.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
        /// <param name="maxTokens">The most tokens of the JSON, by the estimate of <see cref="HeuristicTokenEstimator"/>, or <see langword="null"/> for no limit. Lines are left out first; the summary always stays.</param>
        /// <param name="cancellationToken">Cancels the layout.</param>
        /// <returns>The explanation. Its refs lead to the paragraphs and runs of the presentation.</returns>
        /// <exception cref="ArgumentNullException">The body is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxTokens"/> is not positive.</exception>
        /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the body.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public LayoutExplanation ExplainTextLayout(MeasureOptions? options = null, int? maxTokens = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(body);
            if (maxTokens is { } tokens)
            {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tokens, nameof(maxTokens));
            }

            LayoutExplanation explanation = TextExplanation.Create(PlacedText.Create(body, options, cancellationToken));
            return maxTokens is { } budget ? explanation.Shorten(budget, static json => HeuristicTokenEstimator.Default.Count(json)) : explanation;
        }
    }
}

/// <summary>Gives explanations the refs of the presentation.</summary>
internal static class TextExplanation
{
    internal static LayoutExplanation Create(PlacedText text)
    {
        var refs = new TextRefs(text.Body, text.Input);
        return LayoutExplanation.Create(text.Input, text.Layout, refs.Body?.ToString(), (paragraph, inline) => refs.Get(paragraph, inline)?.ToString() ?? string.Empty);
    }
}

/// <summary>The refs of what a layout input was built from. The input leaves empty runs out, so its indexes are not those of the paragraph.</summary>
/// <param name="body">The body.</param>
/// <param name="input">The input that was built from it.</param>
internal sealed class TextRefs(TextBody body, TextLayoutInput input)
{
    /// <summary>Gets the ref of the text, or <see langword="null"/> when it is not in a presentation.</summary>
    internal ElementRef? Body { get; } = ElementRef.TryOf(body, out ElementRef? reference) ? reference : null;

    /// <summary>Gets the ref of an inline, or that of its paragraph for -1.</summary>
    internal ElementRef? Get(int paragraph, int inline)
    {
        if (Body?.Append(RefStep.Paragraph(paragraph)) is not { } reference || inline < 0)
        {
            return Body?.Append(RefStep.Paragraph(paragraph));
        }

        return FindItem(paragraph, inline) is var item and >= 0 ? reference.Append(RefStep.Run(item)) : reference;
    }

    private int FindItem(int paragraph, int inline)
    {
        int shown = -1;
        LayoutParagraph source = input.Paragraphs[paragraph];
        int offset = 0;
        for (int i = 0; i < body.Paragraphs[paragraph].Items.Count && shown < inline; i++)
        {
            InlineItem item = body.Paragraphs[paragraph].Items[i];
            LayoutInline next = source.Inlines[shown + 1];
            bool isField = next is LayoutInline.Text { IsField: true };
            if (next.SourceOffset == offset && (isField ? item is TextField : item is not TextField && item.AgentLength > 0) && ++shown == inline)
            {
                return i;
            }

            offset += item.AgentLength;
        }

        return -1;
    }
}
