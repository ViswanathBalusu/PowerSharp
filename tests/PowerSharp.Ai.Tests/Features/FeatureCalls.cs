// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Accessibility;
using PowerSharp.Disclosure;
using PowerSharp.Shapes;

namespace PowerSharp.Ai.Tests.Features;

/// <summary>The features that change a presentation of the caller, each with a deck, answers and what they do, so that a rule for all of them is tested on all of them.</summary>
internal static class FeatureCalls
{
    public const string AltText = "altText";
    public const string Notes = "speakerNotes";
    public const string NotesOverwrite = "speakerNotes over old ones";
    public const string TranslateInPlace = "translate in place";

    /// <summary>Gets the name of every way to change a presentation.</summary>
    public static IReadOnlyList<string> All { get; } = [AltText, Notes, NotesOverwrite, TranslateInPlace];

    /// <summary>Makes a deck on which each of the features has something to do.</summary>
    public static Presentation CreateDeck(string call)
    {
        Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Hello");
        if (call == AltText)
        {
            _ = AltTextDecks.AddPicture(deck.Slides[0]);
        }
        else if (call == NotesOverwrite)
        {
            deck.Slides[0].EnsureNotes().Text = "Old notes";
        }

        return deck;
    }

    /// <summary>Runs a feature with a client that answers as it should.</summary>
    /// <param name="call">One of <see cref="All"/>.</param>
    /// <param name="deck">The deck of <see cref="CreateDeck"/>.</param>
    /// <param name="approval">The handler, or <see langword="null"/>.</param>
    /// <param name="hook">The hook, or <see langword="null"/>.</param>
    /// <param name="dryRun">Whether nothing is to change.</param>
    /// <param name="budget">The budget, or <see langword="null"/> for the usual one.</param>
    /// <param name="clock">The clock, or <see langword="null"/> for that of the system.</param>
    public static async Task<AiFeatureResult> RunAsync(
        string call, Presentation deck, IApprovalHandler? approval = null, IAiDisclosureHook? hook = null, bool dryRun = false, AiBudget? budget = null, TimeProvider? clock = null)
    {
        using ScriptedChatClient client = call switch
        {
            AltText => new ChatScript().Respond("""{"altText":"A red dot","decorative":false,"confidence":1}""").CreateClient(),
            TranslateInPlace => FakeModel.Translator(static text => text.ToUpperInvariant()),
            _ => new ChatScript().Respond("""{"notes":"New notes"}""").CreateClient(),
        };
        return call switch
        {
            AltText => await PresentationAssistant.GenerateAltTextAsync(deck, With(new AltTextOptions { Client = client })),
            TranslateInPlace => await PresentationAssistant.TranslateAsync(deck, "de-DE", With(new TranslateOptions { Client = client, InPlace = true })),
            _ => await PresentationAssistant.GenerateNotesAsync(deck, With(new NotesOptions { Client = client, Overwrite = call == NotesOverwrite })),
        };

        T With<T>(T options)
            where T : AiFeatureOptions
        {
            return options with { Approval = approval, Disclosure = hook, DryRun = dryRun, Budget = budget ?? options.Budget, TimeProvider = clock ?? options.TimeProvider };
        }
    }

    /// <summary>Tells what the features can change, as one text.</summary>
    public static string Describe(Presentation deck)
    {
        return string.Join('\n', deck.Slides.Select(static slide =>
            string.Join('|', slide.Shapes.Shapes.Select(static shape => shape.AltText + "/" + TextOf(shape))) + "#" + slide.Notes?.Text));
    }

    /// <summary>Gets the text of a shape.</summary>
    public static string TextOf(Shape shape)
    {
        return shape is AutoShape { TextBody: { } body } ? string.Join('\n', body.Paragraphs.Select(static paragraph => paragraph.Text)) : string.Empty;
    }
}
