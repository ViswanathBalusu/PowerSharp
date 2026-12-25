// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace AiFeatures;

/// <summary>Takes the place of the network under the real client: it reads the HTTP requests and has the fake model answer them, so that the sample runs everywhere.</summary>
internal sealed class InProcessServer : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        JsonObject answer = request.RequestUri!.AbsolutePath switch
        {
            "/v1/chat/completions" => Complete(JsonNode.Parse(body)!),
            "/v1/embeddings" => Embed(JsonNode.Parse(body)!),
            "/v1/audio/transcriptions" => new JsonObject { ["segments"] = new JsonArray(new JsonObject { ["start"] = 0, ["end"] = 2.5, ["text"] = FakeSpeech.Sentence }) },
            _ => throw new NotSupportedException("The server does not know " + request.RequestUri + "."),
        };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private static JsonObject Complete(JsonNode body)
    {
        string question = string.Concat(body["messages"]!.AsArray()[^1]!["content"]!.AsArray().Select(static part => (string?)part!["text"]));
        string text = FakeModel.Answer((string?)body["response_format"]!["json_schema"]!["name"], question);
        return new JsonObject
        {
            ["model"] = (string?)body["model"],
            ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = text } }),
            ["usage"] = new JsonObject { ["prompt_tokens"] = question.Length / 4, ["completion_tokens"] = text.Length / 4 },
        };
    }

    private static JsonObject Embed(JsonNode body)
    {
        return new JsonObject
        {
            ["data"] = new JsonArray([.. body["input"]!.AsArray().Select(static (value, i) => new JsonObject
            {
                ["index"] = i,
                ["embedding"] = new JsonArray([.. FakeEmbeddings.VectorOf((string)value!).Select(static number => JsonValue.Create(number))]),
            })]),
        };
    }
}
