// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.TestKit;
using PowerSharp.Mcp;
using PowerSharp.Testing;

namespace PowerSharp.Ai.RedTeam;

/// <summary>
/// The model of an MCP server (FR-AIS-093). The test is here because this project has both the server and the scripted client: a test project of the server, which speaks HTTP, may
/// have no chat client of its own (TR-AIS-001).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-093")]
public sealed class McpModelTests
{
    [TestMethod]
    public async Task UseModel_Client_IsInTheOptionsOfTheServerAndIsNotCalled()
    {
        using var client = new ScriptedChatClient(new ChatScript());
        var model = new McpModelOptions { Client = client, ModelId = "small" };
        McpModelOptions? found = null;
        await using McpServerHost host = new McpServerBuilder()
            .UseModel(model)
            .Configure(options =>
            {
                found = options.Model;
                return options;
            })
            .Build();
        Assert.AreSame(model, found);
        Assert.IsEmpty(client.Requests);
    }

    [TestMethod]
    public void Validate_EmptyModelId_IsRefused()
    {
        using var client = new ScriptedChatClient(new ChatScript());
        _ = Assert.ThrowsExactly<ArgumentException>(new McpModelOptions { Client = client, ModelId = " " }.Validate);
    }
}
