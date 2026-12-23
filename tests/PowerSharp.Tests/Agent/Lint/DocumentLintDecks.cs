// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>Decks of the default template for the tests of the rules PSL0701 to PSL0712.</summary>
internal static class DocumentLintDecks
{
    public static Presentation Deck(int slides = 1, int layout = 1)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[layout]);
        }

        return presentation;
    }

    public static void Title(Slide slide, string text)
    {
        Shape title = slide.Shapes.Descendants().First(static shape => shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle);
        ((AutoShape)title).EnsureTextBody().SetText(text);
    }

    public static AutoShape Box(Slide slide, string text)
    {
        return slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(100), Length.FromPoints(50)), text);
    }
}
