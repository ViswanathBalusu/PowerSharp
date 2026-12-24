// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Conversion.Tests.Merging;

/// <summary>Small decks for the merge tests, the same on every run.</summary>
internal static class MergeDecks
{
    internal const long BoxX = 1_000_000;
    internal const long BoxY = 500_000;
    internal const long BoxWidth = 2_000_000;
    internal const long BoxHeight = 800_000;

    /// <summary>A deck whose slides have one text box each, <c>{name} 1</c> and so on.</summary>
    internal static Presentation Deck(string name, int slides, SlideSizePreset? size = null)
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid(name.Length, 1, 2, [3, 4, 5, 6, 7, 8, 9, (byte)name[0]]) });
        if (size is { } preset)
        {
            presentation.SetSlideSize(SlideSize.FromPreset(preset));
        }

        SlideLayout blank = presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank);
        while (presentation.Slides.Count > 0)
        {
            presentation.Slides.RemoveAt(0);
        }

        for (int i = 1; i <= slides; i++)
        {
            Slide slide = presentation.Slides.Add(blank);
            _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(new Length(BoxX), new Length(BoxY), new Length(BoxWidth), new Length(BoxHeight)), FormattableString.Invariant($"{name} {i}"));
        }

        return presentation;
    }

    /// <summary>Gives a deck a master that no other deck has.</summary>
    internal static Presentation WithOwnMaster(this Presentation presentation, string name)
    {
        _ = presentation.Masters[0].Shapes.Shapes.AddTextBox(new Rect2D(new Length(0), new Length(0), new Length(900_000), new Length(300_000)), name);
        return presentation;
    }

    internal static byte[] Save(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    internal static string[] Texts(Presentation presentation)
    {
        return [.. PresentationText.Extract(presentation, new TextExtractionOptions(IncludeMasterText: false, IncludeLayoutText: false)).Slides.Select(static slide => slide.Text)];
    }
}
