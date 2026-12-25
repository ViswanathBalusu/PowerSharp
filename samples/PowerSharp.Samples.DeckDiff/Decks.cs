// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Samples.DeckDiff;

/// <summary>The decks of the sample: a plan, and the versions that two people made of it.</summary>
internal static class Decks
{
    /// <summary>Makes the first version.</summary>
    internal static byte[] Plan()
    {
        using var deck = Presentation.Create();
        foreach ((string title, string text) in new[] { ("Goals", "Grow by ten percent"), ("Costs", "One new office"), ("Next steps", "Decide in May") })
        {
            Slide slide = deck.Slides.Add(deck.Layouts[0]);
            slide.Shapes.Shapes.Clear();
            Add(slide, "Title", title, 40);
            Add(slide, "Text", text, 160);
        }

        return Save(deck);
    }

    /// <summary>Makes a version of a deck.</summary>
    /// <param name="deck">The deck, which stays as it is.</param>
    /// <param name="change">The change.</param>
    internal static byte[] Edit(byte[] deck, Action<Presentation> change)
    {
        using Presentation copy = Load(deck);
        change(copy);
        return Save(copy);
    }

    /// <summary>Gives a shape of a slide another text.</summary>
    internal static void SetText(Slide slide, string name, string text)
    {
        slide.Shapes.Shapes.OfType<AutoShape>().Single(shape => shape.Name == name).TextBody!.SetText(text);
    }

    internal static Presentation Load(byte[] deck)
    {
        return Presentation.Load(new MemoryStream(deck));
    }

    private static void Add(Slide slide, string name, string text, double top)
    {
        slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(60), Length.FromPoints(top), Length.FromPoints(600), Length.FromPoints(80)), text).Name = name;
    }

    private static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }
}
