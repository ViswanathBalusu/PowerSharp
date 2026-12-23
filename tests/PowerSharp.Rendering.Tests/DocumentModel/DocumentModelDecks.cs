// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.DocumentModel;

/// <summary>The decks of the visual tests of the document model (T07.25.01 to 03).</summary>
internal static class DocumentModelDecks
{
    public static AutoShape Box(ShapeTree tree, double x, double y, double width, double height, byte red, byte green, byte blue)
    {
        AutoShape shape = tree.Shapes.AddAutoShape(
            PresetShape.Rectangle, new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height)));
        shape.Style = null;
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(red, green, blue));
        return shape;
    }

    // Master, layout and slide each draw one box; two layouts and two slides of each give the four combinations of ShowMasterShapes.
    public static Presentation Layering()
    {
        var deck = Presentation.Create();
        SlideMaster master = deck.Masters[0];
        _ = Box(master.Shapes, 40, 40, 200, 100, 200, 0, 0);
        SlideLayout[] layouts = [master.Layouts.FindByName("Blank")!, master.Layouts.FindByName("Title Only")!];
        for (int i = 0; i < layouts.Length; i++)
        {
            layouts[i].ShowMasterShapes = i == 0;
            _ = Box(layouts[i].Shapes, 280, 40, 200, 100, 0, 150, 0);
            foreach (bool show in (bool[])[true, false])
            {
                Slide slide = deck.Slides.Add(layouts[i]);
                slide.ShowMasterShapes = show;
                _ = Box(slide.Shapes, 520, 40, 200, 100, 0, 0, 200);
            }
        }

        return deck;
    }

    public static Presentation HeaderFooter()
    {
        var deck = Presentation.Create();
        SlideLayout layout = deck.Masters[0].Layouts.FindByName("Title and Content")!;
        foreach (int which in (int[])[0, 1, 2, 3])
        {
            Slide slide = deck.Slides.Add(layout);
            if (which is 0 or 3)
            {
                slide.HeaderFooter.SetSlideNumberVisible(true);
            }

            if (which is 1 or 3)
            {
                slide.HeaderFooter.SetFooterVisible(true);
                slide.HeaderFooter.FooterText = "Confidential";
            }

            if (which is 2 or 3)
            {
                slide.HeaderFooter.SetDateTimeVisible(true);
                slide.HeaderFooter.DateTime = DateTimeItem.Fixed("15 January 2026");
            }
        }

        return deck;
    }

    // Boxes in the corners and the middle of the slide and one with text, so that position, size and text size all show.
    public static Presentation Sized(SlideSizePreset preset)
    {
        var deck = Presentation.Create();
        deck.SetSlideSize(SlideSize.FromPreset(preset));
        double width = deck.SlideSize.Width.ToPoints();
        double height = deck.SlideSize.Height.ToPoints();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts.FindByName("Blank")!);
        _ = Box(slide.Shapes, 0, 0, 100, 80, 200, 0, 0);
        _ = Box(slide.Shapes, width - 100, 0, 100, 80, 0, 150, 0);
        _ = Box(slide.Shapes, 0, height - 80, 100, 80, 0, 0, 200);
        _ = Box(slide.Shapes, width - 100, height - 80, 100, 80, 150, 0, 150);
        AutoShape middle = Box(slide.Shapes, (width / 2) - 150, (height / 2) - 60, 300, 120, 250, 220, 120);
        middle.TextBody!.SetText("Scaled with the slide");
        return deck;
    }
}
