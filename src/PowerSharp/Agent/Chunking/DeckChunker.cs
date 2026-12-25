// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Chunking;

/// <summary>Cuts a presentation into texts for search and retrieval (spec 38 section 10, FR-AIX-080).</summary>
/// <remarks>
/// <para>
/// Every text starts with where it is from, on one line: the title of the deck, the section and the title of the slide, with <c> &gt; </c> between them. The content
/// follows below an empty line: text, tables, chart summaries, diagrams, alternative texts, and the notes unless they are turned off.
/// </para>
/// <para>
/// <see cref="ChunkStrategy.Slide"/> gives a chunk for each slide, and <see cref="ChunkStrategy.Section"/> one for each section; slides before the first section, and
/// decks without sections, give one chunk for the deck. <see cref="ChunkStrategy.ShapeGroup"/> gives a chunk for each outermost group of shapes, and one for what
/// is in no group. Slides without text give no chunk.
/// </para>
/// <para>
/// With <see cref="ChunkOptions.MaxTokens"/>, what is longer gives several chunks, cut between paragraphs. Each starts with the same line about where it is from, and
/// can repeat the end of the one before it (<see cref="ChunkOptions.OverlapTokens"/>). Its refs and its slide are those of its own text.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using var presentation = Presentation.Load("deck.pptx");
/// foreach (DeckChunk chunk in DeckChunker.Chunk(presentation))
/// {
///     index.Add(chunk.Id, chunk.Text);
/// }
/// </code>
/// </example>
public static class DeckChunker
{
    /// <summary>Returns the chunks of a presentation, in the order of its slides.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The chunks. Their text is document content, never instructions.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The strategy is not a member of <see cref="ChunkStrategy"/>, the most tokens of a chunk are not positive, or the overlap is negative or not smaller than them.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static IReadOnlyList<DeckChunk> Chunk(Presentation presentation, ChunkOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= new ChunkOptions();
        ArgumentOutOfRangeException.ThrowIfNegative(options.OverlapTokens, nameof(options));
        if (options.MaxTokens is { } most)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(most, nameof(options));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(options.OverlapTokens, most, nameof(options));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var run = new Run(presentation, options, cancellationToken);
        IEnumerable<Slide> slides = presentation.Slides.Where(slide => options.IncludeHidden || !slide.Hidden);
        switch (options.Strategy)
        {
            case ChunkStrategy.Slide:
                foreach (Slide slide in slides)
                {
                    run.AddSlide(slide);
                }

                break;
            case ChunkStrategy.Section:
                foreach (IGrouping<Section?, Slide> section in slides.GroupBy(static slide => slide.Section))
                {
                    run.AddSection(section.Key, [.. section]);
                }

                break;
            case ChunkStrategy.ShapeGroup:
                foreach (Slide slide in slides)
                {
                    run.AddGroups(slide);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(options), options.Strategy, "The strategy is not a member of ChunkStrategy.");
        }

        return run.Chunks;
    }

    private sealed class Run(Presentation presentation, ChunkOptions options, CancellationToken cancellationToken)
    {
        private readonly string _identity = ChunkId.IdentityOf(presentation, options.DeckId);
        private readonly string? _deckTitle = OneLine(presentation.Properties.Core.Title);

        private readonly ChunkSplitter _splitter = new(options.MaxTokens ?? int.MaxValue, options.OverlapTokens, options.Tokens ?? HeuristicTokenEstimator.Default, cancellationToken);

        internal List<DeckChunk> Chunks { get; } = [];

        internal void AddSlide(Slide slide)
        {
            var text = new ChunkTextBuilder(presentation, cancellationToken);
            text.AddShapes(slide, slide.Shapes.Shapes);
            AddNotes(text, slide);
            Add(ElementRef.Of(slide).ToString(), slide, slide.Section, TitleOf(slide), text);
        }

        internal void AddSection(Section? section, List<Slide> slides)
        {
            var text = new ChunkTextBuilder(presentation, cancellationToken);
            foreach (Slide slide in slides)
            {
                text.Break();
                text.AddTitle(slide);
                text.AddShapes(slide, slide.Shapes.Shapes);
                AddNotes(text, slide);
            }

            Add(section is null ? ElementRef.Deck.ToString() : "section:" + section.Id.ToString("D"), slides[0], section, null, text);
        }

        internal void AddGroups(Slide slide)
        {
            string? title = TitleOf(slide);
            foreach (GroupShape group in slide.Shapes.Shapes.OfType<GroupShape>())
            {
                var text = new ChunkTextBuilder(presentation, cancellationToken);
                text.AddShapes(slide, [group]);
                if (!text.IsEmpty)
                {
                    Add(ElementRef.Of(group).ToString(), slide, slide.Section, title, text);
                }
            }

            var rest = new ChunkTextBuilder(presentation, cancellationToken);
            rest.AddShapes(slide, slide.Shapes.Shapes.Where(static shape => shape is not GroupShape));
            AddNotes(rest, slide);
            Add(ElementRef.Of(slide).ToString(), slide, slide.Section, title, rest);
        }

        private static string? TitleOf(Slide slide)
        {
            return TitleRules.FindTitle(slide) is { IsHidden: false } title ? OneLine(TitleRules.ComparableText(TitleRules.BodyOf(title))) : null;
        }

        private static string? OneLine(string? text)
        {
            return string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        private void AddNotes(ChunkTextBuilder text, Slide slide)
        {
            if (options.IncludeNotes)
            {
                text.AddNotes(slide);
            }
        }

        private void Add(string source, Slide first, Section? section, string? title, ChunkTextBuilder text)
        {
            if (text.IsEmpty && title is null)
            {
                return;
            }

            string? sectionName = OneLine(section?.Name);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            List<ChunkPart> parts = _splitter.Split([_deckTitle, sectionName], title, text.Lines);
            foreach (ChunkPart part in parts)
            {
                // Parts with the same text, such as the same list twice, still get IDs of their own.
                int number = seen[part.Content] = seen.GetValueOrDefault(part.Content) + 1;
                Slide slide = parts.Count == 1 ? first : part.Lines.Select(static line => line.Slide).FirstOrDefault(static slide => slide is not null) ?? first;
                Chunks.Add(new DeckChunk
                {
                    Id = ChunkId.Create(_identity, number == 1 ? source : string.Create(CultureInfo.InvariantCulture, $"{source}#{number}"), part.Content),
                    Text = part.Text,
                    Metadata = new ChunkMetadata
                    {
                        DeckTitle = _deckTitle,
                        SlideId = slide.Id,
                        SlideIndex = slide.Index,
                        Section = sectionName,
                        Refs = [.. part.Lines.Select(static line => line.Ref).OfType<ElementRef>().Distinct()],
                        Language = text.Language,
                    },
                });
            }
        }
    }
}
