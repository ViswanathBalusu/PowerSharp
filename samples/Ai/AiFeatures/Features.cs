// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;
using PowerSharp;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Ai;
using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;

#pragma warning disable MEAI001, PSEXP001 // The speech clients of Microsoft.Extensions.AI are experimental, and so are the captions made with them.

namespace AiFeatures;

/// <summary>Every feature once. The code does not know which client it has.</summary>
internal static class Features
{
    private const string Outline = """
        {
          "title": "Plan for the shop",
          "slides": [
            { "kind": "title", "title": "Plan for the shop", "subtitle": "Questions to office@example.org" },
            { "kind": "chart", "title": "Sales", "chart": { "type": "clusteredColumn", "categories": ["2026", "2028"], "series": [{ "name": "Sales", "values": [3, 5] }] } },
            { "kind": "bullets", "title": "Goals", "bullets": [{ "text": "Open the second shop" }, { "text": "Train four people" }] }
          ]
        }
        """;

    private static readonly byte[] s_picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    internal static async Task ShowAsync(string name, IChatClient client, IEmbeddingGenerator<string, Embedding<float>> generator, ISpeechToTextClient speech)
    {
        Console.WriteLine("== " + name);
        await GenerateDeckAsync(client);

        using Presentation deck = DeckBuilder.Build(DeckOutline.FromJson(Outline), new BuildOptions { Layout = RenderingLayoutServices.Default }).Presentation!;

        await DescribePicturesAsync(deck, client);
        await PreviewNotesAsync(deck, client);
        await WriteNotesAsync(deck, client);
        await TranslateAsync(deck, client);
        await SummarizeAsync(deck, client);
        await ReviewAsync(deck, client);
        await AskAsync(deck, client, generator);
        await EmbedAsync(deck, generator);
        await StopAtTheBudgetAsync(deck, client);
        await CaptionAsync(deck, speech);
    }

    private static async Task GenerateDeckAsync(IChatClient client)
    {
        var options = new GenerateOptions
        {
            Client = client,
            Density = ContentDensity.Brief,
            ApproveOutline = static (outline, cancellationToken) =>
            {
                Print($"outline: {string.Join(", ", outline.Slides.Select(static slide => slide.Title))}");
                return ValueTask.FromResult(OutlineDecision.Approved);
            },
        };
        GenerationSource[] sources = [new("The second shop opens in May.") { Name = "report.md" }];
        GenerationResult made = await PresentationAssistant.GenerateAsync("A short plan for our second shop", sources, template: null, options);
        using Presentation plan = made.Presentation;
        Print($"generated: {plan.Slides.Count} slides, {made.ReviewRounds} review, the first title is now {plan.Slides[0].GetTitle()}");
    }

    private static async Task DescribePicturesAsync(Presentation deck, IChatClient client)
    {
        // The builder describes a chart from its numbers. What a picture shows, only a model or a person can say.
        _ = deck.Slides[2].Shapes.Shapes.AddPicture(deck.Images.Add(s_picture).Reference, new Rect2D(Length.FromInches(8), Length.FromInches(5), Length.FromInches(1), Length.FromInches(1)));
        AltTextResult texts = await PresentationAssistant.GenerateAltTextAsync(deck, new AltTextOptions { Client = client, MaxLength = 120 });
        foreach (AiChangeRecord change in texts.Changes)
        {
            Print($"alternative text: {change.Kind} by {change.ModelId}");
        }
    }

    private static async Task PreviewNotesAsync(Presentation deck, IChatClient client)
    {
        NotesResult preview = await PresentationAssistant.GenerateNotesAsync(deck, new NotesOptions { Client = client, DryRun = true });
        Print($"preview: {preview.Changes.Count} notes would be written, {deck.Slides.Count(static slide => slide.Notes is not null)} are");
    }

    private static async Task WriteNotesAsync(Presentation deck, IChatClient client)
    {
        var options = new NotesOptions
        {
            Client = client,
            TargetWords = 60,
            Sources = ["The second shop opens in May."],
            Approval = new AskThePerson(),
            Disclosure = new ProvenanceDisclosureHook(),
        };
        NotesResult notes = await PresentationAssistant.GenerateNotesAsync(deck, options);
        Print($"notes: {notes.Written.Count} written, {notes.Skipped.Count} left out");
    }

    private static async Task TranslateAsync(Presentation deck, IChatClient client)
    {
        TranslationResult german = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });
        using Presentation translated = german.Presentation;
        Print($"translation: {deck.Slides[2].GetTitle()} is {translated.Slides[2].GetTitle()}, {german.NotTranslated.Count} elements are not translated");
    }

    private static async Task SummarizeAsync(Presentation deck, IChatClient client)
    {
        var options = new SummaryOptions { Client = client, MaxStatements = 3, Redactor = new PatternRedactor() };
        SummaryResult summary = await PresentationAssistant.SummarizeAsync(deck, options);
        foreach (CitedStatement statement in summary.Statements)
        {
            Print($"summary: {statement.Text} [{string.Join(", ", statement.Citations)}]");
        }
    }

    private static async Task ReviewAsync(Presentation deck, IChatClient client)
    {
        ReviewResult review = await PresentationAssistant.ReviewAsync(deck, new ReviewOptions { Client = client, MaxFindings = 5 });
        foreach (ReviewFinding finding in review.Findings.Where(static finding => finding.RuleId is null))
        {
            Print($"review: {finding.Severity}: {finding.Message} ({finding.SuggestedOperations.Count} operation to solve it)");
        }
    }

    private static async Task AskAsync(Presentation deck, IChatClient client, IEmbeddingGenerator<string, Embedding<float>> generator)
    {
        var options = new AskOptions { Client = client, EmbeddingGenerator = generator, Profile = AiPromptProfile.Compact };
        AnswerResult answer = await PresentationAssistant.AskAsync(deck, "How many people do we train?", options);
        Print($"answer: {(answer.IsFound ? answer.Text : "The deck does not say.")}");
    }

    private static async Task EmbedAsync(Presentation deck, IEmbeddingGenerator<string, Embedding<float>> generator)
    {
        IReadOnlyList<EmbeddedChunk> chunks = await PresentationAssistant.EmbedChunksAsync(deck, generator, new EmbedChunksOptions { Normalize = true });
        Print($"embeddings: {chunks.Count} chunks of {chunks[0].Vector.Length} dimensions");
    }

    private static async Task StopAtTheBudgetAsync(Presentation deck, IChatClient client)
    {
        var options = new NotesOptions { Client = client, Overwrite = true, Budget = new AiBudget { MaxCalls = 1, MaxDuration = TimeSpan.FromMinutes(1) } };
        try
        {
            _ = await PresentationAssistant.GenerateNotesAsync(deck, options);
        }
        catch (PowerSharpAiException exception) when (exception.Cause == AiFailureCause.Budget)
        {
            int written = exception.PartialResult is NotesResult partial ? partial.Written.Count : 0;
            Print($"stopped at the limit {exception.Usage.ExceededLimit} after {exception.Usage.Calls} call, {written} slide has notes");
        }
    }

    private static async Task CaptionAsync(Presentation deck, ISpeechToTextClient speech)
    {
        byte[] recording = [1, 2, 3];
        VideoFrame video = deck.Slides[2].Shapes.Shapes.AddVideo(recording, new Rect2D(Length.Zero, Length.Zero, Length.FromInches(2), Length.FromInches(1)), "video/mp4");
        CaptionTrack track = await video.Captions.GenerateAsync(new SpeechCaptionGenerator(speech), new CaptionGenerationRequest { Label = "English", Language = "en-US" });
        Print($"captions: {track.Label} ({track.Language})");
    }

    private static void Print(FormattableString text)
    {
        Console.WriteLine(text.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>Asks before a feature changes the deck. A program with a window shows the request there; this one agrees.</summary>
internal sealed class AskThePerson : IApprovalHandler
{
    public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
    {
        Console.WriteLine("approval: " + request.Tool + ": " + request.Summary);
        return ValueTask.FromResult(ApprovalDecision.Approved);
    }
}
