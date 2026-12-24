// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentServer.Models;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Models;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-359")]
[Requirement("FR-AGT-004")]
public sealed class OpenAiCompatibleChatClientTests
{
    private const string Key = "CANARY-key";
    private const string Done = "data: [DONE]\n\n";

    [TestMethod]
    [DataRow("\n", 1 << 20)]
    [DataRow("\r\n", 1 << 20)]
    [DataRow("\n", 1)]
    [DataRow("\n", 7)]
    public async Task Text_ArrivesPieceByPiece(string newLine, int chunk)
    {
        string stream = ": comment\n\n" + Event("""{"id":"r1","model":"m-1","choices":[{"index":0,"delta":{"role":"assistant","content":"Grö"}}]}""")
            + Event("""{"id":"r1","choices":[{"index":0,"delta":{"content":"ße"}}]}""")
            + Event("""{"id":"r1","choices":[{"index":0,"delta":{},"finish_reason":"stop"}]}""")
            + Event("""{"id":"r1","choices":[],"usage":{"prompt_tokens":5,"completion_tokens":2,"total_tokens":7}}""") + Done;
        using OpenAiCompatibleChatClient client = Client(stream.Replace("\n", newLine, StringComparison.Ordinal), chunk);
        List<ChatResponseUpdate> updates = await client.GetStreamingResponseAsync([new(ChatRole.User, "Hi")]).ToListAsync();
        CollectionAssert.AreEqual((string[])["Grö", "ße"], updates.Select(update => update.Text).Where(text => text.Length > 0).ToArray());
        var response = updates.ToChatResponse();
        Assert.AreEqual(ChatFinishReason.Stop, response.FinishReason);
        Assert.AreEqual(7, response.Usage?.TotalTokenCount);
    }

    [TestMethod]
    public async Task ToolCalls_SplitAcrossChunks_ArePutTogether()
    {
        string stream = Event("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"a","type":"function","function":{"name":"one","arguments":""}}]}}]}""")
            + Event("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"x\":"}},{"index":1,"id":"b","function":{"name":"two","arguments":"{}"}}]}}]}""")
            + Event("""{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"[1,2]}"}}]}}]}""")
            + Event("""{"choices":[{"index":0,"delta":{},"finish_reason":"tool_calls"}]}""") + Done;
        using OpenAiCompatibleChatClient client = Client(stream, 5);
        FunctionCallContent[] calls = [.. (await client.GetResponseAsync([new(ChatRole.User, "Hi")])).Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>()];
        CollectionAssert.AreEqual((string[])["a one", "b two"], calls.Select(call => call.CallId + " " + call.Name).ToArray());
        Assert.AreEqual("[1,2]", ((JsonElement)calls[0].Arguments!["x"]!).GetRawText());
        Assert.IsEmpty(calls[1].Arguments!);
    }

    [TestMethod]
    [DataRow("{\\\"x\\\":")]
    [DataRow("[1]")]
    [DataRow("7")]
    public async Task ToolCall_WithBrokenArguments_IsGivenToTheHostAsOne(string arguments)
    {
        string stream = Event("{\"choices\":[{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"a\",\"function\":{\"name\":\"one\",\"arguments\":\"" + arguments + "\"}}]},\"finish_reason\":\"tool_calls\"}]}") + Done;
        using OpenAiCompatibleChatClient client = Client(stream);
        ChatResponse response = await client.GetResponseAsync([new(ChatRole.User, "Hi")]);
        Assert.IsInstanceOfType<FormatException>(response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>().Single().Exception);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("data: {\"choices\":[{\"index\":0,\"delta\":{\"content\":\"Half\"}}]}\n\n")]
    [DataRow("data: {\"choices\":[{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"a\",\"function\":{\"name\":\"one\",\"arguments\":\"{}\"}}]}}]}\n\n")]
    [DataRow("data: {\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}")]
    [DataRow("data: CANARY-answer\n\n")]
    [DataRow("data: {\"error\":{\"message\":\"CANARY-answer\"}}\n\n")]
    public async Task Stream_ThatEndsEarlyOrIsBroken_IsAnError(string stream)
    {
        using OpenAiCompatibleChatClient client = Client(stream);
        HttpRequestException exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => client.GetResponseAsync([new(ChatRole.User, "Hi")]));
        Assert.DoesNotContain("CANARY", exception.ToString());
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized)]
    [DataRow(HttpStatusCode.TooManyRequests)]
    [DataRow(HttpStatusCode.InternalServerError)]
    [DataRow(HttpStatusCode.TemporaryRedirect)]
    public async Task ErrorBody_IsNotRepeated(HttpStatusCode status)
    {
        var service = new Service(_ => new HttpResponseMessage(status) { Content = new StringContent("{\"error\":{\"message\":\"Wrong key " + Key + " at models.example.com\"}}") });
        using var client = new OpenAiCompatibleChatClient(Model, service);
        HttpRequestException exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => client.GetResponseAsync([new(ChatRole.User, "Hi")]));
        Assert.AreEqual(status, exception.StatusCode);
        Assert.DoesNotContain("CANARY", exception.ToString());
        Assert.DoesNotContain("models.example.com", exception.ToString());
    }

    [TestMethod]
    public async Task ConnectionThatFails_NamesNeitherAddressNorKey()
    {
        var service = new Service(_ => throw new HttpRequestException(HttpRequestError.NameResolutionError, "models.example.com " + Key, new IOException(Key)));
        using var client = new OpenAiCompatibleChatClient(Model, service);
        HttpRequestException exception = await Assert.ThrowsExactlyAsync<HttpRequestException>(() => client.GetResponseAsync([new(ChatRole.User, "Hi")]));
        Assert.AreEqual(HttpRequestError.NameResolutionError, exception.HttpRequestError);
        Assert.IsNull(exception.InnerException);
        Assert.DoesNotContain("CANARY", exception.ToString());
        Assert.DoesNotContain("models.example.com", exception.ToString());
    }

    [TestMethod]
    public async Task ServiceThatSaysNothing_IsATimeout()
    {
        var clock = new TestClock();
        using var client = new OpenAiCompatibleChatClient(Model, new SilentService(), clock);
        Task<ChatResponse> response = client.GetResponseAsync([new(ChatRole.User, "Hi")]);
        clock.Advance(TimeSpan.FromMinutes(2));
        _ = await Assert.ThrowsExactlyAsync<TimeoutException>(() => response);

        using var source = new CancellationTokenSource();
        Task<ChatResponse> cancelled = client.GetResponseAsync([new(ChatRole.User, "Hi")], cancellationToken: source.Token);
        await source.CancelAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled);
    }

    [TestMethod]
    public async Task Request_HasTheFormOfTheService()
    {
        var service = new Service(_ => Answer(Event("""{"choices":[{"index":0,"delta":{"content":"x"},"finish_reason":"stop"}]}""") + Done, 1 << 20));
        using var client = new OpenAiCompatibleChatClient(Model, service);
        ChatMessage[] messages =
        [
            new(ChatRole.System, "Rules"),
            new(ChatRole.User, [new TextContent("Look"), new DataContent(new byte[] { 1, 2, 3 }, "image/png")]),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "one", new Dictionary<string, object?> { ["x"] = JsonElement.Parse("1") })]),
            new(ChatRole.Tool, [new FunctionResultContent("c1", new AIContent[] { new TextContent("{}"), new DataContent(new byte[] { 4 }, "image/png") })]),
        ];
        AIFunction tool = AIFunctionFactory.Create((int x) => x, "one", "A tool");
        _ = await client.GetResponseAsync(messages, new ChatOptions { Tools = [tool], ToolMode = ChatToolMode.Auto, MaxOutputTokens = 9 });
        Assert.AreEqual("https://models.example.com/v1/chat/completions", service.Address);
        Assert.AreEqual("Bearer " + Key, service.Authorization);
        var body = JsonElement.Parse(service.Body!);
        Assert.AreEqual("m", body.GetProperty("model").GetString());
        Assert.IsTrue(body.GetProperty("stream").GetBoolean());
        Assert.AreEqual("function", body.GetProperty("tools")[0].GetProperty("type").GetString());
        Assert.AreEqual("one", body.GetProperty("tools")[0].GetProperty("function").GetProperty("name").GetString());
        JsonElement sent = body.GetProperty("messages");
        CollectionAssert.AreEqual((string[])["system", "user", "assistant", "tool", "user"], sent.EnumerateArray().Select(message => message.GetProperty("role").GetString()).ToArray());
        Assert.AreEqual("data:image/png;base64,AQID", sent[1].GetProperty("content")[1].GetProperty("image_url").GetProperty("url").GetString());
        Assert.AreEqual("""{"x":1}""", sent[2].GetProperty("tool_calls")[0].GetProperty("function").GetProperty("arguments").GetString());
        Assert.AreEqual("c1", sent[3].GetProperty("tool_call_id").GetString());
        Assert.DoesNotContain(Key, service.Body!);
    }

    [TestMethod]
    [Requirement("FR-AGT-004")]
    public void Libraries_HaveNoAddressOfAModel()
    {
        string[] hosts = ["api.openai.com", "openai.azure.com", "api.anthropic.com", "generativelanguage.googleapis.com", "api.mistral.ai", "openrouter.ai", "/chat/completions"];
        string[] assemblies = Directory.GetFiles(AppContext.BaseDirectory, "PowerSharp*.dll");
        string[] libraries = [.. assemblies.Where(file => !Path.GetFileName(file).Contains("Test", StringComparison.Ordinal) && Path.GetFileName(file) != "PowerSharp.AgentServer.dll")];
        Assert.IsGreaterThan(5, libraries.Length);
        foreach (string file in libraries)
        {
            Assert.IsEmpty(FindIn(file, hosts), Path.GetFileName(file));
        }

        // The search finds what there is.
        CollectionAssert.AreEqual((string[])["/chat/completions"], FindIn(Path.Combine(AppContext.BaseDirectory, "PowerSharp.AgentServer.dll"), hosts));
    }

    private static ModelOptions Model { get; } = new(new Uri("https://models.example.com/v1/"), "m", new ServerSecret(Key), null);

    private static string[] FindIn(string file, string[] texts)
    {
        byte[] bytes = File.ReadAllBytes(file);
        return [.. texts.Where(text => bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0)];
    }

    private static string Event(string json)
    {
        return "data: " + json + "\n\n";
    }

    private static OpenAiCompatibleChatClient Client(string stream, int chunk = 1 << 20)
    {
        return new OpenAiCompatibleChatClient(Model, new Service(_ => Answer(stream, chunk)));
    }

    private static HttpResponseMessage Answer(string stream, int chunk)
    {
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new ChunkedStream(Encoding.UTF8.GetBytes(stream), chunk)) };
    }

    private sealed class Service(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        internal string? Body { get; private set; }

        internal string? Address { get; private set; }

        internal string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Address = request.RequestUri!.AbsoluteUri;
            Authorization = request.Headers.Authorization!.ToString();
            return answer(request);
        }
    }

    private sealed class SilentService : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private sealed class ChunkedStream(byte[] bytes, int chunk) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            return base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
        }
    }
}
