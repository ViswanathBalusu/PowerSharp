// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.DocumentModel;

/// <summary>The memory that the model keeps, against NFR-DOM-005 (T07.26.03).</summary>
public static class ModelMemoryBenchmarks
{
    /// <summary>Measures what an empty slide keeps.</summary>
    /// <param name="slides">The number of slides that the growth is divided by.</param>
    /// <returns>The result; the bytes are those of one slide.</returns>
    public static BudgetResult EmptySlide(int slides = 2000)
    {
        using var deck = Presentation.Create();
        SlideLayout layout = deck.Masters[0].Layouts.FindByName("Blank")!;
        _ = deck.Slides.Add(layout);
        long before = GC.GetTotalMemory(forceFullCollection: true);
        for (int i = 0; i < slides; i++)
        {
            _ = deck.Slides.Add(layout);
        }

        long held = (GC.GetTotalMemory(forceFullCollection: true) - before) / slides;
        GC.KeepAlive(deck);
        return new BudgetResult("NFR-DOM-005 memory of an empty slide", 0, held, 0, 4 * 1024);
    }

    /// <summary>Measures what a deck of text slides keeps.</summary>
    /// <param name="slides">The number of slides; 500 in the budget.</param>
    /// <returns>The result.</returns>
    public static BudgetResult TextDeck(int slides = 500)
    {
        long before = GC.GetTotalMemory(forceFullCollection: true);
        using var deck = Presentation.Create();
        SlideLayout layout = deck.Masters[0].Layouts.FindByName("Title and Content")!;
        for (int i = 0; i < slides; i++)
        {
            foreach (AutoShape shape in deck.Slides.Add(layout).Shapes.Shapes.OfType<AutoShape>())
            {
                shape.TextBody!.SetText("Revenue grew in every region\nCosts fell by a tenth\nThe plan for the next year");
            }
        }

        long held = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(deck);
        return new BudgetResult("NFR-DOM-005 memory of a text deck", 0, held, 0, 60 * 1024 * 1024);
    }
}
