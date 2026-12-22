// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

/// <summary>
/// Numbers the paragraphs of a text body by the algorithm of spec 11 section 6.2 (FR-TXT-067). The numbers of a body are computed
/// together and cached with the effective values until the presentation changes.
/// </summary>
internal static class NumberingSequencer
{
    private const int LevelCount = 9;

    private static readonly EffectiveGroup<TextBody, Dictionary<Paragraph, int>> s_numbers = new("TextNumbering", Compute);

    /// <summary>Gets the numbers of the body; a paragraph without a number has no entry.</summary>
    internal static IReadOnlyDictionary<Paragraph, int> GetNumbers(TextBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return s_numbers.Get(body);
    }

    /// <summary>Gets the number of a paragraph, or <see langword="null"/> when it shows none or lies in no body.</summary>
    internal static int? GetNumber(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        return paragraph.Body is { } body && GetNumbers(body).TryGetValue(paragraph, out int number) ? number : null;
    }

    /// <summary>Adds the number and the label to the resolved bullet of a paragraph that shows an automatic number.</summary>
    internal static EffectiveBullet Apply(Paragraph paragraph, EffectiveBullet bullet)
    {
        return bullet is { Kind: BulletKind.AutoNumber, IsVisible: true, Scheme: { } scheme } && GetNumber(paragraph) is { } number
            ? bullet with { Number = number, Label = AutoNumberFormatter.Format(scheme, number) }
            : bullet;
    }

    private static Dictionary<Paragraph, int> Compute(TextBody body)
    {
        var numbers = new Dictionary<Paragraph, int>();
        Span<int> counter = stackalloc int[LevelCount]; // 0 is empty: numbers start at 1.
        Span<AutoNumberScheme> scheme = stackalloc AutoNumberScheme[LevelCount];
        Span<int> start = stackalloc int[LevelCount];
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            // The bullet without its number: Paragraph.GetEffectiveBullet asks this class for that.
            EffectiveBullet bullet = BulletResolver.Resolve(paragraph, TextQuery.Of(paragraph, null));
            int level = Math.Clamp(paragraph.Level, 0, LevelCount - 1);
            if (bullet is { Kind: BulletKind.AutoNumber, Scheme: { } current })
            {
                bool continues = counter[level] != 0 && scheme[level] == current && start[level] == bullet.StartAt;
                if (!bullet.IsVisible)
                {
                    // An empty numbered paragraph takes no number, but ends what it does not continue.
                    if (NumberingDeviations.EmptyNumberedParagraphRestarts)
                    {
                        counter[(continues ? level + 1 : level)..].Clear();
                    }

                    continue;
                }

                if (continues)
                {
                    counter[level]++;
                }
                else
                {
                    counter[level] = bullet.StartAt;
                    scheme[level] = current;
                    start[level] = bullet.StartAt;
                }

                numbers.Add(paragraph, counter[level]);
                counter[(level + 1)..].Clear();
            }
            else if (NumberingDeviations.EmptyParagraphBreaksSequence || HasText(paragraph))
            {
                counter[level..].Clear();
            }
        }

        return numbers;
    }

    private static bool HasText(Paragraph paragraph)
    {
        foreach (InlineItem item in paragraph.Items)
        {
            if (item.AgentLength > 0)
            {
                return true;
            }
        }

        return false;
    }
}
