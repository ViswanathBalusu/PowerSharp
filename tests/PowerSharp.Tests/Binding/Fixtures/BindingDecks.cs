// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Binding;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Binding.Fixtures;

/// <summary>Small templates for the tests of binding, and what the tests read of the bound deck.</summary>
internal static class BindingDecks
{
    /// <summary>A PNG image of 1 by 1 pixel.</summary>
    public const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

    /// <summary>The folder of the repository.</summary>
    public static string RepositoryRoot
    {
        get
        {
            string directory = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
            {
                directory = Path.GetDirectoryName(directory) ?? throw new AssertFailedException("The tests do not run inside of the repository.");
            }

            return directory;
        }
    }

    public static Rect2D Box => new(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(200), Length.FromPoints(100));

    /// <summary>Makes a deck of empty slides without placeholders.</summary>
    public static Presentation Create(int slides = 1)
    {
        var deck = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            _ = deck.Slides.Add(deck.Layouts.First(static layout => layout.Name == "Blank"));
        }

        return deck;
    }

    /// <summary>Adds a text box with one paragraph for each text.</summary>
    public static AutoShape AddText(Presentation deck, params string[] paragraphs)
    {
        return AddText(deck.Slides[^1], paragraphs);
    }

    public static AutoShape AddText(Slide slide, params string[] paragraphs)
    {
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box, paragraphs[0]);
        foreach (string text in paragraphs.Skip(1))
        {
            _ = box.TextBody!.AddParagraph(text);
        }

        return box;
    }

    /// <summary>Adds a text box with one paragraph of runs, where a size tells them apart.</summary>
    public static AutoShape AddRuns(Presentation deck, params (string Text, double Size)[] runs)
    {
        AutoShape box = deck.Slides[^1].Shapes.Shapes.AddTextBox(Box, string.Empty);
        Paragraph paragraph = box.TextBody!.Paragraphs[0];
        while (paragraph.Items.Count > 0)
        {
            paragraph.RemoveItemAt(0);
        }

        foreach ((string text, double size) in runs)
        {
            paragraph.AppendRun(text).Properties.Size = Length.FromPoints(size);
        }

        return box;
    }

    /// <summary>Adds a shape that is there only for its marker.</summary>
    public static AutoShape AddMarker(Slide slide, string marker)
    {
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Box);
        box.Name = marker;
        return box;
    }

    public static JsonElement Json(string json)
    {
        return JsonElement.Parse(json);
    }

    /// <summary>Binds the deck itself.</summary>
    public static BindResult Bind(Presentation deck, string json, BindOptions? options = null)
    {
        return deck.Bind(Json(json), (options ?? BindOptions.Default) with { InPlace = true });
    }

    /// <summary>Binds, expects that it fails, and checks that the deck did not change.</summary>
    public static IReadOnlyList<OpError> Fail(Presentation deck, string json, BindOptions? options = null)
    {
        byte[] before = Save(deck);
        BindingException exception = Assert.ThrowsExactly<BindingException>(() => Bind(deck, json, options));
        CollectionAssert.AreEqual(before, Save(deck), "A failed binding changed the deck.");
        return exception.Errors;
    }

    public static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    /// <summary>The paragraphs, separated by a slash; a line break is a backslash.</summary>
    public static string TextOf(TextBody? body)
    {
        return body is null ? string.Empty : string.Join('/', body.Paragraphs.Select(TextOf));
    }

    public static string TextOf(Paragraph paragraph)
    {
        return string.Concat(paragraph.Items.Select(static item => item switch
        {
            Run run => run.Text,
            LineBreak => "\\",
            _ => "#",
        }));
    }

    public static string TextOf(AutoShape shape)
    {
        return TextOf(shape.TextBody);
    }

    /// <summary>The runs of the first paragraph with their sizes.</summary>
    public static string RunsOf(AutoShape shape)
    {
        return string.Join('|', shape.TextBody!.Paragraphs[0].Items.Select(static item => item switch
        {
            Run run => run.Text + ":" + Size(run.Properties),
            LineBreak line => "\\:" + Size(line.Properties),
            _ => "#",
        }));

        static string Size(RunProperties properties)
        {
            return properties.Size is { } size ? size.ToPoints().ToString(CultureInfo.InvariantCulture) : "-";
        }
    }

    /// <summary>The texts of the text boxes of each slide.</summary>
    public static string SlidesOf(Presentation deck)
    {
        return string.Join(" ; ", deck.Slides.Select(static slide => string.Join(',', slide.Shapes.Shapes.OfType<AutoShape>().Select(TextOf))));
    }
}
