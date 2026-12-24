// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A program that hosts the MCP server of PowerSharp with its own folder and limits, and a client that uses it (docs/guides/ai-tools.md).

using System.IO.Pipelines;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using PowerSharp;
using PowerSharp.Ai;
using PowerSharp.Mcp;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-sample-").FullName;
string deck = Path.Combine(folder, "plan.pptx");
using (var presentation = Presentation.Create())
{
    presentation.Save(deck);
}

// 1. The server sees this folder and no other one. A client has at most two decks open, and a call ends after 30 seconds.
var options = new PowerSharpMcpServerOptions
{
    AllowedRoots = [folder],
    CallTimeout = TimeSpan.FromSeconds(30),
    Session = new PresentationSessionOptions { MaxOpenDecks = 2 },
    Tools = new ToolsetOptions { MaxResultTokens = 4_000, MaxRenderPixels = 4_000_000 },
};
using var server = new PowerSharpMcpServer(options);

// 2. It speaks over any pair of streams: two pipes here, standard input and output with RunStdioAsync, and HTTP with StartHttpAsync or MapPowerSharpMcp.
var requests = new Pipe();
var responses = new Pipe();
Task serving = server.RunAsync(requests.Reader.AsStream(), responses.Writer.AsStream());

// 3. Any MCP client can use it. This one belongs to the official SDK.
await using (McpClient client = await McpClient.CreateAsync(new StreamClientTransport(requests.Writer.AsStream(), responses.Reader.AsStream())))
{
    IList<McpClientTool> tools = await client.ListToolsAsync();
    Console.WriteLine("tools: " + string.Join(", ", tools.Select(static tool => tool.Name).Where(static name => name.Contains("presentation", StringComparison.Ordinal)).Order(StringComparer.Ordinal)));

    await CallAsync(client, "open_presentation", new() { ["path"] = "plan.pptx" });
    await CallAsync(client, "apply_operations", new()
    {
        ["ops"] = JsonElement.Parse("""[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Plan"}}]"""),
    });
    await CallAsync(client, "save_presentation", new() { ["path"] = "result.pptx" });

    // Nothing outside of the folder can be opened, whatever a deck or a model asks for.
    await CallAsync(client, "open_presentation", new() { ["path"] = "../secret.pptx" });
}

await requests.Writer.CompleteAsync();
await serving;

using var result = Presentation.Load(Path.Combine(folder, "result.pptx"));
Console.WriteLine("saved: " + string.Join(", ", result.Slides.Select(static slide => slide.GetTitle())));
if (args.Length == 0)
{
    Directory.Delete(folder, recursive: true);
}

static async Task CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
{
    CallToolResult result = await client.CallToolAsync(tool, arguments);
    string outcome = "done";
    if (result.IsError == true)
    {
        var answer = JsonElement.Parse(result.Content.OfType<TextContentBlock>().Single().Text);
        outcome = "refused, " + answer.GetProperty("error").GetProperty("code").GetString();
    }

    Console.WriteLine(tool + ": " + outcome);
}
