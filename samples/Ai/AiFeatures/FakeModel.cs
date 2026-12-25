// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

#pragma warning disable MEAI001 // The speech clients of Microsoft.Extensions.AI are experimental.

namespace AiFeatures;

/// <summary>Stands for a model in tests and in this sample: it answers each kind of question from a list. The name of the JSON Schema tells the kind.</summary>
internal sealed partial class FakeModel : IChatClient
{
    private static readonly Dictionary<string, string> s_german = new(StringComparer.Ordinal)
    {
        ["Plan for the shop"] = "Plan für den Laden",
        ["Sales"] = "Umsatz",
        ["Goals"] = "Ziele",
        ["Open the second shop"] = "Den zweiten Laden eröffnen",
        ["Train four people"] = "Vier Leute ausbilden",
    };

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        string answer = Answer((options?.ResponseFormat as ChatResponseFormatJson)?.SchemaName, messages.Last().Text);
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)) { ModelId = "fake-model" });
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("The features do not stream.");
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }

    /// <summary>Gives the answer to a question.</summary>
    internal static string Answer(string? schema, string question)
    {
        return schema switch
        {
            "deck_outline" => """
                {"title":"Second shop","slides":[
                {"kind":"title","title":"The second shop"},
                {"kind":"bullets","title":"What we need","bullets":[{"text":"A lease"},{"text":"Four people"}],"notes":"The shop opens in May."}]}
                """,
            "deck_fixes" => """{"fixes":[],"operations":[{"op":"replaceText","target":"slide:256","find":"The second shop","replace":"The second shop opens in May"}]}""",
            "alt_text" => """{"altText":"The second shop, seen from the street.","decorative":false,"confidence":0.98}""",
            "speaker_notes" => """{"notes":"We grow, and the second shop opens in May."}""",
            "translation" => Translate(question),
            "summary" => """{"statements":[{"text":"The shop grows to a second place.","refs":["slide:258"]},{"text":"[EMAIL_1] answers questions.","refs":["slide:256"]}]}""",
            "review" => """
                {"findings":[{"ref":"slide:257","refs":[],"severity":"warning","message":"The title does not say what the chart shows.",
                "operations":[{"op":"replaceText","target":"slide:257","find":"Sales","replace":"Sales grow to 5"}]}]}
                """,
            "answer" => """{"found":true,"statements":[{"text":"You train four people.","refs":["slide:258"]}]}""",
            _ => throw new NotSupportedException("The fake model has no answer for " + schema + "."),
        };
    }

    // Gives every segment back with its marks, and with the words that it knows in German.
    private static string Translate(string question)
    {
        IEnumerable<string> segments = Segment().Matches(question).Select(static segment =>
        {
            string text = Run().Replace(segment.Groups["text"].Value, static run => run.Groups["open"].Value + s_german.GetValueOrDefault(run.Groups["text"].Value, run.Groups["text"].Value) + "</r>");
            return string.Create(CultureInfo.InvariantCulture, $$"""{"id":{{segment.Groups["id"].Value}},"text":"{{JsonEncodedText.Encode(text)}}"}""");
        });
        return "{\"segments\":[" + string.Join(',', segments) + "]}";
    }

    [GeneratedRegex("^(?:<document_content>)?(?<id>[0-9]+): (?<text>.*?)(?:</document_content>)?$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Segment();

    [GeneratedRegex("(?<open><r id=\"[0-9]+\">)(?<text>.*?)</r>", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Run();
}

/// <summary>Makes a vector of a text by counting its words, which is enough to find the chunk that shares words with a question.</summary>
internal sealed class FakeEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
{
    private const int Dimensions = 32;

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(values.Select(static value => new Embedding<float>(VectorOf(value)))));
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }

    internal static float[] VectorOf(string text)
    {
        float[] vector = new float[Dimensions];
        foreach (string word in text.ToUpperInvariant().Split([' ', '\n', '?', '.', '#'], StringSplitOptions.RemoveEmptyEntries))
        {
            vector[word.Sum(static c => c) % Dimensions]++;
        }

        return vector;
    }
}

/// <summary>Hears the same sentence in every recording.</summary>
internal sealed class FakeSpeech : ISpeechToTextClient
{
    internal const string Sentence = "Welcome to the second shop.";

    public Task<SpeechToTextResponse> GetTextAsync(Stream audioSpeechStream, SpeechToTextOptions? options = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("Captions need the times, which come with the stream.");
    }

    public async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
        Stream audioSpeechStream, SpeechToTextOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        yield return new SpeechToTextResponseUpdate(Sentence) { Kind = SpeechToTextResponseUpdateKind.TextUpdated, StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromSeconds(2.5) };
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}
