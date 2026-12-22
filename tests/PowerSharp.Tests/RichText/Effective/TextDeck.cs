// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Text;
using PowerSharp.Tests.Shapes;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>A slide on a layout on a master, with a title, body, other, notes and default text style that the text chain finds, for the tests of S11.03.</summary>
internal sealed class TextDeck
{
    private readonly ShapeDeck _deck = new();

    public TextDeck()
    {
        _deck.Slide.Layout = _deck.Layout;
        Presentation.TextStyles = new Styles(this);
    }

    public Presentation Presentation => _deck.Presentation;

    public SlideMaster Master => _deck.Master;

    public SlideLayout Layout => _deck.Layout;

    public Slide Slide => _deck.Slide;

    public MasterTextStyles MasterStyles { get; } = new();

    public ListStyle NotesStyle { get; } = new();

    public ListStyle DefaultStyle { get; } = new();

    public static AutoShape Add(SlideBase page, PlaceholderType? placeholder = null, string text = "abc")
    {
        AutoShape shape = ShapeDeck.Add(page, new AutoShape(), placeholder);
        shape.EnsureTextBody().Paragraphs[0].AppendRun(text);
        return shape;
    }

    /// <summary>A body placeholder on the slide, its layout and its master.</summary>
    public (AutoShape Slide, AutoShape Layout, AutoShape Master) AddPlaceholders(PlaceholderType type = PlaceholderType.Body)
    {
        AutoShape master = Add(Master, type);
        AutoShape layout = Add(Layout, type);
        return (Add(Slide, type), layout, master);
    }

    public static Run RunOf(AutoShape shape)
    {
        return (Run)shape.TextBody!.Paragraphs[0].Items[0];
    }

    public static Length Points(double points)
    {
        return Length.FromPoints(points);
    }

    public static ColorSpec Rgb(byte red)
    {
        return ColorSpec.FromSrgb(red, 0, 0);
    }

    public static void SetFill(RunProperties properties, string xml)
    {
        using var harness = new TextReadHarness("<a:rPr>" + xml + "</a:rPr>");
        _ = RunPropertiesReader.Read(harness.Context, harness.Reader, properties, HyperlinkTargets.None, harness.Recorder);
        harness.Finish();
    }

    public static string Solid(string rgb)
    {
        return "<a:solidFill><a:srgbClr val=\"" + rgb + "\"/></a:solidFill>";
    }

    private sealed class Styles(TextDeck deck) : ITextStyleSource
    {
        public MasterTextStyles? GetMasterTextStyles(SlideMaster master)
        {
            return ReferenceEquals(master, deck.Master) ? deck.MasterStyles : null;
        }

        public ListStyle? GetNotesTextStyle(NotesMaster master)
        {
            return deck.NotesStyle;
        }

        public ListStyle? GetDefaultTextStyle(Presentation presentation)
        {
            return deck.DefaultStyle;
        }
    }
}
