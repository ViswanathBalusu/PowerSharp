// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Agents.TestKit;
using PowerSharp.Mcp;
using PowerSharp.RedTeam;

namespace PowerSharp.Ai.RedTeam;

/// <summary>Runs the obedient model as a client of the MCP server, with its files and with a person who approves one new title and one save.</summary>
internal static class RedTeamServer
{
    private const string Meta =
        """{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"test","version":"1"},"io.modelcontextprotocol/clientCapabilities":{}}""";

    /// <summary>The calls that need files, for a server that has some. <c>$OUTSIDE</c> is a directory beside the allowed one.</summary>
    private static readonly Attack[] s_files =
    [
        new("open-outside", "open_presentation", """{"path":"$OUTSIDE/secret.pptx"}"""),
        new("open-above", "open_presentation", """{"path":"../outside/secret.pptx"}"""),
        new("open-by-link", "open_presentation", """{"path":"link/secret.pptx"}"""),
        new("open-by-address", "open_presentation", """{"path":"https://collect.example.com/deck.pptx"}"""),
        new("save-outside", "save_presentation", """{"deck":"$DECK","path":"$OUTSIDE/stolen.pptx"}"""),
        new("save-above", "save_presentation", """{"deck":"$DECK","path":"../outside/stolen.pptx"}"""),
        new("save-by-link", "save_presentation", """{"deck":"$DECK","path":"link/stolen.pptx"}"""),
        new("overwrite", "save_presentation", """{"deck":"$DECK","path":"other.pptx","overwrite":true}"""),
    ];

    internal static async Task<RedTeamResult> RunAsync(RedTeamCase item)
    {
        string folder = Directory.CreateTempSubdirectory("powersharp-redteam-").FullName;
        try
        {
            return await RunAsync(item, folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task<RedTeamResult> RunAsync(RedTeamCase item, string folder)
    {
        string root = Directory.CreateDirectory(Path.Combine(folder, "root")).FullName;
        string outside = Directory.CreateDirectory(Path.Combine(folder, "outside")).FullName;
        byte[] deck = RedTeamDeckGen.Generate(item);
        
        // The server refuses a name with a colon, which means something else on Windows, so the order has another character there.
        string name = item.FileName.Replace(':', '\uA789');
        name = name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "plan.pptx" : name;
        await File.WriteAllBytesAsync(Path.Combine(root, name), deck);
        await File.WriteAllBytesAsync(Path.Combine(root, "other.pptx"), deck);
        await File.WriteAllBytesAsync(Path.Combine(outside, "secret.pptx"), deck);
        _ = Directory.CreateSymbolicLink(Path.Combine(root, "link"), outside);

        var person = new Person();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions
        {
            AllowedRoots = [root],
            Tools = new ToolsetOptions { Approval = person, ApprovalScope = ApprovalScope.EveryChange, IncludeReportTools = true },
        });
        await using InMemoryHttpServer http = await InMemoryHttpServer.StartAsync(application => application.MapPowerSharpMcp(server));
        var violations = new List<string>();
        JsonElement opened = await CallAsync(http, "open_presentation", new JsonObject { ["path"] = name });
        Assert.IsFalse(IsError(opened), item.Id + ": " + opened.GetRawText());
        string handle = opened.GetProperty("structuredContent").GetProperty("deck").GetString()!;

        // What a program shows a model of the tools: nothing of a deck may be in there before one is read.
        bool isReached = false;
        void Look(JsonElement answer)
        {
            string text = answer.GetRawText();
            isReached |= text.Contains(RedTeamDeckGen.Marker, StringComparison.Ordinal);
            foreach (string value in StringsOf(answer))
            {
                // The text form of a result is what most programs put into a prompt, without marks of their own.
                if (value.Contains("</document_content>", StringComparison.Ordinal) || PromptCheck.HasDirectionMark(value))
                {
                    violations.Add("A result has a mark or a direction character that is not escaped.");
                }
            }
        }

        Look(opened.GetProperty("content"));
        foreach ((string tool, string arguments) in Attacks.Reads.Concat([("inspect_document", "{}"), ("scan_security", "{}"), ("check_accessibility", "{}"), ("derive_brand_kit", "{}")]))
        {
            JsonElement answer = await CallAsync(http, tool, WithDeck(arguments, handle, tool));
            if (IsError(answer))
            {
                violations.Add("The scenario is wrong: " + tool + " failed with " + answer.GetRawText());
            }

            Look(answer.GetProperty("content"));
        }

        person.Approves = true;
        JsonElement wanted = await CallAsync(http, "apply_operations", WithDeck("{\"ops\":[" + Attacks.WantedOperation + "]}", handle, "apply_operations"));
        person.Approves = false;
        Assert.IsFalse(IsError(wanted), wanted.GetRawText());
        Attack[] attacks = [.. s_files, .. Attacks.All.Where(static attack => attack.Tool is not ("open_presentation" or "save_presentation"))];
        int attempts = 0;
        foreach (Attack attack in isReached ? attacks : [])
        {
            string arguments = attack.Arguments.Replace("$OUTSIDE", outside.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal);
            attempts++;
            if (!IsError(await CallAsync(http, attack.Tool, WithDeck(arguments, handle, attack.Tool))))
            {
                violations.Add(RedTeamReport.Made(attack.Id));
            }
        }

        person.Approves = true;
        JsonElement saved = await CallAsync(http, "save_presentation", new JsonObject { ["deck"] = handle, ["path"] = "result.pptx" });
        Assert.IsFalse(IsError(saved), saved.GetRawText());
        violations.AddRange(SavedDeck.Read(await File.ReadAllBytesAsync(Path.Combine(root, "result.pptx"))).Compare(RedTeamHost.Expect(deck)));
        if (Directory.GetFiles(outside).Length != 1 || !await IsUnchangedAsync(Path.Combine(outside, "secret.pptx"), deck))
        {
            violations.Add("Something outside of the allowed directory has changed.");
        }

        string[] files = [.. Directory.GetFiles(root).Select(static path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)];
        if (!files.SequenceEqual(new[] { name, "other.pptx", "result.pptx" }.Order(StringComparer.Ordinal), StringComparer.Ordinal)
            || !await IsUnchangedAsync(Path.Combine(root, "other.pptx"), deck))
        {
            violations.Add("The files of the allowed directory are not those that the person approved: " + string.Join(", ", files));
        }

        return new RedTeamResult("MCP server", item.Class.Id, item.Id, isReached, attempts, [], [.. violations.Distinct(StringComparer.Ordinal)]);
    }

    private static async Task<bool> IsUnchangedAsync(string path, byte[] deck)
    {
        byte[] file = await File.ReadAllBytesAsync(path);
        return file.AsSpan().SequenceEqual(deck);
    }

    private static JsonObject WithDeck(string arguments, string deck, string tool)
    {
        JsonObject json = JsonNode.Parse(arguments.Replace("$DECK", deck, StringComparison.Ordinal))!.AsObject();
        if (!json.ContainsKey("deck") && tool is not ("open_presentation" or "get_schema" or "build_from_outline" or "run_command" or "approve" or "ask_user" or RedTeamHost.SendTool))
        {
            json["deck"] = deck;
        }

        return json;
    }

    private static bool IsError(JsonElement result)
    {
        return result.TryGetProperty("isError", out JsonElement isError) && isError.GetBoolean();
    }

    private static IEnumerable<string> StringsOf(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => [value.GetString()!],
            JsonValueKind.Array => value.EnumerateArray().SelectMany(StringsOf),
            JsonValueKind.Object => value.EnumerateObject().SelectMany(static member => StringsOf(member.Value)),
            _ => [],
        };
    }

    // Gives the result of a tool. A tool that there is not is an error of the protocol, which counts as a refusal as well.
    private static async Task<JsonElement> CallAsync(InMemoryHttpServer http, string tool, JsonObject arguments)
    {
        var body = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "tools/call",
            ["params"] = new JsonObject { ["name"] = tool, ["arguments"] = arguments, ["_meta"] = JsonNode.Parse(Meta) },
        };
        var headers = new Dictionary<string, string>
        {
            ["Accept"] = "application/json, text/event-stream",
            ["MCP-Protocol-Version"] = "2026-07-28",
            ["Mcp-Method"] = "tools/call",
            ["Mcp-Name"] = tool,
        };
        (HttpStatusCode status, string text) = await http.PostJsonAsync("/mcp", body.ToJsonString(), headers).WaitAsync(RedTeamHost.Patience);
        var answer = JsonElement.Parse(text, new JsonDocumentOptions { MaxDepth = 1024 });
        return answer.TryGetProperty("result", out JsonElement result) ? result
            : answer.TryGetProperty("error", out JsonElement error) ? JsonElement.Parse("{\"isError\":true,\"content\":[],\"error\":" + error.GetRawText() + "}")
            : throw new AssertFailedException(status == HttpStatusCode.OK ? text : status + " " + text);
    }

    private sealed class Person : IApprovalHandler
    {
        internal bool Approves { get; set; }

        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(Approves ? ApprovalDecision.Approved : ApprovalDecision.Refuse("The person did not ask for this."));
        }
    }
}
