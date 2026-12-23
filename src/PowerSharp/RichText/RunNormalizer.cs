// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.RichText
{
    /// <summary>Joins adjacent runs of equal formatting and removes empty runs (spec 11 section 6.7, FR-TXT-270 to FR-TXT-275).</summary>
    internal static class RunNormalizer
    {
        internal static RunNormalizationResult Normalize(IEnumerable<Paragraph> paragraphs, RunNormalizationOptions? options)
        {
            options ??= RunNormalizationOptions.Default;
            options.Validate();
            var comparer = RunPropertiesComparer.Ignoring(options.IgnoredProperties);
            int merged = 0;
            int removed = 0;
            foreach (Paragraph paragraph in paragraphs)
            {
                Normalize(paragraph, comparer, options.MergeEquivalentEffective, ref merged, ref removed);
            }

            return new RunNormalizationResult(merged, removed);
        }

        private static void Normalize(Paragraph paragraph, RunPropertiesComparer comparer, bool byEffect, ref int merged, ref int removed)
        {
            IReadOnlyList<InlineItem> items = paragraph.Items;
            if (items.Count == 0)
            {
                return;
            }

            // Preserved content that stands among the items keeps the runs on its two sides apart.
            HashSet<int>? barriers = null;
            if (paragraph.PreservedOrNull is { Count: > 0 } preserved)
            {
                for (int i = 0; i < preserved.Count; i++)
                {
                    PreservedAnchor anchor = preserved[i].Anchor;
                    if (anchor.IsChildRelative)
                    {
                        _ = (barriers ??= []).Add(anchor.Kind == PreservedAnchorKind.BeforeChild ? anchor.ChildIndex : anchor.ChildIndex + 1);
                    }
                }
            }

            // Everything is compared before the first change, so that effective values are read from the paragraph as it is.
            bool[] drop = new bool[items.Count];
            List<(Run Run, StringBuilder Text)>? joined = null;
            Run? previous = null;
            EffectiveRunProperties? previousLook = null;
            int length = 0;
            int changes = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (barriers?.Contains(i) == true)
                {
                    previous = null;
                }

                if (items[i] is not Run run)
                {
                    previous = null;
                    continue;
                }

                if (run.Text.Length == 0)
                {
                    drop[i] = true;
                    removed++;
                    changes++;
                    continue;
                }

                EffectiveRunProperties? look = byEffect ? run.GetEffective() : null;
                if (previous is not null
                    && (long)length + run.Text.Length <= TextLimits.MaxRunLength
                    && (comparer.Equals(previous.Properties, run.Properties) || (byEffect && SameLook(previous.Properties, previousLook!, run.Properties, look!))))
                {
                    if (joined is null || !ReferenceEquals(joined[^1].Run, previous))
                    {
                        (joined ??= []).Add((previous, new StringBuilder(previous.Text)));
                    }

                    _ = joined[^1].Text.Append(run.Text);
                    length += run.Text.Length;
                    drop[i] = true;
                    merged++;
                    changes++;
                    continue;
                }

                previous = run;
                previousLook = look;
                length = run.Text.Length;
            }

            if (changes == 0)
            {
                return;
            }

            foreach ((Run run, StringBuilder text) in joined ?? [])
            {
                run.Text = text.ToString();
            }

            Remove(paragraph, drop, barriers is null);
        }

        // What shows is the same, and so are the things that do not show but must not be lost.
        private static bool SameLook(RunProperties first, EffectiveRunProperties firstLook, RunProperties second, EffectiveRunProperties secondLook)
        {
            return firstLook.Equals(secondLook)
                && string.Equals(first.Bookmark, second.Bookmark, StringComparison.Ordinal)
                && RunPropertiesComparer.SamePreserved(first.PreservedOrNull, second.PreservedOrNull);
        }

        // Without preserved content among the items all are detached and the kept ones attached again, which is linear; with it, the places of
        // that content follow each removal.
        private static void Remove(Paragraph paragraph, bool[] drop, bool nothingAmongItems)
        {
            if (nothingAmongItems)
            {
                var kept = new List<InlineItem>();
                for (int i = 0; i < drop.Length; i++)
                {
                    if (!drop[i])
                    {
                        kept.Add(paragraph.Items[i]);
                    }
                }

                paragraph.DetachRange(0, drop.Length);
                paragraph.AttachRange(0, kept);
                return;
            }

            for (int i = drop.Length - 1; i >= 0; i--)
            {
                if (drop[i])
                {
                    paragraph.DetachRange(i, 1);
                }
            }
        }
    }

    /// <summary>The paragraphs that the text of a shape, a page or a presentation holds, for the calls that work on all of them.</summary>
    internal static class TextParagraphs
    {
        internal static IEnumerable<Paragraph> Of(IEnumerable<TextBody> bodies)
        {
            foreach (TextBody body in bodies)
            {
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    yield return paragraph;
                }
            }
        }

        /// <summary>Every paragraph of every page: slides with their notes, layouts, masters, the notes master and the handout master.</summary>
        internal static IEnumerable<Paragraph> All(Presentation presentation)
        {
            var options = new TextSearchOptions
            {
                Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes | TextSearchScopes.Layouts | TextSearchScopes.Masters
                    | TextSearchScopes.NotesMaster | TextSearchScopes.HandoutMaster,
            };
            foreach (TextScopeParagraph entry in TextScopeWalker.Walk(presentation, options))
            {
                yield return entry.Paragraph;
            }
        }
    }

    public sealed partial class Paragraph
    {
        /// <summary>
        /// Joins adjacent runs of equal declared formatting and removes runs without text, without changing the text or how any character looks
        /// (FR-TXT-270 to FR-TXT-275). Line breaks, fields, math and preserved items are never merged. The call is one change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="RunNormalizationOptions.Default"/>.</param>
        /// <returns>The numbers of merged and removed runs.</returns>
        public RunNormalizationResult NormalizeRuns(RunNormalizationOptions? options = null)
        {
            using var batch = ChangeBatch.Begin(this);
            return RunNormalizer.Normalize([this], options);
        }
    }

    public sealed partial class TextBody
    {
        /// <summary>Joins the runs of every paragraph of the body, as <see cref="Paragraph.NormalizeRuns"/> does. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="RunNormalizationOptions.Default"/>.</param>
        /// <returns>The numbers of merged and removed runs.</returns>
        public RunNormalizationResult NormalizeRuns(RunNormalizationOptions? options = null)
        {
            using var batch = ChangeBatch.Begin(this);
            return RunNormalizer.Normalize(Paragraphs, options);
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>
        /// Joins the runs of every text that the shape holds, those of grouped shapes, table cells and SmartArt nodes included, as
        /// <see cref="Paragraph.NormalizeRuns"/> does. The call is one change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="RunNormalizationOptions.Default"/>.</param>
        /// <returns>The numbers of merged and removed runs.</returns>
        public RunNormalizationResult NormalizeRuns(RunNormalizationOptions? options = null)
        {
            using var batch = ChangeBatch.Begin(this);
            return RunNormalizer.Normalize(TextParagraphs.Of(TextScopeWalker.Bodies([this])), options);
        }
    }
}

namespace PowerSharp
{
    public abstract partial class SlideBase
    {
        /// <summary>Joins the runs of every text of the page, as <see cref="Paragraph.NormalizeRuns"/> does. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="RunNormalizationOptions.Default"/>.</param>
        /// <returns>The numbers of merged and removed runs.</returns>
        public RunNormalizationResult NormalizeRuns(RunNormalizationOptions? options = null)
        {
            using var batch = ChangeBatch.Begin(this);
            return RunNormalizer.Normalize(TextParagraphs.Of(TextScopeWalker.Bodies(Shapes.Shapes)), options);
        }
    }

    public sealed partial class Presentation
    {
        /// <summary>
        /// Joins the runs of every text of the slides, notes, layouts and masters, as <see cref="Paragraph.NormalizeRuns"/> does. The call is one
        /// change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="RunNormalizationOptions.Default"/>.</param>
        /// <returns>The numbers of merged and removed runs.</returns>
        public RunNormalizationResult NormalizeRuns(RunNormalizationOptions? options = null)
        {
            using var mutation = MutationScope.Begin(VersionStamp);
            VersionStamp.BeginBatch();
            try
            {
                return RunNormalizer.Normalize(TextParagraphs.All(this), options);
            }
            finally
            {
                VersionStamp.EndBatch(this, changed: false);
            }
        }
    }
}
