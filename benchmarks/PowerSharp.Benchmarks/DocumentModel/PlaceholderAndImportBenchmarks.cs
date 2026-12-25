// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Benchmarks.DocumentModel;

/// <summary>Placeholder chains against NFR-DOM-002, clones and imports against NFR-DOM-003 (T07.26.02).</summary>
public static class PlaceholderAndImportBenchmarks
{
    /// <summary>Resolves the chain of every placeholder of a deck that nobody has asked before.</summary>
    /// <param name="slides">The number of slides; 500 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Chains(int slides = 500, int runs = 5)
    {
        (double time, long bytes) = BudgetResult.Best(
            runs,
            () => SlideEditingBenchmarks.Deck(slides),
            ResolveChains);
        return new BudgetResult("NFR-DOM-002 resolve the chains of the slides", time, bytes, 20, 0);
    }

    /// <summary>Asks every shape of every slide for its placeholder chain.</summary>
    /// <param name="deck">The deck.</param>
    public static void ResolveChains(Presentation deck)
    {
        System.ArgumentNullException.ThrowIfNull(deck);
        foreach (Slide slide in deck.Slides)
        {
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                _ = shape.GetPlaceholderChain();
            }
        }
    }

    /// <summary>Clones a slide of many shapes within its presentation.</summary>
    /// <param name="shapes">The number of shapes; 50 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Clone(int shapes = 50, int runs = 20)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts.FindByName("Blank")!);
        for (int i = 0; i < shapes; i++)
        {
            _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10 + i), Length.FromPoints(10 + i), Length.FromPoints(100), Length.FromPoints(40)), "Box");
        }

        (double time, long bytes) = BudgetResult.Best(runs, () => deck, _ => deck.Slides.AddClone(slide), dispose: false);
        return new BudgetResult("NFR-DOM-003 clone a slide", time, bytes, 1, 0);
    }

    /// <summary>Imports slides that share one master into another presentation.</summary>
    /// <param name="slides">The number of slides; 100 in the budget.</param>
    /// <param name="runs">The number of counted runs.</param>
    /// <returns>The result.</returns>
    public static BudgetResult Import(int slides = 100, int runs = 5)
    {
        using Presentation source = SlideEditingBenchmarks.Deck(slides);
        Slide[] wanted = source.Slides.ToArray();
        (double time, long bytes) = BudgetResult.Best(runs, static () => Presentation.Create(), target => target.Importer.ImportSlides(source, wanted, 0));
        return new BudgetResult("NFR-DOM-003 import slides of another presentation", time, bytes, 150, 0);
    }
}
