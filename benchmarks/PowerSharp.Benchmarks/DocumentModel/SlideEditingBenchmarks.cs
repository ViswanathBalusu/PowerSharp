// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Benchmarks.DocumentModel;

/// <summary>Slide creation against NFR-DOM-001 and single moves and removals in a large deck against NFR-DOM-004 (T07.26.01).</summary>
public static class SlideEditingBenchmarks
{
    /// <summary>Creates a presentation and adds slides from a layout with three placeholders.</summary>
    /// <param name="slides">The number of slides; 1000 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Create(int slides = 1000, int runs = 5)
    {
        (double time, long bytes) = BudgetResult.Best(
            runs,
            static () => 0,
            _ =>
            {
                using Presentation deck = Deck(slides);
            });
        return new BudgetResult("NFR-DOM-001 create a presentation and add slides", time, bytes, 300, 150 * 1024 * 1024);
    }

    /// <summary>Moves one slide from the front to the end of a large deck with sections.</summary>
    /// <param name="slides">The number of slides; 10000 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Move(int slides = 10_000, int runs = 20)
    {
        using Presentation deck = Deck(slides);
        AddSections(deck);
        (double time, long bytes) = BudgetResult.Best(runs, () => deck, static target => target.Slides.Move(target.Slides[1], target.Slides.Count - 1), dispose: false);
        return new BudgetResult("NFR-DOM-004 move one slide", time, bytes, 1, 0);
    }

    /// <summary>Removes one slide from the middle of a large deck with sections.</summary>
    /// <param name="slides">The number of slides; 10000 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Remove(int slides = 10_000, int runs = 20)
    {
        using Presentation deck = Deck(slides);
        AddSections(deck);
        (double time, long bytes) = BudgetResult.Best(runs, () => deck, static target => target.Slides.RemoveAt(target.Slides.Count / 2), dispose: false);
        return new BudgetResult("NFR-DOM-004 remove one slide", time, bytes, 1, 0);
    }

    internal static Presentation Deck(int slides)
    {
        var deck = Presentation.Create();
        SlideLayout layout = deck.Masters[0].Layouts.FindByName("Two Content")!;
        for (int i = 0; i < slides; i++)
        {
            _ = deck.Slides.Add(layout);
        }

        return deck;
    }

    private static void AddSections(Presentation deck)
    {
        for (int i = 0; i < 4; i++)
        {
            _ = deck.Sections.Add("Section", deck.Slides[i * (deck.Slides.Count / 4)]);
        }
    }
}
