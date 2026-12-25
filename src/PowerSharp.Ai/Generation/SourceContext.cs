// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface.Chunking;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai.Generation;

/// <summary>The sources of a generation as pieces of a prompt: cut into parts, and only as many parts as the budget has room for (FR-AIS-162, T39.09.02).</summary>
/// <param name="Pieces">One piece of content for each source that has a part.</param>
/// <param name="OmittedParts">How many parts were left out.</param>
internal sealed record SourceContext(IReadOnlyList<PromptContent> Pieces, int OmittedParts)
{
    /// <summary>The most tokens of a part of a text. Smaller parts are chosen better, larger ones keep more of a thought together.</summary>
    internal const int PartTokens = 300;

    // Shorter words are mostly those that every text has.
    private const int MinWordLength = 4;

    /// <summary>Chooses the parts.</summary>
    /// <param name="request">What the presentation is to be about; parts that share words with it go first.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="maxTokens">The budget of all sources together.</param>
    /// <param name="tokens">What counts tokens.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The pieces.</returns>
    internal static SourceContext Create(string request, IReadOnlyList<GenerationSource> sources, int maxTokens, ITokenEstimator tokens, CancellationToken cancellationToken)
    {
        HashSet<string> words = WordsOf(request);
        var parts = new List<Part>();
        for (int i = 0; i < sources.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IEnumerable<string> texts = sources[i].Presentation is { } presentation
                ? DeckChunker.Chunk(presentation, null, cancellationToken).SelectMany(chunk => Split(chunk.Text, tokens))
                : Split(sources[i].Text!, tokens);
            parts.AddRange(texts.Select((text, position) => new Part(i, position, text, tokens.Count(text), WordsOf(text).Count(words.Contains))));
        }

        // Every source gets its share first, so that a long one does not push out a short one. What is left of the budget goes to the best parts of all.
        Part[] ranked = [.. parts.OrderByDescending(static part => part.Matches).ThenBy(static part => part.Source).ThenBy(static part => part.Position)];
        var chosen = new HashSet<Part>();
        int[] used = new int[sources.Count];
        int share = maxTokens / Math.Max(1, sources.Count);
        foreach (Part part in ranked.Where(part => used[part.Source] + part.Tokens <= share))
        {
            used[part.Source] += part.Tokens;
            _ = chosen.Add(part);
        }

        int total = used.Sum();
        foreach (Part part in ranked.Where(part => !chosen.Contains(part) && total + part.Tokens <= maxTokens))
        {
            total += part.Tokens;
            _ = chosen.Add(part);
        }

        var pieces = new List<PromptContent>();
        for (int i = 0; i < sources.Count; i++)
        {
            Part[] own = [.. chosen.Where(part => part.Source == i).OrderBy(static part => part.Position)];
            if (own.Length > 0)
            {
                // The name can be that of a file, so it is content too.
                pieces.Add(new PromptContent("Source " + FeatureSettings.Number(i + 1), (sources[i].Name is { } name ? "name: " + name + "\n" : string.Empty) + Join(own)));
            }
        }

        return new SourceContext(pieces, parts.Count - chosen.Count);
    }

    /// <summary>Cuts a text into parts, at empty lines where that is possible, then at the ends of lines and then between words.</summary>
    internal static IEnumerable<string> Split(string text, ITokenEstimator tokens)
    {
        var part = new StringBuilder();
        int used = 0;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n').SelectMany(line => Lines(line, tokens)))
        {
            int count = tokens.Count(line);

            // A part that is half full ends with its paragraph.
            if (used > 0 && (used + count > PartTokens || (line.Length == 0 && used > PartTokens / 2)))
            {
                yield return part.ToString().Trim('\n');
                _ = part.Clear();
                used = 0;
            }

            if (part.Length > 0 || !string.IsNullOrWhiteSpace(line))
            {
                _ = part.Append(line).Append('\n');
                used += count;
            }
        }

        if (used > 0)
        {
            yield return part.ToString().Trim('\n');
        }
    }

    private static IEnumerable<string> Lines(string line, ITokenEstimator tokens)
    {
        while (tokens.Count(line) > PartTokens)
        {
            int length = line.Length / 2;
            while (tokens.Count(line.AsSpan(0, length)) > PartTokens)
            {
                length /= 2;
            }

            int space = line.LastIndexOf(' ', length - 1);
            length = space > length / 2 ? space + 1 : char.IsHighSurrogate(line[length - 1]) && length > 1 ? length - 1 : length;
            yield return line[..length];
            line = line[length..];
        }

        yield return line;
    }

    private static string Join(Part[] parts)
    {
        var text = new StringBuilder(parts[0].Text);
        for (int i = 1; i < parts.Length; i++)
        {
            _ = text.Append(parts[i].Position == parts[i - 1].Position + 1 ? "\n\n" : "\n\n[...]\n\n").Append(parts[i].Text);
        }

        return text.ToString();
    }

    private static HashSet<string> WordsOf(string text)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool isWord = i < text.Length && char.IsLetterOrDigit(text[i]);
            if (isWord && start < 0)
            {
                start = i;
            }
            else if (!isWord && start >= 0)
            {
                if (i - start >= MinWordLength)
                {
                    _ = words.Add(text[start..i]);
                }

                start = -1;
            }
        }

        return words;
    }

    private sealed record Part(int Source, int Position, string Text, int Tokens, int Matches);
}
