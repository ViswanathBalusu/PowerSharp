// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Equations
{
    /// <summary>Which spans <see cref="TextBody.ConvertLatexText"/> converts (FR-MTH-077).</summary>
    public sealed record LatexTextOptions : OptionsBase
    {
        /// <summary>Gets the default options: both kinds of spans.</summary>
        public static LatexTextOptions Default { get; } = new();

        /// <summary>Gets a value indicating whether <c>$…$</c> becomes an equation in the line of text.</summary>
        public bool Inline { get; init; } = true;

        /// <summary>Gets a value indicating whether <c>$$…$$</c> becomes display math in a paragraph of its own.</summary>
        public bool Display { get; init; } = true;

        /// <inheritdoc/>
        public override void Validate()
        {
        }
    }

    /// <summary>A span that looks like LaTeX and cannot be read; its text stays as it is.</summary>
    /// <param name="Paragraph">The paragraph that holds the span after the conversion.</param>
    /// <param name="Offset">Where the span starts in the text of the paragraph (<see cref="AgentText"/>) after the conversion, in UTF-16 code units.</param>
    /// <param name="Text">The span with its <c>$</c> signs.</param>
    /// <param name="Message">What the LaTeX parser found.</param>
    public sealed record LatexTextFailure(Paragraph Paragraph, int Offset, string Text, string Message);

    /// <summary>What the conversion of LaTeX in text did (FR-MTH-077).</summary>
    /// <param name="Converted">The new equations, in the order of the text.</param>
    /// <param name="Failed">The spans that cannot be read, in the order of the text.</param>
    public sealed record LatexTextResult(IReadOnlyList<MathItem> Converted, IReadOnlyList<LatexTextFailure> Failed);

    /// <summary>
    /// Puts equations in the place of <c>$…$</c> and <c>$$…$$</c> in text (FR-MTH-077). A single <c>$</c> opens a span when no space follows it, and closes one when no space is before it and no digit
    /// behind it, so that prices stay text; <c>\$</c> is never a delimiter. A span may go over several runs, but not over a field or an equation, and <c>$…$</c> not over a line break.
    /// </summary>
    internal static class LatexTextConverter
    {
        // What a field, an equation or preserved content stands for in the text that is searched.
        private const char Barrier = '\uFFFC';

        public static LatexTextOptions Check(LatexTextOptions? options)
        {
            options ??= LatexTextOptions.Default;
            options.Validate();
            return options;
        }

        /// <summary>Whether PowerPoint reads equations in a text: those of charts and SmartArt graphics are in parts without them.</summary>
        public static bool CanHoldMath(TextBody? body)
        {
            return body?.Parent is null or Shape or TableCell;
        }

        public static LatexTextResult Apply(IEnumerable<Paragraph> paragraphs, LatexTextOptions options)
        {
            var converted = new List<MathItem>();
            var failed = new List<LatexTextFailure>();

            // A list first: display math adds paragraphs.
            foreach (Paragraph paragraph in paragraphs.ToList())
            {
                if (CanHoldMath(paragraph.Body))
                {
                    Convert(paragraph, options, converted, failed);
                }
            }

            return new LatexTextResult(converted.AsReadOnly(), failed.AsReadOnly());
        }

        /// <summary>Whether a paragraph has a span that would be converted.</summary>
        public static bool HasSpan(Paragraph paragraph, LatexTextOptions options)
        {
            return CanHoldMath(paragraph.Body)
                && paragraph.Items.Any(static item => item is Run run && run.Text.Contains('$', StringComparison.Ordinal))
                && Find(TextOf(paragraph), options).Any(static span => TryParse(span, out _) is not null);
        }

        private static void Convert(Paragraph paragraph, LatexTextOptions options, List<MathItem> converted, List<LatexTextFailure> failed)
        {
            string text = TextOf(paragraph);
            if (!text.Contains('$', StringComparison.Ordinal))
            {
                return;
            }

            var items = new List<MathItem>();
            var open = new List<Failure>();

            // From the end, so that the offsets before a span stay valid.
            foreach (Span span in Enumerable.Reverse(Find(text, options)))
            {
                if (TryParse(span, out string message) is not { } content)
                {
                    open.Add(new Failure(paragraph, span.Start, span.Text, message));
                    continue;
                }

                MathItem item;
                if (span.IsDisplay && paragraph.Body is not null)
                {
                    item = ToDisplay(paragraph, span, content, open);
                }
                else
                {
                    item = MathItem.FromContent(content);
                    Replace(paragraph, span.Start, span.End, item);
                    Move(open, paragraph, span.End, paragraph, item.AgentLength - (span.End - span.Start));
                }

                items.Add(item);
            }

            items.Reverse();
            converted.AddRange(items);
            open.Reverse();
            failed.AddRange(open.Select(static failure => new LatexTextFailure(failure.Paragraph, failure.Offset, failure.Text, failure.Message)));
        }

        private static MathItem ToDisplay(Paragraph paragraph, Span span, MathContent content, List<Failure> open)
        {
            string text = TextOf(paragraph);
            int start = span.Start;
            int end = span.End;

            // The spaces and line breaks beside the span only kept it apart from the text.
            while (start > 0 && text[start - 1] is ' ' or '\t' or '\n')
            {
                start--;
            }

            while (end < text.Length && text[end] is ' ' or '\t' or '\n')
            {
                end++;
            }

            var item = MathItem.FromContent(MathDisplay.Of(content));
            if (end < text.Length)
            {
                Paragraph tail = paragraph.SplitAt(end);
                Move(open, paragraph, end, tail, -end);
            }

            Paragraph place = start > 0 ? paragraph.SplitAt(start) : paragraph;
            Replace(place, 0, end - start, item);
            return item;
        }

        // The equation takes the size and the fill of the text that it replaces.
        private static void Replace(Paragraph paragraph, int start, int end, MathItem item)
        {
            (int first, int stop) = RunSplitter.Isolate(paragraph, start, end, static _ => true, TextEditReadState.Of(paragraph.Body));
            RunProperties? format = RunSplitter.PropertiesOf(paragraph.Items[first]);
            if (format?.Size is not null || format?.Fill is not null)
            {
                item.ApplyFormat(properties =>
                {
                    properties.Size = format.Size;
                    properties.Fill = format.Fill;
                });
            }

            paragraph.DetachRange(first, stop - first);
            paragraph.InsertItem(first, item);
        }

        private static void Move(List<Failure> open, Paragraph from, int behind, Paragraph to, int by)
        {
            foreach (Failure failure in open)
            {
                if (ReferenceEquals(failure.Paragraph, from) && failure.Offset >= behind)
                {
                    failure.Paragraph = to;
                    failure.Offset += by;
                }
            }
        }

        private static string TextOf(Paragraph paragraph)
        {
            var builder = new StringBuilder();
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run:
                        _ = builder.Append(run.Text);
                        break;
                    case LineBreak:
                        _ = builder.Append('\n');
                        break;
                    default:
                        _ = builder.Append(Barrier, item.AgentLength);
                        break;
                }
            }

            return builder.ToString();
        }

        private static MathContent? TryParse(Span span, out string message)
        {
            message = string.Empty;
            string latex = span.Latex;
            try
            {
                MathContent content = MathConverter.ParseLatex(latex, display: false);
                if (MathNodeCount.Of(content) > 0 && (span.IsDisplay || content is MathZone))
                {
                    return content;
                }

                message = "The span has no equation that fits a line of text.";
            }
            catch (MathParseException exception)
            {
                message = exception.Message;
            }

            return null;
        }

        private static List<Span> Find(string text, LatexTextOptions options)
        {
            var spans = new List<Span>();
            int at = 0;
            while (at < text.Length)
            {
                if (text[at] == '\\')
                {
                    at += 2;
                    continue;
                }

                if (text[at] != '$')
                {
                    at++;
                    continue;
                }

                bool isDisplay = at + 1 < text.Length && text[at + 1] == '$';
                int width = isDisplay ? 2 : 1;
                int close = isDisplay ? CloseDisplay(text, at + 2) : CloseInline(text, at + 1);
                if (close < 0)
                {
                    // Four signs in a row are an empty span, not the start of one.
                    at += isDisplay && text.AsSpan(at + 2).StartsWith("$$", StringComparison.Ordinal) ? 4 : width;
                    continue;
                }

                if (isDisplay ? options.Display : options.Inline)
                {
                    spans.Add(new Span(at, close + width, isDisplay, text[at..(close + width)], text[(at + width)..close]));
                }

                at = close + width;
            }

            return spans;
        }

        private static int CloseDisplay(string text, int from)
        {
            bool hasContent = false;
            for (int i = from; i < text.Length && text[i] != Barrier; i++)
            {
                if (text[i] == '$')
                {
                    return hasContent && i + 1 < text.Length && text[i + 1] == '$' ? i : -1;
                }

                hasContent |= !char.IsWhiteSpace(text[i]);
                i += text[i] == '\\' ? 1 : 0;
            }

            return -1;
        }

        private static int CloseInline(string text, int from)
        {
            if (from >= text.Length || char.IsWhiteSpace(text[from]))
            {
                return -1;
            }

            for (int i = from; i < text.Length && text[i] is not (Barrier or '\n'); i++)
            {
                if (text[i] == '\\')
                {
                    i++;
                }
                else if (text[i] == '$')
                {
                    // A dollar sign that cannot close ends the search, as in "$5 and $10".
                    return !char.IsWhiteSpace(text[i - 1]) && !(i + 1 < text.Length && (char.IsAsciiDigit(text[i + 1]) || text[i + 1] == '$')) ? i : -1;
                }
            }

            return -1;
        }

        private readonly record struct Span(int Start, int End, bool IsDisplay, string Text, string Latex);

        private sealed class Failure(Paragraph paragraph, int offset, string text, string message)
        {
            public Paragraph Paragraph { get; set; } = paragraph;

            public int Offset { get; set; } = offset;

            public string Text { get; } = text;

            public string Message { get; } = message;
        }
    }

    /// <summary>The two forms of an equation: a zone in a line of text, and a math paragraph.</summary>
    internal static class MathDisplay
    {
        /// <summary>Gives detached content the form of display math.</summary>
        public static MathContent Of(MathContent content)
        {
            if (content is not MathZone zone)
            {
                return content;
            }

            var paragraph = new MathParagraph();
            paragraph.AddZone(zone);
            paragraph.RemoveZoneAt(0);
            return paragraph;
        }

        /// <summary>Gives detached content the form of an equation in a line of text, or <see langword="null"/> when it has several.</summary>
        public static MathContent? InlineOf(MathContent content)
        {
            if (content is not MathParagraph paragraph)
            {
                return content;
            }

            if (paragraph.Zones.Count != 1)
            {
                return null;
            }

            // Leaves an empty zone in its place.
            MathZone zone = paragraph.Zones[0];
            paragraph.RemoveZoneAt(0);
            return zone;
        }
    }
}

namespace PowerSharp.RichText
{
    public sealed partial class Paragraph
    {
        /// <summary>
        /// Puts equations in the place of <c>$…$</c> and <c>$$…$$</c> spans that can be read as LaTeX (FR-MTH-077), in the size and color of the text there. <c>$$…$$</c> becomes display math in a
        /// paragraph of its own; the text around it stays in paragraphs with the same formatting. Prices such as <c>$5</c> and <c>\$</c> stay text. The call is one change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LatexTextOptions.Default"/>.</param>
        /// <returns>The new equations, and the spans that cannot be read and stay as they are.</returns>
        public LatexTextResult ConvertLatexText(LatexTextOptions? options = null)
        {
            options = LatexTextConverter.Check(options);
            using var batch = ChangeBatch.Begin(Body is { } body ? body : this);
            return LatexTextConverter.Apply([this], options);
        }
    }

    public sealed partial class TextBody
    {
        /// <summary>Does what <see cref="Paragraph.ConvertLatexText"/> does for every paragraph of the body. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LatexTextOptions.Default"/>.</param>
        /// <returns>The new equations, and the spans that cannot be read and stay as they are.</returns>
        public LatexTextResult ConvertLatexText(LatexTextOptions? options = null)
        {
            options = LatexTextConverter.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LatexTextConverter.Apply(Paragraphs, options);
        }
    }
}

namespace PowerSharp.Shapes
{
    public abstract partial class Shape
    {
        /// <summary>
        /// Does what <see cref="Paragraph.ConvertLatexText"/> does for the text of the shape, that of grouped shapes and table cells included. SmartArt graphics hold no equations. The call is one change.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LatexTextOptions.Default"/>.</param>
        /// <returns>The new equations, and the spans that cannot be read and stay as they are.</returns>
        public LatexTextResult ConvertLatexText(LatexTextOptions? options = null)
        {
            options = LatexTextConverter.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LatexTextConverter.Apply(TextParagraphs.Of(TextScopeWalker.Bodies([this], includeSmartArt: false)), options);
        }
    }
}

namespace PowerSharp
{
    public abstract partial class SlideBase
    {
        /// <summary>Does what <see cref="Paragraph.ConvertLatexText"/> does for every text of the page. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LatexTextOptions.Default"/>.</param>
        /// <returns>The new equations, and the spans that cannot be read and stay as they are.</returns>
        public LatexTextResult ConvertLatexText(LatexTextOptions? options = null)
        {
            options = LatexTextConverter.Check(options);
            using var batch = ChangeBatch.Begin(this);
            return LatexTextConverter.Apply(TextParagraphs.Of(TextScopeWalker.Bodies(Shapes.Shapes, includeSmartArt: false)), options);
        }
    }

    public sealed partial class Presentation
    {
        /// <summary>Does what <see cref="Paragraph.ConvertLatexText"/> does for every text of the slides and their notes. The call is one change.</summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="LatexTextOptions.Default"/>.</param>
        /// <returns>The new equations, and the spans that cannot be read and stay as they are.</returns>
        public LatexTextResult ConvertLatexText(LatexTextOptions? options = null)
        {
            options = LatexTextConverter.Check(options);
            using var mutation = MutationScope.Begin(VersionStamp);
            VersionStamp.BeginBatch();
            try
            {
                var scope = new TextSearchOptions { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes, IncludeSmartArt = false };
                return LatexTextConverter.Apply(TextScopeWalker.Walk(this, scope).Select(static entry => entry.Paragraph), options);
            }
            finally
            {
                VersionStamp.EndBatch(this, changed: false);
            }
        }
    }
}
