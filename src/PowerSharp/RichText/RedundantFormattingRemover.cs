// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.RichText
{
    /// <summary>
    /// Removes declared values that equal what would be inherited without them (spec 11 FR-TXT-147): each declaration is taken away, and it is put
    /// back when the effective values are then not the same.
    /// </summary>
    internal static class RedundantFormattingRemover
    {
        private static readonly Func<RunProperties, Func<bool>?>[] s_run =
        [
            static p => Try(p.Size, v => p.Size = v),
            static p => Try(p.Bold, v => p.Bold = v),
            static p => Try(p.Italic, v => p.Italic = v),
            static p => p.UnderlineRawToken is null ? Try(p.Underline, v => p.Underline = v) : null,
            static p => p.StrikeRawToken is null ? Try(p.Strike, v => p.Strike = v) : null,
            static p => p.CapsRawToken is null ? Try(p.Caps, v => p.Caps = v) : null,
            static p => Try(p.Spacing, v => p.Spacing = v),
            static p => Try(p.KerningMinSize, v => p.KerningMinSize = v),
            static p => Try(p.Baseline, v => p.Baseline = v),
            static p => TryReference(p.Latin, v => p.Latin = v),
            static p => TryReference(p.EastAsian, v => p.EastAsian = v),
            static p => TryReference(p.ComplexScript, v => p.ComplexScript = v),
            static p => TryReference(p.Symbol, v => p.Symbol = v),
            static p => TryReference(p.Highlight, v => p.Highlight = v),
            static p => TryReference(p.Fill, v => p.Fill = v),
            static p => TryReference(p.Outline, v => p.Outline = v),
            static p => TryReference(p.Effects, v => p.Effects = v),
            static p => TryReference(p.UnderlineLine, v => p.UnderlineLine = v),
            static p => TryReference(p.UnderlineFill, v => p.UnderlineFill = v),
            static p => Try(p.RightToLeft, v => p.RightToLeft = v),
            static p => Try(p.Kumimoji, v => p.Kumimoji = v),
            static p => Try(p.NormalizeHeight, v => p.NormalizeHeight = v),
            static p => Try(p.NoProof, v => p.NoProof = v),
        ];

        private static readonly Func<ParagraphProperties, Func<bool>?>[] s_paragraph =
        [
            static p => Try(p.Alignment, v => p.Alignment = v),
            static p => Try(p.MarginLeft, v => p.MarginLeft = v),
            static p => Try(p.MarginRight, v => p.MarginRight = v),
            static p => Try(p.Indent, v => p.Indent = v),
            static p => Try(p.LineSpacing, v => p.LineSpacing = v),
            static p => Try(p.SpaceBefore, v => p.SpaceBefore = v),
            static p => Try(p.SpaceAfter, v => p.SpaceAfter = v),
            static p => Try(p.DefaultTabSize, v => p.DefaultTabSize = v),
            static p => Try(p.RightToLeft, v => p.RightToLeft = v),
            static p => Try(p.EastAsianLineBreak, v => p.EastAsianLineBreak = v),
            static p => Try(p.LatinLineBreak, v => p.LatinLineBreak = v),
            static p => Try(p.HangingPunctuation, v => p.HangingPunctuation = v),
            static p => Try(p.FontAlignment, v => p.FontAlignment = v),
            static p => TryReference(p.Bullet, v => p.Bullet = v),
            static p => TryReference(p.BulletColor, v => p.BulletColor = v),
            static p => TryReference(p.BulletSize, v => p.BulletSize = v),
            static p => TryReference(p.BulletFont, v => p.BulletFont = v),
        ];

        internal static int Remove(IEnumerable<Paragraph> paragraphs)
        {
            int removed = 0;
            foreach (Paragraph paragraph in paragraphs)
            {
                foreach (Func<ParagraphProperties, Func<bool>?> member in s_paragraph)
                {
                    EffectiveParagraphProperties before = Of(paragraph);
                    if (member(paragraph.Properties) is { } restore)
                    {
                        removed += Keeps(before.Equals(Of(paragraph)), restore);
                    }
                }

                foreach (InlineItem item in paragraph.Items)
                {
                    removed += item switch
                    {
                        Run run => Remove(run.Properties, () => HyperlinkAppearance.Apply(Of(paragraph, run.Properties))),
                        TextField field => Remove(field.Properties, () => HyperlinkAppearance.Apply(Of(paragraph, field.Properties))),
                        LineBreak lineBreak => Remove(lineBreak.Properties, () => Of(paragraph, lineBreak.Properties)),
                        _ => 0,
                    };
                }

                removed += Remove(paragraph.EndProperties, () => Of(paragraph, paragraph.EndProperties));
            }

            return removed;
        }

        // The values are resolved anew each time: the cache of the effective values holds what it had while a change batch is open.
        private static EffectiveParagraphProperties Of(Paragraph paragraph)
        {
            EffectiveBullet bullet = NumberingSequencer.Apply(paragraph, BulletResolver.Resolve(paragraph, TextQuery.Of(paragraph, null)));
            return ParagraphChains.Resolve(TextQuery.Of(paragraph, null), bullet);
        }

        private static EffectiveRunProperties Of(Paragraph paragraph, RunProperties properties)
        {
            return RunChains.Resolve(TextQuery.Of(paragraph, properties));
        }

        private static int Remove(RunProperties properties, Func<EffectiveRunProperties> effective)
        {
            int removed = 0;
            foreach (Func<RunProperties, Func<bool>?> member in s_run)
            {
                EffectiveRunProperties before = effective();
                if (member(properties) is { } restore)
                {
                    removed += Keeps(before.Equals(effective()), restore);
                }
            }

            return removed;
        }

        private static int Keeps(bool same, Func<bool> restore)
        {
            if (same)
            {
                return 1;
            }

            _ = restore();
            return 0;
        }

        // Takes a declared value away and returns what puts it back, or null when nothing is declared.
        private static Func<bool>? Try<T>(T? value, Action<T?> set)
            where T : struct
        {
            if (value is null)
            {
                return null;
            }

            set(null);
            return () =>
            {
                set(value);
                return true;
            };
        }

        private static Func<bool>? TryReference<T>(T? value, Action<T?> set)
            where T : class
        {
            if (value is null)
            {
                return null;
            }

            set(null);
            return () =>
            {
                set(value);
                return true;
            };
        }
    }

    public sealed partial class Paragraph
    {
        /// <summary>
        /// Removes declared paragraph and run values that equal what would be inherited without them, so that nothing looks different (FR-TXT-147).
        /// The call is one change.
        /// </summary>
        /// <returns>The number of removed declarations.</returns>
        public int RemoveRedundantFormatting()
        {
            using var batch = ChangeBatch.Begin(this);
            return RedundantFormattingRemover.Remove([this]);
        }
    }

    public sealed partial class TextBody
    {
        /// <summary>Removes redundant declarations in every paragraph, as <see cref="Paragraph.RemoveRedundantFormatting"/> does.</summary>
        /// <returns>The number of removed declarations.</returns>
        public int RemoveRedundantFormatting()
        {
            using var batch = ChangeBatch.Begin(this);
            return RedundantFormattingRemover.Remove(Paragraphs);
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>Removes redundant declarations in every text of the shape, as <see cref="Paragraph.RemoveRedundantFormatting"/> does.</summary>
        /// <returns>The number of removed declarations.</returns>
        public int RemoveRedundantFormatting()
        {
            using var batch = ChangeBatch.Begin(this);
            return RedundantFormattingRemover.Remove(TextParagraphs.Of(TextScopeWalker.Bodies([this])));
        }
    }
}

namespace PowerSharp
{
    public abstract partial class SlideBase
    {
        /// <summary>Removes redundant declarations in every text of the page, as <see cref="Paragraph.RemoveRedundantFormatting"/> does.</summary>
        /// <returns>The number of removed declarations.</returns>
        public int RemoveRedundantFormatting()
        {
            using var batch = ChangeBatch.Begin(this);
            return RedundantFormattingRemover.Remove(TextParagraphs.Of(TextScopeWalker.Bodies(Shapes.Shapes)));
        }
    }

    public sealed partial class Presentation
    {
        /// <summary>
        /// Removes redundant declarations in the text of the slides, notes, layouts and masters, as <see cref="Paragraph.RemoveRedundantFormatting"/>
        /// does. The call is one change.
        /// </summary>
        /// <returns>The number of removed declarations.</returns>
        public int RemoveRedundantFormatting()
        {
            using var mutation = MutationScope.Begin(VersionStamp);
            VersionStamp.BeginBatch();
            try
            {
                return RedundantFormattingRemover.Remove(TextParagraphs.All(this));
            }
            finally
            {
                VersionStamp.EndBatch(this, changed: false);
            }
        }
    }
}
