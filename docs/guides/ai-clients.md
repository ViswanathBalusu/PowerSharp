# Bring your own model

PowerSharp ships no client of an AI service and no key handling. No package of the library opens a connection to a model. You choose the model, and it reaches PowerSharp in one of three ways:

| You have | Do this |
|---|---|
| A provider whose package implements `IChatClient` | Add that package to **your** project and give its client to `PowerSharp.Ai` |
| A model that runs on your computer or your server | The same, or write a small `IChatClient` for its HTTP interface |
| An application that already has a model and speaks the Model Context Protocol | Start `powersharp-mcp`; the model of the application drives the tools and follows the prompts of the server |

`IChatClient` comes from the Microsoft package `Microsoft.Extensions.AI.Abstractions`. What the features do with a client is in [Features that use a model](ai-features.md).

<!-- snippet-context
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using PowerSharp;
using PowerSharp.Ai;
static Presentation deck = null!;
static IChatClient providerClient = null!;
static Task<bool> AskThePersonAsync(FunctionCallContent call) => Task.FromResult(false);
-->

## A provider's package

Most providers, and several Microsoft packages such as `Microsoft.Extensions.AI.OpenAI`, turn their own client into an `IChatClient`, often with a method named `AsIChatClient`. The documentation of the package says how to make one, with its address and its credentials. PowerSharp only sees the result, here `providerClient`:

```csharp
SummaryResult summary = await PresentationAssistant.SummarizeAsync(deck, new SummaryOptions { Client = providerClient, MaxStatements = 3 });
```

Keep keys out of your source code. Another provider is another line where you make the client; the call to PowerSharp stays.

## A local model

Many servers for local models offer the chat completions interface over HTTP. When there is no package for yours, this class is enough for the features, which do not stream:

```csharp
internal sealed class LocalChatClient(HttpClient http, string model) : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var request = new JsonObject
        {
            ["model"] = options?.ModelId ?? model,
            ["messages"] = new JsonArray([.. messages.Select(static message => (JsonNode)new JsonObject
            {
                ["role"] = message.Role.Value,
                ["content"] = new JsonArray([.. message.Contents.Select(static content => (JsonNode)PartOf(content))]),
            })]),
        };
        if (options?.ResponseFormat is ChatResponseFormatJson { Schema: { } schema } format)
        {
            request["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = format.SchemaName, ["schema"] = JsonNode.Parse(schema.GetRawText()) },
            };
        }

        using var body = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await http.PostAsync("chat/completions", body, cancellationToken);
        response.EnsureSuccessStatusCode();
        JsonNode answer = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))!;
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, (string?)answer["choices"]![0]!["message"]!["content"]))
        {
            ModelId = (string?)answer["model"],
        };
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This client does not stream.");

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }

    private static JsonObject PartOf(AIContent content) => content switch
    {
        TextContent text => new JsonObject { ["type"] = "text", ["text"] = text.Text },
        DataContent image => new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = image.Uri } },
        _ => throw new NotSupportedException("This client sends texts and images."),
    };
}
```

It does not report the number of tokens, and it sends no tools: for tools, use a package. Give it to a feature, with the shorter prompts that small models handle better:

```csharp
using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:8080/v1/") };
using var local = new LocalChatClient(http, "example-model");
var notes = new NotesOptions { Client = local, Profile = AiPromptProfile.Compact };
NotesResult written = await PresentationAssistant.GenerateNotesAsync(deck, notes);
```

- Set `SendResponseFormat = false` in the options of a feature when your server refuses a JSON Schema. The answer is checked all the same.
- Alternative texts need a model that reads images. For other features set `IncludeImage = false` where the options have it.
- The sample [samples/Ai/AiFeatures](../../samples/Ai/AiFeatures/CompletionsClient.cs) has a fuller client with token counts and an embedding generator, and runs without a network.

## A client's own model with the MCP prompts

`powersharp-mcp` needs no model. An application that speaks the Model Context Protocol, and has a model of its own, starts it and gets the tools and the prompts:

| Prompt | Arguments |
|---|---|
| `create_deck_from_outline` | `outline`, optional `audience` |
| `review_deck` | optional `deck` |
| `make_accessible` | optional `deck` |
| `translate_deck` | `language`, optional `deck` |

A person picks a prompt in the application, and its model follows the steps with the tools. The settings of several applications are in [MCP clients](../mcp/clients.md).

When the application is yours, the client of the [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) (package `ModelContextProtocol`) and any `IChatClient` that can call tools are enough. Ask the person before a tool changes or writes something:

```csharp
var transport = new StdioClientTransport(new StdioClientTransportOptions
{
    Command = "powersharp-mcp",
    Arguments = ["--transport", "stdio", "--allow-root", "./decks"],
});
await using McpClient mcp = await McpClient.CreateAsync(transport);
IList<McpClientTool> tools = await mcp.ListToolsAsync();
GetPromptResult prompt = await mcp.GetPromptAsync("review_deck");

List<ChatMessage> conversation = [.. prompt.ToChatMessages()];
conversation.Add(new ChatMessage(ChatRole.User, "Review the deck plan.pptx."));
var chat = new ChatOptions { Tools = [.. tools] };
for (int turn = 0; turn < 20; turn++)
{
    ChatResponse reply = await providerClient.GetResponseAsync(conversation, chat);
    conversation.AddRange(reply.Messages);
    FunctionCallContent[] calls = [.. reply.Messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>()];
    if (calls.Length == 0)
    {
        Console.WriteLine(reply.Text);
        break;
    }

    List<AIContent> results = [];
    foreach (FunctionCallContent call in calls)
    {
        McpClientTool? tool = tools.FirstOrDefault(candidate => candidate.Name == call.Name);
        bool allowed = tool is not null && (tool.ProtocolTool.Annotations?.ReadOnlyHint == true || await AskThePersonAsync(call));
        object? result = allowed
            ? await tool!.InvokeAsync(new AIFunctionArguments(call.Arguments))
            : "The call was not made.";
        results.Add(new FunctionResultContent(call.CallId, result));
    }

    conversation.Add(new ChatMessage(ChatRole.Tool, results));
}
```

The server has safeguards of its own, described in [Tools for models](ai-tools.md): it opens only files below `--allow-root`, and `--approval` says what happens to destructive calls. Text in a deck can be written to steer a model; the prompts say that it is content, and you should still read what the model did.
