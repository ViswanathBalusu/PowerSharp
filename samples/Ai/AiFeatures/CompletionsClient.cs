// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

#pragma warning disable MEAI001 // The speech clients of Microsoft.Extensions.AI are experimental.

namespace AiFeatures;

/// <summary>
/// A real client for servers with the chat completions interface over HTTP, which many servers for local models have. Most providers have a package with an
/// <see cref="IChatClient"/>; take that one when there is one. This class shows how little a client has to do.
/// </summary>
/// <param name="http">The HTTP client, with the address of the server and, when the server wants one, the header with the key.</param>
/// <param name="model">The model.</param>
internal sealed class CompletionsClient(HttpClient http, string model) : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var request = new JsonObject
        {
            ["model"] = options?.ModelId ?? model,
            ["messages"] = new JsonArray([.. messages.Select(static message => new JsonObject
            {
                ["role"] = message.Role.Value,
                ["content"] = new JsonArray([.. message.Contents.Select(PartOf)]),
            })]),
        };
        if (options?.Seed is { } seed)
        {
            request["seed"] = seed;
        }

        if (options?.ResponseFormat is ChatResponseFormatJson { Schema: { } schema } format)
        {
            request["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = format.SchemaName, ["schema"] = JsonNode.Parse(schema.GetRawText()) },
            };
        }

        JsonNode answer = await Json.PostAsync(http, "chat/completions", request, cancellationToken).ConfigureAwait(false);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, (string?)answer["choices"]![0]!["message"]!["content"]))
        {
            ModelId = (string?)answer["model"],
            Usage = new UsageDetails { InputTokenCount = (long?)answer["usage"]?["prompt_tokens"], OutputTokenCount = (long?)answer["usage"]?["completion_tokens"] },
        };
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

    private static JsonObject PartOf(AIContent content)
    {
        return content switch
        {
            TextContent text => new JsonObject { ["type"] = "text", ["text"] = text.Text },
            DataContent image => new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = image.Uri } },
            _ => throw new NotSupportedException("The features send texts and images."),
        };
    }
}

/// <summary>A real embedding generator for the same servers.</summary>
/// <param name="http">The HTTP client.</param>
/// <param name="model">The model.</param>
internal sealed class EmbeddingsClient(HttpClient http, string model) : IEmbeddingGenerator<string, Embedding<float>>
{
    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var request = new JsonObject { ["model"] = options?.ModelId ?? model, ["input"] = new JsonArray([.. values.Select(static value => JsonValue.Create(value))]) };
        JsonNode answer = await Json.PostAsync(http, "embeddings", request, cancellationToken).ConfigureAwait(false);
        return new GeneratedEmbeddings<Embedding<float>>(
            answer["data"]!.AsArray().OrderBy(static item => (int)item!["index"]!).Select(static item => new Embedding<float>(item!["embedding"]!.AsArray().Select(static value => (float)value!).ToArray())));
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}

/// <summary>A real speech-to-text client for the same servers. It asks for the segments, because captions need their times.</summary>
/// <param name="http">The HTTP client.</param>
/// <param name="model">The model.</param>
internal sealed class SpeechClient(HttpClient http, string model) : ISpeechToTextClient
{
    public Task<SpeechToTextResponse> GetTextAsync(Stream audioSpeechStream, SpeechToTextOptions? options = null, CancellationToken cancellationToken = default)
    {
        throw new NotSupportedException("Captions need the times, which come with the stream.");
    }

    public async IAsyncEnumerable<SpeechToTextResponseUpdate> GetStreamingTextAsync(
        Stream audioSpeechStream, SpeechToTextOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent
        {
            { new StreamContent(audioSpeechStream), "file", "recording.mp4" },
            { new StringContent(options?.ModelId ?? model), "model" },
            { new StringContent("verbose_json"), "response_format" },
        };
        if (options?.SpeechLanguage is { } language)
        {
            // These servers want the language alone, "en" and not "en-US".
            form.Add(new StringContent(language.Split('-')[0]), "language");
        }

        JsonNode answer = await Json.SendAsync(http, "audio/transcriptions", form, cancellationToken).ConfigureAwait(false);
        foreach (JsonNode? segment in answer["segments"]!.AsArray())
        {
            yield return new SpeechToTextResponseUpdate((string?)segment!["text"])
            {
                Kind = SpeechToTextResponseUpdateKind.TextUpdated,
                StartTime = TimeSpan.FromSeconds((double)segment["start"]!),
                EndTime = TimeSpan.FromSeconds((double)segment["end"]!),
            };
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}

/// <summary>Sends requests and reads JSON.</summary>
internal static class Json
{
    internal static async Task<JsonNode> PostAsync(HttpClient http, string path, JsonObject request, CancellationToken cancellationToken)
    {
        using var content = new StringContent(request.ToJsonString(), Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        return await SendAsync(http, path, content, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<JsonNode> SendAsync(HttpClient http, string path, HttpContent content, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await http.PostAsync(new Uri(path, UriKind.Relative), content, cancellationToken).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return (await JsonNode.ParseAsync(body, cancellationToken: cancellationToken).ConfigureAwait(false))!;
    }
}
