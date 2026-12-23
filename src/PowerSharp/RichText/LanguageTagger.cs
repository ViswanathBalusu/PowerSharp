// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;

namespace PowerSharp.RichText
{
    /// <summary>Gives runs without a language of the document the language of their script (spec 11 section 6.11, FR-TXT-215).</summary>
    internal static class LanguageTagger
    {
        public static LanguageTaggingOptions Check(LanguageTaggingOptions? options)
        {
            options ??= LanguageTaggingOptions.Default;
            options.Validate();
            return options;
        }

        public static LanguageTaggingResult Apply(IEnumerable<Paragraph> paragraphs, LanguageTaggingOptions options)
        {
            Dictionary<UnicodeScript, string> languages = options.Resolve();
            var found = new List<(Run Run, string Language)>();
            int undecided = 0;
            foreach (Paragraph paragraph in paragraphs)
            {
                foreach (Run run in paragraph.Items.OfType<Run>())
                {
                    if (GetScript(run.Text) is not { } script || !RunChains.HasDefaultLanguage(paragraph, run))
                    {
                        continue;
                    }

                    if (languages.TryGetValue(script, out string? language))
                    {
                        found.Add((run, language));
                    }
                    else
                    {
                        undecided++;
                    }
                }
            }

            // Everything is judged before the first change, so that no run is judged by what another one got.
            foreach ((Run run, string language) in found)
            {
                run.Properties.Language = language;
            }

            return new LanguageTaggingResult(found.Count, undecided);
        }

        /// <summary>
        /// Gets the script that most letters of a text have, the first one of equals, or <see langword="null"/> for a text without a letter. Han is decided by what stands with it: with
        /// kana the text is Japanese, with Hangul it is Korean, whatever the counts are.
        /// </summary>
        public static UnicodeScript? GetScript(string text)
        {
            var counts = new List<(UnicodeScript Script, int Count)>();
            foreach (Rune rune in text.EnumerateRunes())
            {
                UnicodeScript script = CoreUnicode.GetScript(rune.Value);
                if (script is UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown)
                {
                    continue;
                }

                int at = counts.FindIndex(entry => entry.Script == script);
                if (at < 0)
                {
                    counts.Add((script, 1));
                }
                else
                {
                    counts[at] = (script, counts[at].Count + 1);
                }
            }

            if (counts.Count == 0)
            {
                return null;
            }

            UnicodeScript first = MostOf(counts);
            if (first == UnicodeScript.Han)
            {
                List<(UnicodeScript Script, int Count)> partners = counts.FindAll(static entry => entry.Script is UnicodeScript.Hiragana or UnicodeScript.Katakana or UnicodeScript.Hangul);
                return partners.Count > 0 ? MostOf(partners) : first;
            }

            return first;
        }

        private static UnicodeScript MostOf(List<(UnicodeScript Script, int Count)> counts)
        {
            (UnicodeScript Script, int Count) best = counts[0];
            foreach ((UnicodeScript Script, int Count) entry in counts)
            {
                best = entry.Count > best.Count ? entry : best;
            }

            return best.Script;
        }
    }
}

namespace PowerSharp.RichText
{
    public sealed partial class Paragraph
    {
        /// <summary>Sets the language of the runs that neither declare nor inherit one from the document, by the script that most of their letters have (FR-TXT-215). Latin and Han text is left as it is unless the options name a language for it. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LanguageTaggingOptions.Default"/>.</param>
        /// <returns>The numbers of runs that got a language and of those whose script tells none.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public LanguageTaggingResult TagLanguages(LanguageTaggingOptions? options = null)
        {
            options = LanguageTagger.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LanguageTagger.Apply([this], options);
        }
    }

    public sealed partial class TextBody
    {
        /// <summary>Does what <see cref="Paragraph.TagLanguages"/> does for every paragraph of the body. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LanguageTaggingOptions.Default"/>.</param>
        /// <returns>The numbers of runs that got a language and of those whose script tells none.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public LanguageTaggingResult TagLanguages(LanguageTaggingOptions? options = null)
        {
            options = LanguageTagger.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LanguageTagger.Apply(Paragraphs, options);
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>
        /// Does what <see cref="Paragraph.TagLanguages"/> does for every text that the shape holds, those of grouped shapes, table cells and SmartArt nodes included. The call is one change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LanguageTaggingOptions.Default"/>.</param>
        /// <returns>The numbers of runs that got a language and of those whose script tells none.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public LanguageTaggingResult TagLanguages(LanguageTaggingOptions? options = null)
        {
            options = LanguageTagger.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LanguageTagger.Apply(TextParagraphs.Of(TextScopeWalker.Bodies([this])), options);
        }
    }
}

namespace PowerSharp
{
    public abstract partial class SlideBase
    {
        /// <summary>Does what <see cref="Paragraph.TagLanguages"/> does for every text of the page. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LanguageTaggingOptions.Default"/>.</param>
        /// <returns>The numbers of runs that got a language and of those whose script tells none.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public LanguageTaggingResult TagLanguages(LanguageTaggingOptions? options = null)
        {
            options = LanguageTagger.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LanguageTagger.Apply(TextParagraphs.Of(TextScopeWalker.Bodies(Shapes.Shapes)), options);
        }
    }

    public sealed partial class Presentation
    {
        /// <summary>Does what <see cref="Paragraph.TagLanguages"/> does for every text of the slides, notes, layouts and masters. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LanguageTaggingOptions.Default"/>.</param>
        /// <returns>The numbers of runs that got a language and of those whose script tells none.</returns>
        /// <exception cref="System.ArgumentException">The options are invalid; nothing changes.</exception>
        public LanguageTaggingResult TagLanguages(LanguageTaggingOptions? options = null)
        {
            options = LanguageTagger.Check(options);
            using var mutation = MutationScope.Begin(VersionStamp);
            VersionStamp.BeginBatch();
            try
            {
                return LanguageTagger.Apply(TextParagraphs.All(this), options);
            }
            finally
            {
                VersionStamp.EndBatch(this, changed: false);
            }
        }
    }
}
