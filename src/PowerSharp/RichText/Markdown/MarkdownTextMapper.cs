// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText.Markdown;

namespace PowerSharp.RichText
{
    /// <summary>Setting the text of a body from Markdown (spec 11 section 6.6.5, FR-TXT-251).</summary>
    public sealed partial class TextBody
    {
        /// <summary>
        /// Replaces the text of the body by Markdown: paragraphs, hard line breaks, nested bullet and ordered lists, bold, italic, strikethrough,
        /// code spans and links. Paragraph <em>n</em> takes the formatting of the old paragraph at its place, or of the last one, as
        /// <see cref="SetText"/> does; Markdown then decides the level and bullet of the paragraph and the bold, italic, strikethrough,
        /// code font and hyperlink of the text. A list item keeps a character or picture bullet of the list styles, and gets <c>•</c> when
        /// they give none. Everything else stays in the text as written, with PS1112. The call records one change.
        /// </summary>
        /// <param name="markdown">The Markdown.</param>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="MarkdownTextOptions.Default"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">The options are invalid, or the text holds a character that XML 1.0 does not allow; nothing changes.</exception>
        /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The text exceeds a limit of spec 11 section 8.2; PS1111 is reported and nothing changes.</exception>
        public void SetMarkdown(string markdown, MarkdownTextOptions? options = null)
        {
            // Checks the characters of the input; the parts are not used.
            _ = TextEditing.SplitParagraphs(markdown, nameof(markdown));
            options ??= MarkdownTextOptions.Default;
            options.Validate();
            MarkdownTextMapper.Apply(this, MarkdownSubsetParser.Parse(markdown), options);
        }
    }
}

namespace PowerSharp.RichText.Markdown
{
    /// <summary>Maps a parsed Markdown subset onto the paragraphs of a body (spec 11 section 6.6.5).</summary>
    internal static class MarkdownTextMapper
    {
        private const int MaxLevel = 8;
        private const string BulletCharacter = "\u2022";

        /// <summary>Replaces the paragraphs of a body.</summary>
        /// <param name="body">The body.</param>
        /// <param name="markdown">The parsed text.</param>
        /// <param name="options">Valid options.</param>
        internal static void Apply(TextBody body, MarkdownSubset markdown, MarkdownTextOptions options)
        {
            Apply(body, 0, body.Paragraphs.Count, null, markdown, options);
        }

        /// <summary>Replaces some paragraphs of a body, or inserts paragraphs when <paramref name="count"/> is 0, with the default options.</summary>
        internal static void Apply(TextBody body, int first, int count, Paragraph template, string markdown)
        {
            Apply(body, first, count, template, MarkdownSubsetParser.Parse(markdown), MarkdownTextOptions.Default);
        }

        private static void Apply(TextBody body, int first, int count, Paragraph? template, MarkdownSubset markdown, MarkdownTextOptions options)
        {
            IReadOnlyList<MarkdownBlock> blocks = markdown.Blocks.Count > 0 ? markdown.Blocks : [new MarkdownBlock(MarkdownBlockKind.Paragraph, 0)];
            string[] texts = [.. blocks.Select(static block => string.Concat(block.Inlines.Select(static inline => inline.Kind == MarkdownInlineKind.HardBreak ? "\v" : inline.Text)))];
            int replaced = 0;
            for (int i = first; i < first + count; i++)
            {
                replaced += AgentText.GetLength(body.Paragraphs[i]) + (i > first ? 1 : 0);
            }

            TextEditing.RequireRoom(body, texts, count, replaced);
            foreach (MarkdownBlock block in blocks)
            {
                TextLimits.RequireItemRoom(body.Paragraphs[0], block.Inlines.Count - body.Paragraphs[0].Items.Count);
            }

            var warnings = new List<MarkdownWarning>(markdown.Warnings);
            var state = TextEditReadState.Of(body);

            // The paragraphs are built detached, so that a refused text changes nothing.
            var paragraphs = new Paragraph[blocks.Count];
            for (int i = 0; i < blocks.Count; i++)
            {
                paragraphs[i] = Create(template ?? body.Paragraphs[first + Math.Min(i, count - 1)], blocks[i], options, state, warnings);
            }

            using var batch = ChangeBatch.Begin(body);
            body.DetachRange(first, count);
            body.AttachRange(first, paragraphs);
            for (int i = 0; i < blocks.Count; i++)
            {
                SetBullet(paragraphs[i], blocks[i]);
            }

            for (int i = 0; i < warnings.Count; i++)
            {
                body.Presentation?.EditDiagnostics?.Report(DiagnosticDescriptors.MarkdownConstructNotSupportedBySetMarkdown);
            }
        }

        private static Paragraph Create(Paragraph template, MarkdownBlock block, MarkdownTextOptions options, TextEditReadState state, List<MarkdownWarning> warnings)
        {
            RunProperties source = template.FindRun(withText: true)?.Properties ?? template.EndProperties;

            // What Markdown expresses comes from the Markdown, not from the run that happens to be the template.
            RunProperties format = TextEditing.FormatOf(source);
            format.ClickHyperlink = null;
            format.HoverHyperlink = null;
            format.Bold = format.Bold == false ? false : null;
            format.Italic = format.Italic == false ? false : null;
            format.Strike = format.Strike == TextStrike.None ? TextStrike.None : null;
            format.Latin = IsCodeFont(format.Latin, options) ? null : format.Latin;
            format.ComplexScript = IsCodeFont(format.ComplexScript, options) ? null : format.ComplexScript;

            Paragraph paragraph = template.CreateEmptyWithSameFormatting();
            state.CopyFormatting(template, paragraph);
            int level = Math.Min(block.Depth, MaxLevel);
            paragraph.Properties.Level = level == 0 ? null : level;

            var items = new List<InlineItem>(block.Inlines.Count);
            foreach (MarkdownInline inline in block.Inlines)
            {
                if (inline.Kind == MarkdownInlineKind.HardBreak)
                {
                    var lineBreak = new LineBreak(format);
                    state.Copy(source, lineBreak.Properties);
                    items.Add(lineBreak);
                    continue;
                }

                if (inline.Text.Length == 0)
                {
                    continue;
                }

                var run = new Run(Sanitize(inline.Text), format);
                state.Copy(source, run.Properties);
                RunProperties properties = run.Properties;
                if ((inline.Styles & MarkdownStyles.Strong) != 0)
                {
                    properties.Bold = true;
                }

                if ((inline.Styles & MarkdownStyles.Emphasis) != 0)
                {
                    properties.Italic = true;
                }

                if ((inline.Styles & MarkdownStyles.Strikethrough) != 0)
                {
                    properties.Strike = TextStrike.Single;
                }

                if ((inline.Styles & MarkdownStyles.Code) != 0)
                {
                    properties.Latin = new TextFont(options.CodeFont);
                    properties.ComplexScript = new TextFont(options.CodeFont);
                }

                if (inline.Link is { } link)
                {
                    properties.ClickHyperlink = ToHyperlink(link);
                    if (properties.ClickHyperlink is null)
                    {
                        warnings.Add(default);
                    }
                }

                items.Add(run);
            }

            paragraph.AttachRange(0, items);
            return paragraph;
        }

        // A link without a target, or with a scheme that hyperlinks refuse (FR-DOM-228), leaves its text without link.
        private static Hyperlink? ToHyperlink(MarkdownLink link)
        {
            if (link.Destination.Length == 0 || HyperlinkUrl.HasUnsafeScheme(link.Destination))
            {
                return null;
            }

            return Hyperlink.ToUrl(link.Destination) with { Tooltip = string.IsNullOrEmpty(link.Title) ? null : link.Title };
        }

        private static bool IsCodeFont(TextFont? font, MarkdownTextOptions options)
        {
            return font is not null && string.Equals(font.Typeface, options.CodeFont, StringComparison.Ordinal);
        }

        // Character references can name characters that a run does not hold.
        private static string Sanitize(string text)
        {
            return HyperlinkMapper.XmlSafe(text).ReplaceLineEndings(" ").Replace('\v', ' ');
        }

        // After the paragraph is in the body, because the list styles of the body and its shape decide what is inherited.
        private static void SetBullet(Paragraph paragraph, MarkdownBlock block)
        {
            ParagraphProperties properties = paragraph.Properties;
            switch (block.Kind)
            {
                case MarkdownBlockKind.OrderedItem:
                    properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, Math.Clamp(block.FirstNumber, TextValueChecks.MinStartAt, TextValueChecks.MaxStartAt));
                    break;
                case MarkdownBlockKind.ItemParagraph:
                    properties.Bullet = new Bullet.None();
                    break;
                case MarkdownBlockKind.BulletItem when properties.Bullet is not (Bullet.Character or Bullet.Picture):
                    properties.Bullet = null;
                    if (paragraph.GetEffective().Bullet.Kind is not (BulletKind.Character or BulletKind.Picture))
                    {
                        properties.Bullet = new Bullet.Character(BulletCharacter);
                    }

                    break;
                case MarkdownBlockKind.Paragraph when properties.Bullet is Bullet.Character or Bullet.AutoNumber or Bullet.Picture:
                    properties.Bullet = null;
                    break;
                default:
                    break;
            }
        }
    }
}
