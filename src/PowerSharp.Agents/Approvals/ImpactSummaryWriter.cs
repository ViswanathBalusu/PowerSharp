// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;

namespace PowerSharp.Agents;

/// <summary>
/// Writes for a person what a change does (FR-AGT-136). Every word is one of the host: neither text of the deck nor text of the model gets in, so nothing can make a change look
/// smaller than it is.
/// </summary>
internal static class ImpactSummaryWriter
{
    /// <summary>The most slides that a payload lists.</summary>
    internal const int MaxSlides = 100;

    // A longer list of numbers helps nobody; the payload has the slides.
    private const int MaxNumbers = 20;

    /// <summary>Gives the slides their places in the deck as it is, and orders them: those that are there by their place, new ones last.</summary>
    internal static SlideImpact[] Order(IReadOnlyList<SlideImpact> slides, IReadOnlyList<ElementRef> deck)
    {
        var places = new Dictionary<ElementRef, int>();
        for (int i = 0; i < deck.Count; i++)
        {
            places[deck[i]] = i + 1;
        }

        return
        [
            .. slides
                .Select(slide => slide with { Index = slide.Change != SlideChangeKind.Created && places.TryGetValue(slide.Slide, out int place) ? place : null })
                .OrderBy(slide => slide.Index ?? int.MaxValue),
        ];
    }

    /// <summary>Writes the summary, one sentence for each kind of effect.</summary>
    /// <param name="slides">The slides from <see cref="Order"/>.</param>
    /// <param name="impact">The impact that they are from.</param>
    /// <param name="isOutside">Whether the change asks for something outside the deck.</param>
    /// <param name="brings">Whether it brings links to the outside from another presentation, or nobody can tell that it does not.</param>
    /// <param name="before">What the run has changed before without a question, or <see langword="null"/>.</param>
    internal static string Write(IReadOnlyList<SlideImpact> slides, ChangeImpact impact, bool isOutside = false, bool brings = false, RunImpact? before = null)
    {
        var sentences = new List<string>();
        SlideImpact[] deleted = [.. slides.Where(slide => slide.Change == SlideChangeKind.Deleted)];
        SlideImpact[] changed = [.. slides.Where(slide => slide.Change == SlideChangeKind.Changed)];
        int created = impact.Count(SlideChangeKind.Created);
        if (deleted.Length > 0)
        {
            sentences.Add("Deletes " + Count(deleted.Length, "slide") + Places(deleted) + ".");
        }

        if (created > 0)
        {
            sentences.Add("Adds " + Count(created, "slide") + ".");
        }

        if (changed.Length > 0)
        {
            string[] details =
            [
                .. new[]
                {
                    Detail(changed.Sum(slide => slide.Created), "added"),
                    Detail(changed.Sum(slide => slide.Changed), "changed"),
                    Detail(changed.Sum(slide => slide.Deleted), "deleted"),
                }.OfType<string>(),
            ];
            sentences.Add("Changes " + Count(changed.Length, "slide") + Places(changed) + (details.Length == 0 ? string.Empty : ": " + string.Join(", ", details)) + ".");
        }

        if (impact.IsBeyondSlides)
        {
            sentences.Add("Changes the deck beyond single slides: its masters, layouts, theme, slide size or properties.");
        }

        if (isOutside)
        {
            sentences.Add("Links the deck to an address, a file or a program outside of it.");
        }

        if (brings)
        {
            sentences.Add("Brings links to an address, a file or a program outside of the deck from another presentation, or content that cannot be checked for them.");
        }

        if (sentences.Count == 0)
        {
            sentences.Add("Changes the deck.");
        }

        if (before is { ChangedSlides: > 0 } or { DeletedElements: > 0 })
        {
            string[] earlier =
            [
                .. new[]
                {
                    before.ChangedSlides == 0 ? null : "changed " + Count(before.ChangedSlides, "slide"),
                    before.DeletedElements == 0 ? null : "deleted " + Count(before.DeletedElements, "element"),
                }.OfType<string>(),
            ];
            sentences.Add("Before that, the agent has already " + string.Join(" and ", earlier) + " without a question.");
        }

        return string.Join(' ', sentences);
    }

    private static string? Detail(int count, string what)
    {
        return count == 0 ? null : Count(count, "element") + " " + what;
    }

    private static string Count(int count, string what)
    {
        return count.ToString(CultureInfo.InvariantCulture) + " " + what + (count == 1 ? string.Empty : "s");
    }

    private static string Places(SlideImpact[] slides)
    {
        int[] places = [.. slides.Select(slide => slide.Index).OfType<int>()];
        if (places.Length == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder(places.Length == 1 ? " (number " : " (numbers ");
        _ = text.AppendJoin(", ", places.Take(MaxNumbers).Select(static place => place.ToString(CultureInfo.InvariantCulture)));
        if (places.Length > MaxNumbers)
        {
            _ = text.Append(" and ").Append((places.Length - MaxNumbers).ToString(CultureInfo.InvariantCulture)).Append(" more");
        }

        return text.Append(')').ToString();
    }
}
