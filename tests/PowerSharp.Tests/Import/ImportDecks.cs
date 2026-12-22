// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Import;

/// <summary>Decks for the tests of copied slides.</summary>
internal static class ImportDecks
{
    internal static readonly byte[] Png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
    ];

    internal static readonly DateTimeOffset Written = new(2020, 2, 3, 4, 5, 6, TimeSpan.Zero);

    /// <summary>
    /// Three slides on "Title and Content". The first has a title, a picture, notes, a comment with a reply, a tag, customer data, a transition with sound, and links to the second and the third slide.
    /// </summary>
    internal static Presentation Create(CreateOptions? options = null)
    {
        var deck = Presentation.Create(options);
        SlideLayout layout = deck.Masters[0].Layouts.FindByName("Title and Content")!;
        while (deck.Slides.Count > 0)
        {
            deck.Slides.RemoveAt(0);
        }

        for (int i = 0; i < 3; i++)
        {
            Slide slide = deck.Slides.Add(layout);
            SetText(slide, 0, "Slide " + (char)('A' + i));
            SetText(slide, 1, "Body " + (char)('A' + i));
        }

        Slide first = deck.Slides[0];
        ImageReference image = deck.Images.Add(new MemoryStream(Png)).Reference;
        _ = first.Shapes.Shapes.AddPicture(image, Box(1));
        AutoShape second = first.Shapes.Shapes.AddTextBox(Box(2), "to second");
        second.TextBody!.Paragraphs[0].Items.OfType<Run>().Single().Properties.ClickHyperlink = Hyperlink.ToSlide(deck.Slides[1]);
        first.Shapes.Shapes.AddTextBox(Box(3), "to third").ClickAction = Hyperlink.ToSlide(deck.Slides[2]);
        first.EnsureNotes().Text = "Notes of A";
        Comment comment = first.Comments.Add(deck.CommentAuthors.Add("Ada", "AL"), "Look", new CommentOptions { Created = Written });
        _ = comment.AddReply(deck.CommentAuthors.Add("Bob", "B"), "Done", Written.AddHours(1));
        first.CustomData.Tags.Add("KIND", "opening");
        first.CustomData.AddPart(deck.CustomXmlParts.Add(new Guid("11111111-2222-3333-4444-555555555555"), "<data>1</data>"));
        SlideTransition transition = first.GetOrCreateTransition();
        transition.Set(TransitionKind.Fade);
        transition.Sound = new StartTransitionSound(deck.Media.Add(AnimationDeck.Wave).Data, "chime.wav");
        first.Hidden = true;
        return deck;
    }

    internal static void SetText(Slide slide, int placeholder, string text)
    {
        var shape = (AutoShape)slide.Shapes.Shapes.Where(static candidate => candidate.Placeholder is not null).ElementAt(placeholder);
        shape.TextBody!.SetText(text);
    }

    internal static string TitleOf(Slide slide)
    {
        return slide.GetTitle() ?? string.Empty;
    }

    internal static string[] Titles(Presentation deck)
    {
        return [.. deck.Slides.Select(TitleOf)];
    }

    internal static Hyperlink RunLink(Slide slide)
    {
        return ((AutoShape)slide.Shapes.Shapes.Single(static shape => (shape as AutoShape)?.TextBody?.GetPlainText() == "to second")).TextBody!.Paragraphs[0].Items.OfType<Run>().Single().Properties.ClickHyperlink!;
    }

    internal static Hyperlink ShapeLink(Slide slide)
    {
        return slide.Shapes.Shapes.Single(static shape => (shape as AutoShape)?.TextBody?.GetPlainText() == "to third").ClickAction!;
    }

    internal static Rect2D Box(int inches)
    {
        return new Rect2D(Length.FromInches(inches), Length.FromInches(1), Length.FromInches(1), Length.FromInches(1));
    }

    internal static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    internal static Presentation Reload(Presentation deck)
    {
        return Presentation.Load(Save(deck));
    }

    internal static PresentationHistory History(Presentation deck)
    {
        return deck.EnableHistory(HistoryOptions.Default);
    }
}
